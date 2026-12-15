using UnityEngine;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        private void MoveHelicopter(Unit unit, float dt)
        {
            var body = unit.Body;
            if (bossPhase == BossPhase.Approach)
            {
                orbitAngle += dt * .24f;
                var destination = ClampToArena(tank.position
                    + new Vector3(Mathf.Cos(orbitAngle), 0f, Mathf.Sin(orbitAngle)) * 13.5f, arenaLimit - 2f);
                destination.y = HelicopterAltitude(destination, HelicopterOrbitHeight);
                var next = Vector3.MoveTowards(body.position, destination, dt * 4.8f);
                next.y = Mathf.Max(next.y, HelicopterAltitude(next, HelicopterHoverHeight));
                body.position = next;
            }
            else if (bossPhase != BossPhase.Recover)
            {
                var position = body.position;
                position.y = Mathf.MoveTowards(position.y, HelicopterAltitude(position, HelicopterHoverHeight), 2f * dt);
                body.position = position;
            }

            body.position = KeepHelicopterOutsidePlayer(body.position);

            var aim = Vector3.ProjectOnPlane(tank.position - body.position, Vector3.up);
            if (bossPhase != BossPhase.Recover && aim.sqrMagnitude > .01f)
                body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(aim), 125f * dt);

            rotorAngle = Mathf.Repeat(rotorAngle + 1500f * dt, 360f);
            if (bossRotor != null) bossRotor.localRotation = Quaternion.Euler(0f, rotorAngle, 0f);

            if (helicopterModel != null)
            {
                var targetTilt = bossPhase == BossPhase.Warning
                    ? helicopterRestRotation * Quaternion.Euler(8f, 0f, -16f) : helicopterRestRotation;
                helicopterModel.localRotation = Quaternion.RotateTowards(helicopterModel.localRotation, targetTilt, 72f * dt);
            }
            if (bossPhase == BossPhase.Approach) HelicopterGun(unit, dt);
            if (bossTimer > 0f) return;
            switch (bossPhase)
            {
                case BossPhase.Approach:
                    var hoverPoint = body.position;
                    hoverPoint.y = HelicopterAltitude(hoverPoint, HelicopterHoverHeight);
                    var playerAim = tank.position + Vector3.up * PlayerTargetHeight;
                    float distance = Vector3.ProjectOnPlane(hoverPoint - playerAim, Vector3.up).magnitude;
                    if (distance > 17f || distance < 8f || TankBattlefield.LineBlocked(hoverPoint, playerAim))
                        return;

                    bombTarget = ClampToArena(tank.position + tank.forward * driveSpeed * .15f, arenaLimit);
                    bombTarget.y = TankBattlefield.HeightAt(bombTarget);
                    DrawBombWarning(bombTarget);
                    bossPhase = BossPhase.Warning;
                    bossTimer = BossEnraged(unit) ? 1.5f : 2.2f;
                    break;

                case BossPhase.Warning:
                    bombWarning.enabled = false;
                    battleEffects.TankExplosion(bombTarget + Vector3.up * .12f);
                    DamageEnemiesInBlast(bombTarget, BombRadius, 9);
                    if (Vector3.ProjectOnPlane(tank.position - bombTarget, Vector3.up).sqrMagnitude <= BombRadius * BombRadius
                        && !TankBattlefield.LineBlocked(bombTarget + Vector3.up * .55f, tank.position + Vector3.up * PlayerTargetHeight))
                        HurtPlayer(9, DamageSource.HeliBomb);
                    CancelBossZoneWave();
                    bossPhase = BossPhase.Recover;
                    bossTimer = 2.6f;
                    break;

                case BossPhase.Recover:
                    var offset = body.position - tank.position;
                    orbitAngle = Mathf.Atan2(offset.z, offset.x);
                    bossPhase = BossPhase.Approach;
                    bossTimer = 3.1f;
                    break;
            }
        }

        private Vector3 KeepHelicopterOutsidePlayer(Vector3 position)
        {
            var offset = Vector3.ProjectOnPlane(position - tank.position, Vector3.up);
            float clearanceSqr = HelicopterPlayerClearance * HelicopterPlayerClearance;
            if (offset.sqrMagnitude >= clearanceSqr) return position;

            var direction = offset.sqrMagnitude > .001f ? offset.normalized
                : Vector3.ProjectOnPlane(tank.forward, Vector3.up).normalized;
            if (direction.sqrMagnitude < .001f) direction = Vector3.right;

            var best = position;
            float bestDistanceSqr = offset.sqrMagnitude;
            for (int i = 0; i < 8; i++)
            {
                var candidateDirection = Quaternion.Euler(0f, i * 45f, 0f) * direction;
                var candidate = ClampToArena(tank.position + candidateDirection * HelicopterPlayerClearance, arenaLimit - 2f);
                float distanceSqr = Vector3.ProjectOnPlane(candidate - tank.position, Vector3.up).sqrMagnitude;
                if (distanceSqr <= bestDistanceSqr) continue;
                bestDistanceSqr = distanceSqr;
                best.x = candidate.x;
                best.z = candidate.z;
                if (distanceSqr >= clearanceSqr) break;
            }

            best.y = Mathf.Max(best.y, HelicopterAltitude(best, HelicopterHoverHeight));
            return best;
        }

        private static float HelicopterAltitude(Vector3 position, float height)
        {
            float altitude = TankBattlefield.HeightAt(position) + height;
            var origin = new Vector3(position.x, Mathf.Max(30f, altitude + 15f), position.z);
            const float clearanceRadius = 2.65f;
            const float underbodyClearance = 2.85f;
            int mask = (1 << TankBattlefield.CoverLayer) | (1 << TankBattlefield.GroundLayer);
            if (Physics.SphereCast(origin, clearanceRadius, Vector3.down, out var surface, origin.y - altitude + clearanceRadius,
                    mask, QueryTriggerInteraction.Ignore))
                altitude = Mathf.Max(altitude, surface.point.y + underbodyClearance);
            return altitude;
        }

        private void DrawBombWarning(Vector3 center, float radius = BombRadius)
        {
            if (bombWarning == null) bombWarning = CreateStrikeWarning("Bomb warning");
            ShowStrikeWarning(bombWarning, center, radius);
        }

        private LineRenderer CreateStrikeWarning(string label)
        {
            var warning = new GameObject(label).AddComponent<LineRenderer>();
            warning.transform.SetParent(transform, false);
            warning.sharedMaterial = hostileShellMaterial != null ? hostileShellMaterial : shellMaterial;
            warning.loop = true;
            warning.positionCount = WarningSegments;
            warning.widthMultiplier = .13f;
            return warning;
        }

        private static void ShowStrikeWarning(LineRenderer warning, Vector3 center, float radius)
        {
            for (int i = 0; i < WarningSegments; ++i)
            {
                float angle = i * 2f * Mathf.PI / WarningSegments;
                var point = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                point.y = TankBattlefield.HeightAt(point) + .09f;
                warning.SetPosition(i, point);
            }
            warning.enabled = true;
        }
    }
}
