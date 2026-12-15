using System.Collections.Generic;
using UnityEngine;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        [SerializeField, Min(1)] private int hostileShellDamage = 5;
        [SerializeField] private Material hostileShellMaterial, shellMaterial;

        private const float PlayerShellSpeed = 52f;
        private const float HostileShellSpeed = 19f;
        private const float ShellLifetime = 1.5f;
        private const float PlayerShellRange = 43.5f;

        private readonly List<Shot> shots = new(128);
        private struct Shot
        {
            public MeshRenderer Visual;
            public Vector3 Direction;
            public float Life;
            public bool Hostile;
            public DamageSource Source;
            public int Damage;
            public int MovingTrainingShot;
            public int Pierce;
            public int Bounces;
            public Unit Ignore;
        }

        private void FireShell(Vector3 start, Vector3 direction, bool hostile, int bossDamage = 0, DamageSource source = DamageSource.EnemyShell)
        {
            var material = hostile && hostileShellMaterial != null ? hostileShellMaterial : shellMaterial;
            var shape = hostile ? new Vector3(.27f, .27f, .67f) : new Vector3(.23f, .23f, .48f);
            var visual = visualPool.Rent(hostile ? "Hostile Shell" : "Shell", start, Quaternion.LookRotation(direction), shape, material);
            shots.Add(new Shot { Visual = visual, Direction = direction, Hostile = hostile, Source = source, Life = hostile ? ShellLifetime : PlayerShellRange / PlayerShellSpeed,
                MovingTrainingShot = !hostile && trainingRange != null ? trainingRange.MovingShot : 0,
                Damage = hostile ? (bossDamage > 0 ? bossDamage : hostileShellDamage) : damage, Pierce = hostile ? 0 : pierce, Bounces = hostile ? 0 : ricochetLevel + (Has(Evolution.RicochetPlus) ? 2 : 0) });
            if (hostile) sound?.PlayAt(TankAudio.Sound.EnemyCannon, start, .55f);
        }

        private void MoveShots(float dt)
        {
            for (int i = shots.Count - 1; i >= 0; i--)
            {
                var shot = shots[i];
                var transform = shot.Visual.transform;
                var start = transform.position;
                var travel = shot.Direction * ((shot.Hostile ? HostileShellSpeed : PlayerShellSpeed) * Mathf.Min(dt, shot.Life));
                var end = start + travel;
                Unit hit = null;
                float obstacle = TankBattlefield.ShotLimit(start, travel, out var hitCover);
                float firstAlongPath = obstacle;
                float playerFraction = 1f;
                bool hitPlayer = shot.Hostile && health > 0
                    && TankBattlefield.IntersectsTank(start, travel, tank.position + Vector3.up * PlayerTargetHeight, 1.55f, out playerFraction)
                    && playerFraction <= obstacle;
                if (hitPlayer)
                {
                    firstAlongPath = playerFraction;
                    HurtPlayer(shot.Damage, shot.Source);
                }
                if (!shot.Hostile)
                {
                    hit = FindShellTarget(start, travel, obstacle, hitCover, out firstAlongPath, shot.Ignore);
                    if (InterceptCourier(start, travel, firstAlongPath, shot.Damage))
                    {
                        battleEffects.ShellImpact(start,shot.Direction,false);
                        visualPool.Return(shot.Visual);
                        shots.RemoveAt(i);
                        continue;
                    }
                    if (hit != null)
                    {
                        DamageEnemy(hit, shot.Damage, shot.Direction);
                        Splash(start + travel * firstAlongPath, shot.Damage, hit);
                        if (shot.Bounces > 0) Ricochet(shot, hit, start + travel * firstAlongPath);
                    }
                }

                if (!hitPlayer && hit == null)
                {
                    if (shot.Hostile && hitCover != null && hitCover == depotHull) DamageDepot(shot.Damage);
                    else DamageNeutralVehicle(hitCover, shot.Damage);
                    if (!shot.Hostile && hitCover != null) trainingRange?.RegisterHit(hitCover, shot.MovingTrainingShot);
                }

                shot.Life -= dt;
                bool impacted = hitPlayer || hit != null || hitCover != null;
                // Piercing shells keep flying after a hit and ignore the tank they just went through.
                bool pierced = hit != null && shot.Pierce > 0;
                if (pierced)
                {
                    shot.Pierce--;
                    shot.Ignore = hit;
                }
                if (impacted)
                    battleEffects.ShellImpact(start + travel * firstAlongPath, shot.Direction, shot.Hostile);

                if ((impacted && !pierced) || shot.Life <= 0)
                {
                    visualPool.Return(shot.Visual);
                    shots.RemoveAt(i);
                }
                else
                {
                    transform.position = end;
                    shots[i] = shot;
                }
                if (stageCleared || health <= 0) break;
            }
        }

        private Unit FindShellTarget(Vector3 start, Vector3 travel, float obstacle, Collider hitCover, out float fraction, Unit ignore = null)
        {
            fraction = obstacle;
            Unit hit = FindNavalShellTarget(start, travel, ref fraction, hitCover, ignore);
            foreach (var enemy in enemyIndex.QuerySegment(start, start + travel * obstacle, MaxEnemyHitRadius))
            {
                if (enemy == ignore || enemy.Dying || enemy.Health <= 0f) continue;
                if (!TankBattlefield.IntersectsTank(start, travel, enemy.HitCenter, enemy.HitRadius, out float alongPath)
                    || (hitCover != null && alongPath >= obstacle)
                    || alongPath > fraction
                    || (alongPath == fraction && hit != null && enemy.SpawnOrder < hit.SpawnOrder))
                    continue;

                hit = enemy;
                fraction = alongPath;
            }

            return hit;
        }

    }
}
