using System.Collections.Generic;
using UnityEngine;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        private const float PlayerRadius = 2.35f;
        private const float EnemyRadius = 1.9f;
        private const float PmcRadius = 2.25f;
        private const float RamDamageMinimumSpeedFraction = .33f;
        internal const float NavigationClearance = PmcRadius + .2f;
        private const int PlayerCollisionDamage = 2;
        private const float EnemyCollisionDamage = .5f;
        private const float CollisionInterval = .8f;

        private readonly Dictionary<Unit, (Vector3 point, bool shiftDash)> pendingCollisions = new();
        private readonly Dictionary<Unit, (Vector3 pathPoint, Vector3 direction)> pendingShiftCollisions = new();

        private Vector3 MoveWithTankCollision(Vector3 start, Vector3 motion, float radius, Unit movingEnemy = null,
            float impactSpeed = 0f, float contactTime = 0f, float? groundY = null)
        {
            float limit = movingEnemy == null ? arenaLimit : arenaLimit - radius;
            if (motion.sqrMagnitude < .000001f) return Vector3.zero;
            var castOrigin = new Vector3(start.x, (groundY ?? TankBattlefield.HeightAt(start)) + GroundContactHeight, start.z);
            var path = ClampToArena(start + TankBattlefield.Drive(castOrigin, motion, radius), limit) - start;
            float fraction = TankTravelLimit(start, path, radius, movingEnemy, out var normal, out var opponent);
            QueueTankCollision(opponent, start + path * fraction, normal, radius);
            PushSmallProps(castOrigin, path * fraction, radius, impactSpeed, contactTime);
            if (fraction >= 1f) return path;

            var approach = path * fraction;
            var slide = Vector3.ProjectOnPlane(path - approach, normal);
            if (slide.sqrMagnitude < .00001f) return approach;
            var contact = start + approach;
            var adjustedOrigin = contact;
            adjustedOrigin.y = TankBattlefield.HeightAt(contact) + GroundContactHeight;
            var offset = ClampToArena(contact + TankBattlefield.Drive(adjustedOrigin, slide, radius), limit) - contact;
            float slideFraction = TankTravelLimit(contact, offset, radius, movingEnemy, out var slideNormal, out var slideOpponent);
            QueueTankCollision(slideOpponent, contact + offset * slideFraction, slideNormal, radius);
            return approach + offset * slideFraction;
        }

        private float TankTravelLimit(Vector3 start, Vector3 travel, float radius, Unit movingEnemy, out Vector3 normal,
            out Unit opponent)
        {
            opponent = null;
            if (travel.sqrMagnitude < .000001f)
            {
                normal = Vector3.zero;
                return 1f;
            }

            float closest = 1f;
            var surfaceNormal = Vector3.zero;
            if (movingEnemy != null)
            {
                float playerHit = 1f;
                var playerNormal = Vector3.zero;
                if (FindTankContact(start, travel, tank.position, radius + PlayerRadius, ref playerHit, ref playerNormal))
                {
                    if (shiftDashing)
                        QueueShiftDashCollision(movingEnemy, tank.position, tank.forward);
                    else
                    {
                        closest = playerHit;
                        surfaceNormal = playerNormal;
                        opponent = movingEnemy;
                    }
                }
            }

            Unit closestEnemy = null;
            foreach (var enemy in enemyIndex.Query(start, start + travel, radius + PmcRadius))
            {
                if (enemy == movingEnemy || enemy.Airborne || enemy.Dying || enemy.Health <= 0f) continue;
                if (shiftDashing && movingEnemy == null)
                {
                    float dashHit = 1f;
                    var dashNormal = Vector3.zero;
                    if (FindTankContact(start, travel, enemy.Body.position, radius + enemy.ContactRadius, ref dashHit, ref dashNormal))
                        QueueShiftDashCollision(enemy, start + travel * dashHit, travel.normalized);
                    continue;
                }
                bool preferTie = closestEnemy != null && enemy.SpawnOrder < closestEnemy.SpawnOrder;
                if (!FindTankContact(start, travel, enemy.Body.position, radius + enemy.ContactRadius,
                        ref closest, ref surfaceNormal, preferTie)) continue;
                closestEnemy = enemy;
                opponent = movingEnemy == null ? enemy : null;
            }

            normal = surfaceNormal;
            return closest < 1f ? Mathf.Max(0f, closest - .025f / travel.magnitude) : 1f;
        }

        private void QueueTankCollision(Unit opponent, Vector3 center, Vector3 normal, float radius)
        {
            if (opponent == null || opponent.Dying || elapsed < opponent.NextCollision) return;
            var point = center - normal * radius;
            point.y = TankBattlefield.HeightAt(point) + GroundContactHeight;
            pendingCollisions.TryAdd(opponent, (point, shiftDashing));
        }

        private void QueueShiftDashCollision(Unit enemy, Vector3 pathPoint, Vector3 direction)
        {
            if (enemy == null || enemy.Dying || enemy.Health <= 0f) return;
            direction = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
            if (direction.sqrMagnitude < .001f) direction = tank.forward;
            pendingShiftCollisions.TryAdd(enemy, (pathPoint, direction));
        }

        private void ResolvePendingShiftCollisions()
        {
            foreach (var collision in pendingShiftCollisions)
            {
                var enemy = collision.Key;
                enemy.ShiftDeflected = false;
                if (enemy.Dying || enemy.Health <= 0f) continue;
                enemy.NextCollision = elapsed + CollisionInterval;
                battleEffects.TankCollision(enemy.Body.position + Vector3.up * .25f, dashImpact: true);
                var direction = Vector3.ProjectOnPlane(enemy.Body.position - tank.position, Vector3.up).normalized;
                if (direction.sqrMagnitude < .001f) direction = collision.Value.direction;
                DamageEnemy(enemy, RamDamageDealt * 3f, direction, 1.5f);
            }
            pendingShiftCollisions.Clear();
        }

        private void ResolveTankCollisions()
        {
            foreach (var collision in pendingCollisions)
            {
                if (health <= 0) break;
                var enemy = collision.Key;
                if (enemy.Dying || enemy.Health <= 0f) continue;
                enemy.NextCollision = elapsed + CollisionInterval;
                bool dashImpact = shiftDashing || collision.Value.shiftDash;
                battleEffects.TankCollision(collision.Value.point, dashImpact || Dashing);
                int contactDamage = enemy == activeBoss && bossPhase == BossPhase.Charge ? 10 : PlayerCollisionDamage;
                if (dashImpact || Mathf.Abs(driveSpeed) >= speed * RamDamageMinimumSpeedFraction)
                {
                    var direction = Vector3.ProjectOnPlane(enemy.Body.position - tank.position, Vector3.up).normalized;
                    float multiplier = dashImpact ? 3f : 1f;
                    DamageEnemy(enemy, RamDamageDealt * multiplier, direction, .5f * multiplier);
                }
                HurtPlayer(RamDamageTaken(contactDamage), enemy.Boss == BossKind.Pmc ? DamageSource.PmcRam : DamageSource.TankRam, true);
                if (stageCleared) break;
            }

            pendingCollisions.Clear();
        }

        private static bool FindTankContact(Vector3 start, Vector3 travel, Vector3 other, float radius,
            ref float closest, ref Vector3 surfaceNormal, bool preferTie = false)
        {
            other.y = start.y;
            var offset = start - other;
            if (Vector3.Dot(offset, travel) >= 0f) return false;
            if (!TankBattlefield.IntersectsTank(start, travel, other, radius, out float hit)
                || hit > closest || (!preferTie && hit == closest)) return false;
            closest = hit;
            surfaceNormal = (offset + travel * hit).normalized;
            if (surfaceNormal.sqrMagnitude < .001f) surfaceNormal = -travel.normalized;
            return true;
        }

        private readonly Collider[] propContacts = new Collider[20];
        private TankCrushableProp[] crushableProps;

        private void RestoreCrushableProps()
        {
            foreach (var prop in crushableProps) prop.Restore();
            if (crushableProps.Length > 0) Physics.SyncTransforms();
        }

        private void PushSmallProps(Vector3 origin, Vector3 travel, float radius, float speed, float dt)
        {
            if (crushableProps.Length == 0 || travel.sqrMagnitude < .000001f || dt <= 0f) return;
            var direction = Vector3.ProjectOnPlane(travel, Vector3.up).normalized;
            int count = Physics.OverlapCapsuleNonAlloc(origin, origin + travel, radius, propContacts,
                1 << TankCrushableProp.PropLayer, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (!propContacts[i].TryGetComponent<TankCrushableProp>(out var prop)) continue;
                if (Vector3.Dot(prop.transform.position - origin, direction) < 0f) continue;
                if (prop.Push(direction, speed, dt))
                    battleEffects.TankCollision(prop.transform.position + Vector3.up * .45f);
            }
        }

        [SerializeField] private TankRailCrossing railCrossing;

        private void UpdateRailCrossing(float dt)
        {
            if (railCrossing == null) return;
            if (!railCrossing.Tick(dt)) return;

            if (railCrossing.HitsTank(tank.position, PlayerRadius))
            {
                HitByTrain();
                return;
            }

            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                var enemy = enemies[i];
                if (enemy.Airborne || enemy.NavalSupport || enemy.Boss == BossKind.Battleship) continue;
                if (railCrossing.HitsTank(enemy.Body.position, enemy.ContactRadius))
                    DamageEnemy(enemy, enemy.Health);
            }
        }
    }
}
