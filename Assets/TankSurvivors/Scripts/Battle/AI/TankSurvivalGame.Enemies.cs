using System.Collections.Generic;
using UnityEngine;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        [SerializeField, Min(.1f)] private float firstSpawnDelay = 9.5f;
        [SerializeField, Min(.2f)] private float initialSpawnInterval = 11f;
        [SerializeField, Min(.2f)] private float minimumSpawnInterval = 9f;
        [SerializeField, Min(1)] private int maxAliveEnemies = 80;
        [SerializeField] private GameObject[] enemyTankPrefabs;
        [SerializeField] private Material enemyMaterial;
        [SerializeField] private TankStreetNavigation streetNavigation;

        private const int MaxCachedEnemies = 64;
        private readonly Dictionary<GameObject, Stack<Unit>> enemyPool = new();
        private int cachedEnemyCount;
        private readonly List<Unit> enemies = new(80);
        private readonly List<Unit> pendingEnemyDeaths = new();
        private readonly TankSpatialIndex<Unit> enemyIndex = new();
        private int spawnOrder;
        private int previousEnemyModel = -1;
        private float spawnTimer;
        private const float EnemyModelScale = 2f;
        private const float EnemyGroundOffset = 1.45f;
        private const float MaxEnemyHitRadius = 2.85f;

        private sealed class Unit
        {
            public Transform Body;
            public GameObject Prefab;
            /// <summary>Kill-feed / marker name, built once per spawn (role and model can change on reuse).</summary>
            public string DisplayName;
            public TankTrackRig Tracks;
            public TankEnemyGunRig Gun;
            public TankTreadMotion Treads;
            public float Health;
            public float Speed, Reload, NextCollision;
            public Vector3 Anchor, EscapeDirection;
            public float Stalled, Detour;
            public int AvoidSide = 1;
            public int SpawnOrder;
            public BossKind Boss;
            public float MaxHealth;
            public bool NavalSupport;
            public EnemyRole Role;
            public RoleProfile Profile => RoleProfiles[(int)Role];
            public Trait Trait;
            public bool DepotRaider, Ace;
            public float LastHit = -9f;
            public Vector3 KnockbackVelocity;
            public float DeathTimer;
            public bool Dying;
            public bool BossDeathPending;
            public bool ShiftDeflected;
            public bool Airborne => Boss == BossKind.Helicopter;
            public float HitRadius => Airborne ? MaxEnemyHitRadius : Boss == BossKind.Pmc ? 1.9f : 1.35f;
            public float ContactRadius => Boss == BossKind.Pmc ? PmcRadius : EnemyRadius;
            public Vector3 HitCenter => Body.position + Vector3.up * (Airborne ? 0f : .23f);
        }

        /// <summary>
        /// Shared fire budget: with many tanks on the field each one reloads a little slower, so a crowd is a threat
        /// to manoeuvre around rather than a wall of unavoidable shells.
        /// </summary>
        private float FireBudget => 1f + .12f * Mathf.Max(0, enemies.Count - 4);

        private void MoveEnemies(float dt)
        {
            pendingEnemyDeaths.Clear();
            float aimDt = GetEnemyAimDelta(dt);
            float pace = Mathf.Min(7f, 3.2f + elapsed * .026f);
            var playerPosition = tank.position;
            var playerCenter = playerPosition + Vector3.up * PlayerTargetHeight;
            foreach (var enemy in enemies)
            {
                if (enemy.Dying)
                {
                    TickEnemyKnockback(enemy, dt, true);
                    enemy.DeathTimer -= dt;
                    if (enemy.DeathTimer <= 0f) pendingEnemyDeaths.Add(enemy);
                    continue;
                }
                if (shiftDashing)
                {
                    ApplyPendingDashDeflection(enemy);
                    if (enemy.ShiftDeflected) continue;
                }
                if (enemy.NavalSupport)
                {
                    TickEnemyKnockback(enemy, dt, false);
                    if (shiftDashing) ApplyPendingDashDeflection(enemy);
                    continue;
                }
                if (enemy.Boss != BossKind.None)
                {
                    MoveBoss(enemy, dt);
                    TickEnemyKnockback(enemy, dt, false);
                    if (shiftDashing) ApplyPendingDashDeflection(enemy);
                    continue;
                }
                if (enemy.Trait == Trait.Regen && Time.time - enemy.LastHit > 2f)
                    enemy.Health = Mathf.Min(enemy.MaxHealth,enemy.Health + dt * enemy.MaxHealth * .05f);
                var profile = enemy.Profile;
                var position = enemy.Body.position;
                var previousPosition = position;
                var offset = Flat(playerPosition - position);
                float range = offset.magnitude;
                var heading = enemy.Body.forward;
                heading.y = 0f;
                Quaternion rotation = Quaternion.LookRotation(heading);
                var toPlayer = offset.normalized;
                // Depot raiders drive for the depot and siege it; everyone else hunts the player.
                bool raiding = enemy.DepotRaider && DepotActive;
                var depotOffset = raiding ? Flat(depotPosition - position) : Vector3.zero;
                float goalRange = raiding ? depotOffset.magnitude : range;
                bool inSight = raiding ? goalRange < DepotAttackRange
                    : range < profile.Stop && !TankBattlefield.LineBlocked(
                        enemy.Gun != null ? enemy.Gun.AimOrigin : position + Vector3.up * .46f, playerCenter);
                if (goalRange > .05f)
                {
                    enemy.Detour -= dt;
                    // While following a chosen detour, the normal path would immediately be discarded.
                    bool followingDetour = !inSight && enemy.Detour > 0f && enemy.Stalled + dt <= 1.6f;
                    var desired = followingDetour ? enemy.EscapeDirection : raiding ? depotOffset / goalRange
                        : streetNavigation != null ? streetNavigation.DirectionToPlayer(position, playerPosition) : toPlayer;
                    if (inSight || Flat(position - enemy.Anchor).sqrMagnitude > .64f)
                    {
                        enemy.Anchor = position;
                        enemy.Stalled = 0f;
                        if (inSight) enemy.Detour = 0f;
                    }
                    else if ((enemy.Stalled += dt) > 1.6f)
                    {
                        enemy.Stalled = 0f;
                        enemy.AvoidSide *= -1;
                        for (int i = 0; i < 5; i++)
                        {
                            float angle = i == 4 ? 180f : (i < 2 ? 85f : 130f) * (i % 2 == 0 ? 1 : -1) * enemy.AvoidSide;
                            var candidate = Quaternion.Euler(0, angle, 0) * (desired.sqrMagnitude > .01f ? desired.normalized : heading);
                            var destination = position + candidate * 2.4f;
                            if (Flat(ClampToArena(destination, arenaLimit - EnemyRadius) - destination).sqrMagnitude > .01f
                                || TankBattlefield.CoverAt(destination, EnemyRadius)
                                || TankTravelLimit(position, candidate * 2.4f, EnemyRadius, enemy, out _, out _) < .96f) continue;
                            enemy.EscapeDirection = candidate;
                            enemy.Detour = 1.45f;
                            break;
                        }
                    }
                    if (enemy.Detour > 0f) desired = enemy.EscapeDirection;
                    if (desired.sqrMagnitude < .0001f) desired = heading;
                    if (TankBattlefield.CoverAt(position + desired * 2.5f, EnemyRadius)
                        || TankTravelLimit(position, desired * 2.2f, EnemyRadius, enemy, out _, out _) < .96f)
                        desired = Quaternion.Euler(0f, 72f * enemy.AvoidSide, 0f) * desired;

                    rotation = Quaternion.RotateTowards(rotation, Quaternion.LookRotation(desired), 105f * aimDt);
                    float requested = inSight ? 0f : pace * profile.Speed * (enemy.Trait == Trait.Haste ? 1.4f : 1f);
                    enemy.Speed = Mathf.MoveTowards(enemy.Speed, requested, (requested == 0f ? 4.8f : 2.7f) * dt);
                    var travel = rotation * Vector3.forward * (enemy.Speed * dt);
                    travel = ClampToArena(position + travel, arenaLimit - EnemyRadius) - position;
                    position += MoveWithTankCollision(position, travel, EnemyRadius, enemy, enemy.Speed, dt,
                        groundY: position.y - EnemyGroundOffset);
                }

                var forward = rotation * Vector3.forward;
                bool moved = position.x != previousPosition.x || position.z != previousPosition.z;
                var priorHeading = heading.normalized;
                bool turned = (priorHeading - forward).sqrMagnitude > .00000001f;
                float? groundHeight = null;
                if (moved || turned)
                {
                    if (moved)
                    {
                        groundHeight = TankBattlefield.HeightAt(position) + EnemyGroundOffset;
                        position.y = Mathf.Max(position.y, groundHeight.Value);
                    }
                    enemy.Body.SetPositionAndRotation(position, TankBattlefield.GroundRotation(position, rotation, .78f * EnemyModelScale, .47f * EnemyModelScale));
                    if (moved) enemyIndex.Move(enemy, previousPosition, position);
                    if (enemy.Tracks != null || enemy.Treads != null)
                    {
                        var travelHeading = (priorHeading + forward).normalized;
                        float displacement = Vector3.Dot(position - previousPosition, travelHeading);
                        float turn = Vector3.SignedAngle(heading, forward, Vector3.up);
                        enemy.Tracks?.Advance(displacement / EnemyModelScale, turn * Mathf.Deg2Rad);
                        enemy.Treads?.Advance(displacement / EnemyModelScale, turn * Mathf.Deg2Rad);
                    }
                }
                TickEnemyKnockback(enemy, dt, false, groundHeight);
                if (shiftDashing) ApplyPendingDashDeflection(enemy);
                enemy.Reload -= dt;
                if (raiding && inSight && range > profile.Range && enemy.Reload <= 0f)
                {
                    // Aim at the depot. The first impact determines what takes damage.
                    var muzzlePoint = position + Vector3.up * 1.2f;
                    var aim = depotPosition + Vector3.up * 1.4f;
                    FireShell(muzzlePoint + (aim - muzzlePoint).normalized * 1.6f, (aim - muzzlePoint).normalized, true, source: profile.Source);
                    enemy.Reload = Random.Range(3.5f, 5f);
                    continue;
                }
                var gun = enemy.Gun;
                if (gun != null) gun.AimAt(playerCenter, aimDt);
                if (enemy.Reload > 0f || PlayerConcealed || range < 3.4f || range > profile.Range) continue;

                Vector3 start, direction;
                if (gun != null)
                {
                    if (!gun.TryGetShot(playerCenter, out start, out direction)) continue;
                }
                else
                {
                    if (Vector3.Dot(forward, toPlayer) <= .92f) continue;
                    start = position + Vector3.up * .46f + toPlayer * 1.45f;
                    if (TankBattlefield.LineBlocked(position, start) || TankBattlefield.LineBlocked(start, playerCenter)) continue;
                    direction = (playerCenter - start).normalized;
                }
                FireShell(start, direction, true, profile.ShellDamage, profile.Source);
                if (gun != null) gun.AdvanceMuzzle();
                enemy.Reload = Random.Range(3.5f, 5f) * FireBudget * profile.Reload * RouteReload;

            }
            foreach (var enemy in pendingEnemyDeaths) FinalizeEnemyDeath(enemy);
        }

        private void TickEnemyKnockback(Unit enemy, float dt, bool dying, float? groundHeight = null)
        {
            // Flight and harbor movement own the height of live aircraft and ships.
            if (!dying && (enemy.Airborne || enemy.NavalSupport || enemy.Boss == BossKind.Battleship))
            {
                enemy.KnockbackVelocity = Vector3.zero;
                return;
            }
            float groundOffset = enemy.Boss == BossKind.Pmc ? PmcGroundOffset : EnemyGroundOffset;
            if (enemy.KnockbackVelocity.sqrMagnitude < .0025f)
            {
                var resting = enemy.Body.position;
                float restingFloor = groundHeight ?? (TankBattlefield.HeightAt(resting) + groundOffset);
                if (resting.y > restingFloor + .001f)
                {
                    resting.y = Mathf.MoveTowards(resting.y, restingFloor, 8f * dt);
                    enemy.Body.position = resting;
                }
                enemy.KnockbackVelocity = Vector3.zero;
                return;
            }
            var previous = enemy.Body.position;
            var position = previous;
            var horizontal = Vector3.ProjectOnPlane(enemy.KnockbackVelocity, Vector3.up);
            position += horizontal * dt;
            float floor = TankBattlefield.HeightAt(position) + groundOffset;
            if (position.y > floor || enemy.KnockbackVelocity.y > 0f)
            {
                enemy.KnockbackVelocity.y -= 11f * dt;
                position.y += enemy.KnockbackVelocity.y * dt;
                if (position.y <= floor)
                {
                    position.y = floor;
                    enemy.KnockbackVelocity.y = 0f;
                }
            }
            else position.y = floor;
            bool naval = enemy.NavalSupport || enemy.Boss == BossKind.Battleship;
            if (!naval) position = ClampToArena(position, arenaLimit - (enemy.Airborne ? 0f : EnemyRadius));
            enemy.Body.position = position;
            if (!naval) enemyIndex.Move(enemy, previous, position);
            enemy.KnockbackVelocity = new Vector3(horizontal.x, enemy.KnockbackVelocity.y, horizontal.z)
                * Mathf.Exp((dying ? -3.1f : -5f) * dt);
            if (!dying && enemy.KnockbackVelocity.sqrMagnitude < .01f)
                enemy.KnockbackVelocity = Vector3.zero;
        }

        private void ApplyPendingDashDeflection(Unit enemy)
        {
            if (enemy == null || enemy.Dying || enemy.Health <= 0f || enemy.ShiftDeflected
                || !pendingShiftCollisions.TryGetValue(enemy, out var hit)) return;
            enemy.ShiftDeflected = true;
            var previous = enemy.Body.position;
            var offset = Flat(previous - hit.pathPoint);
            float alongPath = Vector3.Dot(offset, hit.direction);
            var side = offset - hit.direction * alongPath;
            if (side.sqrMagnitude < .001f)
                side = Vector3.Cross(Vector3.up, hit.direction) * ((enemy.SpawnOrder & 1) == 0 ? 1f : -1f);
            side.Normalize();
            float clearance = PlayerRadius + .55f;
            float requiredLateral = Mathf.Sqrt(Mathf.Max(0f, clearance * clearance - alongPath * alongPath));
            float lateralDistance = Mathf.Max(.8f, requiredLateral - (offset - hit.direction * alongPath).magnitude);
            var position = previous + side * lateralDistance;
            position = ClampToArena(position, arenaLimit - (enemy.Airborne ? 0f : EnemyRadius));
            if (!enemy.Airborne)
                position.y = Mathf.Max(previous.y, TankBattlefield.HeightAt(position) + EnemyGroundOffset);
            enemy.Body.position = position;
            enemyIndex.Move(enemy, previous, position);
        }
    }
}
