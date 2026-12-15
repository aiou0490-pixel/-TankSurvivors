using System.Collections.Generic;
using UnityEngine;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        private bool minionSpawningLocked;

        private void UpdateEnemySpawning(float dt)
        {
            if (minionSpawningLocked || activeBoss != null) return;
            spawnTimer -= dt;
            if (spawnTimer > 0f) return;

            // Survivors pacing: a steady stream from the start that keeps thickening, denser on later stages.
            int stage = Mathf.Max(0, campaignStage);
            // Steady curve: each stage starts a notch harder and tightens over ~2.5 minutes.
            float pacingTime = elapsed;
            float pressure = Mathf.Clamp((pacingTime - 12f) / 30f, 0f, 8f);
            int tier = Mathf.FloorToInt(pressure);
            int batch = Mathf.Min(4, 1 + tier / 2 + (pacingTime < 25f ? 0 : stage));
            float interval = Mathf.Max(minimumSpawnInterval * .33f, (initialSpawnInterval * .6f - pressure * .35f) * (1f - .1f * stage))
                * Mathf.Lerp(1.25f, 1f, pacingTime / 40f) * RouteSpawnFactor;
            // The alive cap grows over time so fights never snowball into a pile-up.
            int aliveCap = Mathf.Min(maxAliveEnemies, Mathf.Max(3, 4 + Mathf.FloorToInt(tier * .7f) + 3 * stage + RouteCapBonus - OperationCapPenalty));
            if(TankEndgame.Current==TankEndgame.Mode.Rush){aliveCap=2;batch=1;interval=14;}
            int remaining = Mathf.Min(batch, aliveCap - enemies.Count);
            if (remaining <= 0)
            {
                spawnTimer = interval;
                return;
            }

            bool spawned = false;
            for (int i = 0; i < remaining; i++)
            {
                if (!SpawnEnemy()) break;
                spawned = true;
            }

            spawnTimer = spawned ? interval : .35f;
        }

        private bool SpawnEnemy()
        {
            if (enemies.Count >= maxAliveEnemies || !TryFindSpawn(out var position)) return false;

            var unit = RentEnemy(PickEnemyModel());
            unit.Role = PickRole();
            unit.Trait = unit.Role == EnemyRole.Elite ? (Trait)Random.Range(1,5) : Trait.None;
            if(TankEndgame.Difficulty>0 && Random.value<TankEndgame.Difficulty*.25f)unit.Trait=(Trait)Random.Range(1,5);
            TankEndgame.Discover("Role."+unit.Role);
            unit.DisplayName = null;
            unit.Ace = false;
            unit.DepotRaider = RollDepotRaider();
            unit.KnockbackVelocity = Vector3.zero;
            unit.DeathTimer = 0f;
            unit.Dying = false;
            unit.BossDeathPending = false;
            unit.ShiftDeflected = false;
            unit.Body.localScale = Vector3.one * (EnemyModelScale * unit.Profile.Scale);
            unit.LastHit = -9f;
            position.y = TankBattlefield.HeightAt(position) + EnemyGroundOffset;
            var facing = Vector3.ProjectOnPlane(tank.position - position, Vector3.up);
            var rotation = TankBattlefield.GroundRotation(position, Quaternion.LookRotation(facing), .78f * EnemyModelScale, .47f * EnemyModelScale);
            unit.Body.SetPositionAndRotation(position, rotation);
            unit.Body.gameObject.SetActive(true);
            unit.Tracks?.ResetTracks();
            unit.Treads?.ResetTracks();
            unit.Gun?.ResetAim();

            unit.Health = unit.MaxHealth = EnemyDurability * unit.Profile.Health*(1+.30f*TankEndgame.Difficulty);
            unit.Speed = 0f;
            unit.Anchor = position;
            unit.Stalled = unit.Detour = 0f;
            unit.NextCollision = 0f;
            unit.Reload = Random.Range(1.1f, 3.8f);
            unit.AvoidSide = Random.value < .5f ? -1 : 1;
            unit.SpawnOrder = spawnOrder++;
            enemies.Add(unit);
            enemyIndex.Add(unit, position);
            return true;
        }

        private GameObject PickEnemyModel()
        {
            int count = enemyTankPrefabs?.Length ?? 0;
            if (count == 0) return null;
            bool skipPrevious = count > 1 && previousEnemyModel >= 0;
            int selected = Random.Range(0, skipPrevious ? count - 1 : count);
            if (skipPrevious && selected >= previousEnemyModel) selected++;
            previousEnemyModel = selected;
            return enemyTankPrefabs[selected];
        }

        private Unit RentEnemy(GameObject prefab)
        {
            if (prefab != null && enemyPool.TryGetValue(prefab, out var pool) && pool.Count > 0)
            {
                cachedEnemyCount--;
                return pool.Pop();
            }

            var body = new GameObject(prefab != null ? prefab.name : "Enemy Tank").transform;
            body.SetParent(transform, false);
            body.localScale = Vector3.one * EnemyModelScale;
            if (prefab != null)
                Instantiate(prefab, body, false);
            else
                Part("Tank Placeholder", PrimitiveType.Cube, body, Vector3.zero, new Vector3(1.15f, 1.1f, 1.35f), enemyMaterial);
            return new Unit
            {
                Body = body, Prefab = prefab,
                Tracks = body.GetComponentInChildren<TankTrackRig>(),
                Treads = body.GetComponentInChildren<TankTreadMotion>(),
                Gun = body.GetComponentInChildren<TankEnemyGunRig>()
            };
        }

        private void ReleaseEnemy(Unit unit)
        {
            unit.Body.gameObject.SetActive(false);
            if (unit.Prefab == null || cachedEnemyCount >= MaxCachedEnemies)
            {
                Destroy(unit.Body.gameObject);
                return;
            }

            if (!enemyPool.TryGetValue(unit.Prefab, out var pool))
            {
                pool = new Stack<Unit>();
                enemyPool.Add(unit.Prefab, pool);
            }

            pool.Push(unit);
            cachedEnemyCount++;
        }

        private bool TryFindSpawn(out Vector3 position)
        {
            const float playerSpawnClearance = 20f;
            const float playerSpawnClearanceSqr = playerSpawnClearance * playerSpawnClearance;
            float phase = Random.Range(0f, Mathf.PI * 2f);
            float edge = arenaLimit - PmcRadius;
            for (int i = 0; i < 24; i++)
            {
                float angle = phase + i * 2.399963f;
                float range = i < 12 ? Random.Range(22f, 31f) : Random.Range(17f, 37f);
                var offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * range;
                var candidate = tank.position + offset;
                if (Vector3.ProjectOnPlane(candidate - tank.position, Vector3.up).sqrMagnitude < playerSpawnClearanceSqr) continue;
                if (Mathf.Abs(candidate.x) > edge || candidate.z < -edge || candidate.z > NorthTravelLimit(edge)
                    || TankBattlefield.CoverAt(candidate, NavigationClearance)
                    || (streetNavigation != null && !streetNavigation.CanReach(candidate))) continue;

                bool occupied = false;
                foreach (var enemy in enemyIndex.Query(candidate, candidate, PmcRadius * 2f + .5f))
                {
                    if (enemy.Airborne) continue;
                    var separation = Vector3.ProjectOnPlane(candidate - enemy.Body.position, Vector3.up);
                    float requiredGap = enemy.ContactRadius + PmcRadius + .5f;
                    if (separation.sqrMagnitude >= requiredGap * requiredGap) continue;
                    occupied = true;
                    break;
                }
                if (occupied) continue;
                position = candidate;
                return true;
            }

            position = default;
            return false;
        }
    }
}
