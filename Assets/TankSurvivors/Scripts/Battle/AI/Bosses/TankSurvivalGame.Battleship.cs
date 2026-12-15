using UnityEngine;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        private const float HarborApproachSeconds = 18f;
        private const float DeckStrikeRadius = 4.1f;
        private const float BroadsideRange = 43f;

        [UnityEngine.Serialization.FormerlySerializedAs("destroyerBossPrefab")]
        [SerializeField] private GameObject battleshipBossPrefab;
        [UnityEngine.Serialization.FormerlySerializedAs("destroyerBossTime")]
        [SerializeField, Min(0f)] private float battleshipBossTime;
        [SerializeField] private Transform harborEntry, harborBerth;

        private enum NavalPhase { Inbound, Hold, Warning }
        private NavalPhase navalPhase;
        private bool battleshipSpawned, broadside;
        private int navalAttacks;
        private float approachProgress;
        private Vector3 navalAim;
        private bool BattleshipScheduled => battleshipBossPrefab != null && battleshipBossTime > 0f
            && harborEntry != null && harborBerth != null;

        private void SpawnBattleship()
        {
            ClearMinionsForBossArrival();
            battleshipSpawned = true;
            navalPhase = NavalPhase.Inbound;
            approachProgress = 0f;
            navalAttacks = 0;
            var body = new GameObject("Harbor battleship").transform;
            body.SetParent(transform, false);
            body.SetPositionAndRotation(harborEntry.position, harborEntry.rotation);
            Instantiate(battleshipBossPrefab, body, false);
            bossArrivedAt = elapsed;
            activeBoss = new Unit
            {
                Boss = BossKind.Battleship,
                Body = body,
                Health = BossDurability(65f),
                MaxHealth = BossDurability(65f),
                SpawnOrder = spawnOrder++
            };
            TankEndgame.Discover("Boss.Battleship");
            enemies.Add(activeBoss);
        }

        private string BattleshipStatus => navalPhase switch
        {
            NavalPhase.Inbound => L("전함 접근 중 / 북쪽 부두", "BATTLESHIP INBOUND / NORTH PIER"),
            NavalPhase.Warning => broadside ? L("전함 / 일제 공격", "BATTLESHIP / BROADSIDE") : L("전함 / 표시 구역 이탈", "BATTLESHIP / CLEAR THE MARKER"),
            _ => L("전함 정박 중", "BATTLESHIP MOORED / FIRE")
        };

        private void MoveBattleship(Unit unit, float dt)
        {
            if (navalPhase == NavalPhase.Inbound)
            {
                approachProgress = Mathf.Min(1f, approachProgress + dt / HarborApproachSeconds);
                float t = 1f - Mathf.Pow(1f - approachProgress, 1.45f);
                var a = Vector3.Lerp(harborEntry.position, harborEntry.position + harborEntry.forward * 25f, t);
                var b = Vector3.Lerp(harborEntry.position + harborEntry.forward * 25f, harborBerth.position - harborBerth.forward * 24f, t);
                var c = Vector3.Lerp(harborBerth.position - harborBerth.forward * 24f, harborBerth.position, t);
                var nose = Vector3.Lerp(b, c, t) - Vector3.Lerp(a, b, t);
                var position = Vector3.Lerp(Vector3.Lerp(a, b, t), Vector3.Lerp(b, c, t), t);
                unit.Body.SetPositionAndRotation(position, Quaternion.LookRotation(nose));
                if (approachProgress < 1f) return;

                unit.Body.SetPositionAndRotation(harborBerth.position, harborBerth.rotation);
                harborBerth.gameObject.SetActive(true);
                navalPhase = NavalPhase.Hold;
                bossTimer = 3.4f;
                return;
            }

            if (bossTimer > 0f) return;
            if (navalPhase == NavalPhase.Hold)
            {
                navalAim = ClampToArena(tank.position, arenaLimit);
                navalAim.y = TankBattlefield.HeightAt(navalAim);
                var origin = BattleshipGun(unit);
                broadside = navalAttacks % 2 == 1
                    && (navalAim - origin).sqrMagnitude < BroadsideRange * BroadsideRange
                    && !TankBattlefield.LineBlocked(origin, navalAim + Vector3.up * PlayerTargetHeight);
                navalPhase = NavalPhase.Warning;
                bossTimer = broadside ? 1.65f : 2.4f;
                if (!broadside) DrawBombWarning(navalAim, DeckStrikeRadius);
                return;
            }

            if (broadside)
            {
                var origin = BattleshipGun(unit);
                var direction = (navalAim + Vector3.up * PlayerTargetHeight - origin).normalized;
                int spread = BossEnraged(unit) ? 2 : 1;
                for (int i = -spread; i <= spread; i++)
                    FireShell(origin, Quaternion.Euler(0f, i * 8f, 0f) * direction, true, 8, DamageSource.NavalShell);
            }
            else
            {
                bombWarning.enabled = false;
                battleEffects.TankExplosion(navalAim + Vector3.up * .18f);
                DamageEnemiesInBlast(navalAim, DeckStrikeRadius, 12);
                if (Vector3.ProjectOnPlane(tank.position - navalAim, Vector3.up).sqrMagnitude <= DeckStrikeRadius * DeckStrikeRadius
                    && !TankBattlefield.LineBlocked(navalAim + Vector3.up * .75f, tank.position + Vector3.up * PlayerTargetHeight))
                    HurtPlayer(12, DamageSource.NavalStrike);
            }

            navalAttacks++;
            navalPhase = NavalPhase.Hold;
            bossTimer = BossEnraged(unit) ? 2.3f : 3.3f;
        }

        private Vector3 BattleshipGun(Unit unit)
        {
            var body = unit.Body;
            float offset = Mathf.Clamp(Vector3.Dot(navalAim - body.position, body.forward), -14f, 14f);
            return body.position + body.forward * offset + Vector3.up * 3.7f;
        }

        private Unit FindNavalShellTarget(Vector3 start, Vector3 travel, ref float fraction, Collider cover, Unit ignore)
        {
            Unit hit = null;
            if (activeBoss != null && activeBoss != ignore && activeBoss.Boss == BossKind.Battleship
                && navalPhase != NavalPhase.Inbound
                && HitsHull(activeBoss.Body, 8f, 3.95f, 1.9f, start, travel, ref fraction, cover))
                hit = activeBoss;
            foreach (var support in harborSupport)
                if (support != ignore && !support.Dying && support.Health > 0f &&
                    HitsHull(support.Body, 5.25f, 2.65f, 1.3f, start, travel, ref fraction, cover))
                    hit = support;
            return hit;
        }

        private static bool HitsHull(Transform body, float spacing, float beam, float height,
            Vector3 start, Vector3 travel, ref float fraction, Collider cover)
        {
            bool hit = false;
            var hull = body.position + Vector3.up * height;
            var forward = body.forward;
            for (int segment = -3; segment <= 3; segment++)
            {
                float radius = Mathf.Abs(segment) == 3 ? beam * .78f : beam;
                var center = hull + forward * (segment * spacing);
                if (!TankBattlefield.IntersectsTank(start, travel, center, radius, out float contact)
                    || contact > fraction || (contact == fraction && cover != null))
                    continue;

                fraction = contact;
                hit = true;
            }

            return hit;
        }
    }
}
