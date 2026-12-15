using System.Collections.Generic;
using UnityEngine;

namespace TankSurvivors
{
    /// <summary>
    /// Special-effect upgrades (volatile ammo, auto-repair, ricochet), boss second phases, and the campaign
    /// checkpoint save.
    /// </summary>
    public sealed partial class TankSurvivalGame
    {
        // ================================================================ special upgrades
        private int volatileLevel, regenLevel, ricochetLevel;
        private float regenTimer;
        private readonly Queue<(Vector3 point, float amount)> pendingBlasts = new();
        private readonly List<Unit> blastTargets = new();

        private void ResetSpecialUpgrades()
        {
            volatileLevel = regenLevel = ricochetLevel = 0;
            regenTimer = 0f;
            pendingBlasts.Clear();
            cueEnraged = false;
            enragedAlertUntil = 0f;
            heliGunTimer = 0f;
        }

        /// <summary>Volatile ammo: destroyed tanks burst, damaging their neighbours (and can chain).</summary>
        private void QueueVolatile(Vector3 point)
        {
            if (volatileLevel > 0) pendingBlasts.Enqueue((point, damage * (.5f + .25f * volatileLevel) * (Has(Evolution.Reactor) ? 2f : 1f)));
        }

        private void ProcessBlasts()
        {
            // A few per frame so a chain reaction ripples outwards instead of resolving instantly.
            for (int n = 0; n < 6 && pendingBlasts.Count > 0; n++)
            {
                var blast = pendingBlasts.Dequeue();
                battleEffects.ShellImpact(blast.point + Vector3.up * .3f, Vector3.down, false);
                blastTargets.Clear();
                foreach (var enemy in enemyIndex.Query(blast.point, blast.point, 3.5f + MaxEnemyHitRadius))
                {
                    float reach = 3.5f + enemy.HitRadius;
                    if ((enemy.HitCenter - blast.point).sqrMagnitude <= reach * reach) blastTargets.Add(enemy);
                }
                foreach (var enemy in blastTargets)
                {
                    if (enemy.Health <= 0f || enemy.Dying) continue;
                    var direction = Vector3.ProjectOnPlane(enemy.Body.position - blast.point, Vector3.up).normalized;
                    if (direction.sqrMagnitude < .001f) direction = Vector3.right;
                    DamageEnemy(enemy, blast.amount, direction, .75f, true);
                }
            }
        }

        /// <summary>Auto-repair: 1 HP every 3 s per rank.</summary>
        private void TickRegen(float dt)
        {
            if (health <= 0 || regenLevel == 0 || health >= MaxHealth)
            {
                regenTimer = 0f;
                return;
            }
            regenTimer += dt;
            float interval = 3f / regenLevel;
            while (regenTimer >= interval)
            {
                regenTimer -= interval;
                health = CountRecovery(Mathf.Min(MaxHealth, health + 1));
            }
        }

        private readonly List<Unit> ricochetCandidates = new();

        /// <summary>Ricochet: a shell that hits bounces once more towards the nearest other tank within 12 m.</summary>
        private void Ricochet(Shot shot, Unit hit, Vector3 point)
        {
            Unit best = null;
            float bestDistance = 12f * 12f;
            ricochetCandidates.Clear();
            ricochetCandidates.AddRange(enemyIndex.Query(point, point, 12f));
            foreach (var enemy in ricochetCandidates)
            {
                if (enemy == hit || enemy.Airborne || enemy.Health <= 0f) continue;
                float d = (enemy.HitCenter - point).sqrMagnitude;
                if (d < bestDistance) { bestDistance = d; best = enemy; }
            }
            if (best == null) return;
            sound?.Play(TankAudio.Sound.Ricochet, .85f, 0f);
            var start = point + Vector3.up * .25f;
            FireShell(start, (best.HitCenter - start).normalized, false);
            var bounced = shots[^1];
            bounced.Bounces = shot.Bounces - 1;
            bounced.Ignore = hit;
            bounced.Pierce = 0;
            bounced.Damage = shot.Damage;
            shots[^1] = bounced;
        }

        // ================================================================ boss second phase
        private bool cueEnraged;
        private float enragedAlertUntil, heliGunTimer;
        private bool BossEnraged(Unit unit) => unit != null && unit.Health <= unit.MaxHealth * .5f;

        private void WatchBossPhase()
        {
            bool enraged = BossEnraged(activeBoss);
            if (enraged && !cueEnraged)
            {
                enragedAlertUntil = Time.time + 3f;
                sound?.Play(TankAudio.Sound.BossHorn, .9f, 0f);
                PushEvent("Boss enraged - new attack pattern!");
            }
            cueEnraged = enraged;
        }

        /// <summary>Phase 2 helicopter: door gun bursts between bomb runs.</summary>
        private void HelicopterGun(Unit unit, float dt)
        {
            if (!BossEnraged(unit)) return;
            heliGunTimer -= dt;
            if (heliGunTimer > 0f) return;
            heliGunTimer = 2.6f;
            var origin = unit.Body.position + Vector3.down * .6f;
            var target = tank.position + Vector3.up * PlayerTargetHeight;
            if (TankBattlefield.LineBlocked(origin, target)) return;
            var direction = (target - origin).normalized;
            for (int i = -1; i <= 1; i++)
                FireShell(origin + direction * 2f, Quaternion.Euler(0f, i * 6f, 0f) * direction, true, 6, DamageSource.HeliGun);
        }

        // ================================================================ checkpoint save
        private void SaveCheckpoint()
        {
            if (campaignStage < 0) return;
            var stats = CurrentStats;
            stats.Route = (int)route;
            stats.Operation = (int)operation;
            stats.StageSeed = stageSeed;
            stats.Flags |= stageEntryStats.GetValueOrDefault().Flags & TankSave.StageRewardPaid;
            if(TankEndgame.Special)return;
            TankEndgame.Put("checkpointDifficulty",TankEndgame.Difficulty);
            TankSave.Write(gameObject.scene.name, TankLoadout.Selection, stats);
        }
    }
}
