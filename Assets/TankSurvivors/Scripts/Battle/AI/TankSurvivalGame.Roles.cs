using UnityEngine;

namespace TankSurvivors
{
    /// <summary>
    /// Enemy roles and meta-progression hooks.
    /// </summary>
    public sealed partial class TankSurvivalGame
    {
        private enum EnemyRole { Standard, Raider, Artillery, Elite }

        // A profile is shared by every unit of its role. Zero ShellDamage uses the standard shell.
        private sealed class RoleProfile
        {
            public float Speed = 1f, Reload = 1f, Health = 1f, Scale = 1f, Stop = 6f, Range = 22f;
            public int ShellDamage, Xp = 1;
            public Color Color = new(.96f, .28f, .25f);
            public DamageSource Source = DamageSource.EnemyShell;
        }

        private static readonly RoleProfile[] RoleProfiles =
        {
            new(), // Standard
            new() { Speed = 1.45f, Stop = 3.6f, Reload = 1.1f, Health = .6f, Scale = .9f }, // Raider
            new() { Speed = .7f, Stop = 17f, Range = 27f, Reload = 1.35f, ShellDamage = 6,
                Color = new(.95f, .45f, .75f), Source = DamageSource.Artillery },
            new() { Speed = .85f, Stop = 7f, Reload = .8f, ShellDamage = 6, Health = 3f, Scale = 1.18f,
                Xp = 4, Color = new(1f, .62f, .15f), Source = DamageSource.EliteShell }
        };

        private EnemyRole PickRole()
        {
            int stage = Mathf.Max(0, campaignStage);
            float elite = elapsed > (stage == 0 ? 90f : 45f) ? .06f + .04f * stage + RouteEliteBonus : 0f;
            float artillery = elapsed > 60f || stage > 0 ? .12f + .05f * stage : 0f;
            float raider = elapsed > 20f ? .2f : 0f;
            float roll = Random.value;
            if (roll < elite) return EnemyRole.Elite;
            roll -= elite;
            if (roll < artillery) return EnemyRole.Artillery;
            roll -= artillery;
            return roll < raider ? EnemyRole.Raider : EnemyRole.Standard;
        }

        // ---------------------------------------------------------------- hit feedback
        private float lastHitTime = -9f;

        // ---------------------------------------------------------------- meta progression
        private int stageStartKills, lastMedals = -1;
        private bool runRecorded;

        private void ApplyMeta()
        {
            if (TankEndgame.Current != TankEndgame.Mode.Daily)
            {
                speed *= 1f + .03f * TankMeta.Rank(TankMeta.Perk.Mobility);
                maxHealthBonus += 10 * TankMeta.Rank(TankMeta.Perk.Hull);
                fireInterval *= 1f - .04f * TankMeta.Rank(TankMeta.Perk.Loader);
                upgrades += TankMeta.Rank(TankMeta.Perk.Crew);
                gold += 3 * TankMeta.Rank(TankMeta.Perk.Prospector);
            }
            // Cherino's heavy hull: extra armor to carry the slow, hard-hitting start.
            if (TankLoadout.Selected.Model == TankModel.Cherino) maxHealthBonus += 20;
            health = MaxHealth;
        }

        private void RecordRun(bool cleared)
        {
            if (runRecorded || campaignStage < 0) return;
            runRecorded = true;
            int attemptKills = Mathf.Max(0, kills - stageStartKills);
            if (TankEndgame.Special)
            {
                lastMedals = (attemptKills / 8 + specialBossKills * 2 + (cleared ? 15 : 0)) * (1 + TankEndgame.Difficulty);
                TankMeta.Award(lastMedals);
                crewPrize = lastMedals;
                PlayerPrefs.Save();
                return;
            }
            bool firstClear = cleared && TankSave.MarkStageReward(gameObject.scene.name);
            var journey = stageEntryStats.GetValueOrDefault();
            bool completedCampaign = cleared && FinalStage && (journey.LegacyJourney ||
                (!string.IsNullOrEmpty(journey.FirstMap) && !string.IsNullOrEmpty(journey.SecondMap)));
            firstEndlessUnlock = completedCampaign && !TankMeta.EndlessUnlocked;
            lastMedals = TankMeta.RecordRun(kills, attemptKills, campaignStage + 1, firstClear, cleared && FinalStage, gold, completedCampaign);
        }
    }
}
