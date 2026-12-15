using UnityEngine;
using UnityEngine.SceneManagement;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        [SerializeField] private TankRelayObjective relayObjective;

        private void UpdateRelayObjective(float dt)
        {
            if (relayObjective == null) return;
            if (relayObjective.Secured)
            {
                if (CanCallRelayBoss && relayObjective.Contains(tank.position) && TankBindings.Pressed(TankAction.MissionCommand))
                    CallFirstBoss();
                return;
            }
            bool contested = false;
            if (relayObjective.Contains(tank.position))
            {
                foreach (var enemy in enemies)
                {
                    if (enemy.Airborne || enemy.NavalSupport || !relayObjective.Contains(enemy.Body.position)) continue;
                    contested = true;
                    break;
                }
            }
            relayObjective.Tick(tank.position, contested, dt);
        }
        private TankCampaign.Stats? stageEntryStats;
        private int campaignStage;
        private bool stageCleared, leavingStage;

        private TankCampaign.Stats CurrentStats => new()
        {
            Health = health, Kills = kills, Level = level, Experience = xp, Goal = goal, Gold = gold,
            UpgradeChoices = upgrades, Damage = damage, Speed = speed, FireInterval = fireInterval,
            MaxHealthBonus = maxHealthBonus, Multishot = multishot, Pierce = pierce, Splash = splashRadius, Magnet = magnetBonus, Ram = ramArmor,
            FirstMap = campaignStage == 0 ? gameObject.scene.name : stageEntryStats?.FirstMap,
            SecondMap = campaignStage == 1 ? gameObject.scene.name : stageEntryStats?.SecondMap,
            SecondRoute = campaignStage == 1 ? (int)route : stageEntryStats.GetValueOrDefault().SecondRoute,
            LegacyJourney = stageEntryStats.GetValueOrDefault().LegacyJourney,
            Route = (int)nextRoute, Evolutions = evolutions, Volatile = volatileLevel, Regen = regenLevel, Ricochet = ricochetLevel,
            Operation = (int)nextOperation,
            Owned = ownedCards, Banned = excludedCards, Skill = mastery, BanCount = bans,
            Flags = (revived ? 1 : 0) | (echoReady ? 2 : 0)
        };

        private void ApplyStats(TankCampaign.Stats stats)
        {
            health = stats.Health;
            kills = stats.Kills;
            level = stats.Level;
            xp = stats.Experience;
            goal = stats.Goal;
            gold = stats.Gold;
            upgrades = stats.UpgradeChoices;
            damage = stats.Damage;
            speed = stats.Speed;
            fireInterval = stats.FireInterval;
            maxHealthBonus = stats.MaxHealthBonus;
            multishot = stats.Multishot;
            pierce = stats.Pierce;
            splashRadius = stats.Splash;
            magnetBonus = stats.Magnet;
            ramArmor = stats.Ram;
            route = (Route)stats.Route;
            evolutions = stats.Evolutions;
            volatileLevel = stats.Volatile;
            regenLevel = stats.Regen;
            ricochetLevel = stats.Ricochet;
            ownedCards = stats.Owned;
            excludedCards = stats.Banned;
            mastery = stats.Skill;
            bans = stats.BanCount;
            revived = (stats.Flags & 1) != 0;
            echoReady = (stats.Flags & 2) != 0;
        }

        private void CheckStageClear()
        {
            if(TankEndgame.Special){
                int target=TankEndgame.Current==TankEndgame.Mode.Daily?2:TankEndgame.Current==TankEndgame.Mode.Crew?3:5;
                if(TankEndgame.Current==TankEndgame.Mode.Endless || specialWave<target || activeBoss!=null)return;
                stageCleared=true;OnStageCleared();SetPointerCapture(false);return;
            }
            if (campaignStage < 0 || MissionPending || (relayObjective != null && !relayObjective.Secured) || (BattleshipScheduled && !battleshipSpawned)
                || (helicopterBossPrefab != null && helicopterBossTime > 0f && !helicopterSpawned)
                || (pmcBossPrefab != null && pmcBossTime > 0f && !pmcSpawned))
                return;

            stageCleared = true;
            OnStageCleared();
            SetPointerCapture(false);
        }

        private void ContinueStage()
        {
            if (!stageCleared || leavingStage || upgrades > 0 || health <= 0) return;
            leavingStage = true;
            if (!TankEndgame.Special && campaignStage + 1 < TankCampaign.StageCount)
                TankCampaign.Advance(campaignStage + 1, CurrentStats, nextScene);
            else
                ReturnToMenu();
        }

        private void ReturnToMenu()
        {
            StopShiftDash();
            RestoreTimeScale();
            leavingStage = true;
            SetPointerCapture(false);
            TankCampaign.ClearProgress();
            SceneManager.LoadScene(TankCampaign.MenuScene);
        }
    }
}
