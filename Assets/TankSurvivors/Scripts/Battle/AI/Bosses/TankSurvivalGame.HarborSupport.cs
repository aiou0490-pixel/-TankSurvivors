using System.Collections.Generic;
using UnityEngine;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        [SerializeField] private GameObject harborDestroyerPrefab, harborMissilePrefab;
        [SerializeField] private Transform[] destroyerBerths;
        [SerializeField] private Material missileTrailMaterial;

        private const float MissileRadius = 3.25f;
        private readonly List<Unit> harborSupport = new();
        private readonly List<HarborMissile> harborMissiles = new();
        private float nextHarborSupport;

        private struct HarborMissile
        {
            public Transform Visual;
            public LineRenderer Warning;
            public Vector3 Start, Target;
            public float Age, FlightSeconds;
        }

        private void ResetHarborSupport()
        {
            foreach (var missile in harborMissiles) ReleaseHarborMissile(missile);
            harborMissiles.Clear();
            harborSupport.Clear();
            nextHarborSupport = 32f;
        }

        private void UpdateHarborSupport(float dt)
        {
            if (harborDestroyerPrefab == null || harborMissilePrefab == null) return;
            if (elapsed >= nextHarborSupport && enemies.Count < maxAliveEnemies)
            {
                SpawnHarborSupport();
                nextHarborSupport = elapsed + 22f;
            }

            foreach (var support in harborSupport)
            {
                if (support.Dying || support.Health <= 0f) continue;
                if (elapsed < support.Reload) continue;
                LaunchHarborMissile(support.Body);
                support.Reload = elapsed + Random.Range(11f, 16f);
            }

            for (int i = harborMissiles.Count - 1; i >= 0; i--)
            {
                var missile = harborMissiles[i];
                missile.Age += dt;
                float progress = Mathf.Clamp01(missile.Age / missile.FlightSeconds);
                if (progress >= 1f)
                {
                    battleEffects.TankExplosion(missile.Target + Vector3.up * .15f);
                    var delta = Vector3.ProjectOnPlane(tank.position - missile.Target, Vector3.up);
                    if (delta.sqrMagnitude <= MissileRadius * MissileRadius
                        && !TankBattlefield.LineBlocked(missile.Target + Vector3.up * .7f, tank.position + Vector3.up * PlayerTargetHeight))
                        HurtPlayer(9, DamageSource.Missile);
                    ReleaseHarborMissile(missile);
                    harborMissiles.RemoveAt(i);
                    continue;
                }

                var point = MissilePosition(missile, progress);
                var ahead = MissilePosition(missile, Mathf.Min(1f, progress + .01f));
                missile.Visual.SetPositionAndRotation(point, Quaternion.LookRotation(ahead - point));
                harborMissiles[i] = missile;
            }
        }

        private void SpawnHarborSupport()
        {
            foreach (var berth in destroyerBerths)
            {
                if (berth == null || harborSupport.Exists(unit => unit.Body.position == berth.position)) continue;
                var body = Instantiate(harborDestroyerPrefab, berth.position, berth.rotation, transform).transform;
                var unit = new Unit
                {
                    Body = body, NavalSupport = true, Health = 12f, MaxHealth = 12f,
                    Reload = elapsed + Random.Range(5f, 8f), SpawnOrder = spawnOrder++
                };
                harborSupport.Add(unit);
                enemies.Add(unit);
                return;
            }
        }

        private void RemoveHarborSupport(Unit unit)
        {
            harborSupport.Remove(unit);
            nextHarborSupport = Mathf.Max(nextHarborSupport, elapsed + 22f);
        }

        private void LaunchHarborMissile(Transform ship)
        {
            var start = ship.position + Vector3.up * 3.2f;
            var target = ClampToArena(tank.position, arenaLimit);
            target.y = TankBattlefield.HeightAt(target) + .2f;
            var visual = Instantiate(harborMissilePrefab, start, Quaternion.identity, transform).transform;
            var trail = visual.gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = missileTrailMaterial;
            trail.time = .85f;
            trail.startWidth = .5f;
            trail.endWidth = 0f;
            trail.startColor = new Color(1f, .66f, .28f, 1f);
            trail.endColor = new Color(.6f, .66f, .7f, 0f);
            var warning = CreateStrikeWarning("Missile impact warning");
            ShowStrikeWarning(warning, target, MissileRadius);
            harborMissiles.Add(new HarborMissile
            {
                Visual = visual, Warning = warning, Start = start, Target = target,
                FlightSeconds = Mathf.Max(2.6f, Vector3.Distance(start, target) / 43f)
            });
        }

        private static Vector3 MissilePosition(HarborMissile missile, float progress)
            => Vector3.Lerp(missile.Start, missile.Target, progress) + Vector3.up * (Mathf.Sin(progress * Mathf.PI) * 19f);

        private void ReleaseHarborMissile(HarborMissile missile)
        {
            missile.Visual.gameObject.SetActive(false);
            missile.Warning.enabled = false;
            Destroy(missile.Visual.gameObject);
            Destroy(missile.Warning.gameObject);
        }
    }
}
