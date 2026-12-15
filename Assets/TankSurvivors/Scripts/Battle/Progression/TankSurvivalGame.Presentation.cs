using UnityEngine;

namespace TankSurvivors
{
    /// <summary>Death camera, quit confirmation and event-driven audio/log cues (presentation only, no simulation).</summary>
    public sealed partial class TankSurvivalGame
    {
        private string StageMusicResource => campaignStage switch
        {
            0 => "StageTrack1",
            1 => "StageTrack2",
            2 => "StageTrack3",
            _ => null
        };

        // ================================================================ death camera / menu confirm
        private void UpdateDeathCamera(float dt)
        {
            var cam = arenaCamera.transform;
            if (float.IsNaN(deathOrbit)) deathOrbit = cam.eulerAngles.y;
            deathOrbit += 9f * dt;
            var focus = tank.position + Vector3.up;
            var goal = focus + Quaternion.Euler(36f, deathOrbit, 0f) * new Vector3(0f, 0f, -14f);
            cam.position = Vector3.Lerp(cam.position, goal, 1f - Mathf.Exp(-2.5f * dt));
            cam.rotation = Quaternion.LookRotation(focus - cam.position);
        }

        /// <summary>M during a live battle needs a second press, so a stray key doesn't throw away the run.</summary>
        private bool MenuKeyConfirmed()
        {
            if (health <= 0 || (stageCleared && FinalStage) || Time.unscaledTime < menuConfirmUntil) return true;
            menuConfirmUntil = Time.unscaledTime + 2.5f;
            sound?.Play(TankAudio.Sound.Click, .6f, 0f);
            return false;
        }

        // ================================================================ audio
        private Unit cueBoss;
        private BossPhase cuePhase;
        private bool cueRail;
        private int selectedTrail;
        private int cueLevel;
        private bool cueSupply;

        private float reloadCueAt, skillCueAt, repairCueAt, goldCueAt, bossCueAt;
        private int repairAmount, pendingGold, goldGain;
        private float vanguardCueAt;
        private const float BossBannerDuration = 2.65f;
        private float ReloadFlash => Mathf.Clamp01(1f - (elapsed - reloadCueAt) / .22f);
        private float SkillFlash => Mathf.Clamp01(1f - (elapsed - skillCueAt) / .55f);
        private Unit BannerBoss
        {
            get
            {
                if (activeBoss != null)
                    return elapsed - bossCueAt < BossBannerDuration ? activeBoss : null;
                return veteran != null && !veteran.Dying && elapsed - vanguardCueAt < BossBannerDuration ? veteran : null;
            }
        }

        private string stageIntro, goldGainText, repairText;

        private void ResetCombatCues()
        {
            reloadCueAt = skillCueAt = repairCueAt = goldCueAt = bossCueAt = float.NegativeInfinity;
            vanguardCueAt = float.NegativeInfinity;
            repairAmount = pendingGold = goldGain = 0;
            cueBoss = null;
            destroyedBannerUntil = 0f;
            string scene = gameObject.scene.name;
            stageIntro = campaignStage < 0 || trainingRange != null ? null :
                $"M{TankCampaign.StageNumber(campaignStage, scene)}   {TankCampaign.Label(campaignStage, scene)}   /   {OperationName(operation)}";
        }

        // Report receipts independently of spending, including shop selections made during OnGUI.
        private void AwardGold(int amount)
        {
            gold += amount;
            pendingGold += amount;
        }

        private void UpdateCombatCues(bool running)
        {
            if (pendingGold > 0 && running && !paused && !FieldOpen && upgrades == 0)
            {
                goldGain = (elapsed - goldCueAt < .32f ? goldGain : 0) + pendingGold;
                pendingGold = 0;
                goldGainText = $"+{goldGain} G";
                goldCueAt = elapsed;
            }
            if (running && !paused && !FieldOpen && upgrades == 0 && health < MaxHealth * .6f)
                battleEffects.DamageSmoke(tank, playerModelScale, (float)health / MaxHealth, elapsed);
        }

        private void LateUpdate()
        {
            if (tank == null || paused) return;
            if (campaignStage >= 0) EnsureMinimap();
            UpdateQuayLights();
            bool running = health > 0 && !leavingStage && !stageCleared;
            UpdateCombatCues(running);
            if (activeBoss != cueBoss)
            {
                if (activeBoss != null)
                {
                    bossCueAt = elapsed;
                    vanguardCueAt = float.NegativeInfinity;
                    bossIntroUntil = Time.unscaledTime + 1.35f;
                    sound?.Play(TankAudio.Sound.BossHorn, .8f, 0f);
                    PushEvent(L("보스 발견 · ", "Boss sighted: ") + UnitName(activeBoss));
                }
                cueBoss = activeBoss;
            }
            if (sound == null) return;
            sound.SetEngine(Mathf.Clamp01(Mathf.Abs(driveSpeed) / Mathf.Max(1f, speed)), running);
            if (!paused) sound.SetHelicopterLoop(running && activeBoss?.Airborne == true ? activeBoss.Body : null);
            var music = stageCleared ? TankAudio.Sound.VictoryMusic
                : activeBoss != null ? TankAudio.Sound.BossMusic
                : health < MaxHealth * .35f || enemies.Count >= 10 ? TankAudio.Sound.DangerMusic
                : TankAudio.Sound.Music;
            sound.SetMusicIntensity(music);
            if(running && Mathf.Abs(driveSpeed)>1 && elapsed>=nextTrackFx) {
                nextTrackFx=elapsed+.21f;
                Color tint=region==TankCampaign.WinterScene?new Color(.82f,.88f,.96f,.72f):region=="DesertOutpost"?new Color(.73f,.55f,.33f,.65f):new Color(.34f,.29f,.23f,.6f);
                if(selectedTrail==1)tint=new Color(.95f,.58f,.16f,.67f);else if(selectedTrail==2)tint=new Color(.52f,.85f,1,.68f);
                for(int side=-1;side<=1;side+=2) battleEffects.TrackDust(OnFloor(tank.position-tank.forward*.8f+tank.right*(side*.66f*playerModelScale)),tint,tank.rotation,treadMaterial);
            }
            WatchBossPhase();

            if (activeBoss != null && bossPhase != cuePhase && bossPhase == BossPhase.Warning)
                sound.Play(TankAudio.Sound.Warning, .7f, 0f);
            cuePhase = bossPhase;
            bool rail = railCrossing != null && railCrossing.WarningActive;
            if (rail && !cueRail)
            {
                sound.Play(TankAudio.Sound.Warning, .8f, 0f);
                PushEvent(L("열차 접근 중", "Train approaching the crossing"));
            }
            cueRail = rail;
            if (level > cueLevel && cueLevel > 0)
            {
                sound.Play(TankAudio.Sound.LevelUp, .7f, 0f);
                PushEvent((TankGui.Ko ? $"레벨 {level} 달성" : $"Level {level} reached"));
            }
            cueLevel = level;
            if (SupplyArrival && !cueSupply)
            {
                sound.Play(TankAudio.Sound.Heal, .6f, 0f);
                PushEvent(L("근처에 보급품 투하", "Supply crate dropped nearby"));
            }
            cueSupply = SupplyArrival;
            bool relaySecured = relayObjective != null && relayObjective.Secured;
            if (relaySecured && !cueRelay) PushEvent(L("중계소 확보", "Relay secured"));
            cueRelay = relaySecured;
        }
    }
}
