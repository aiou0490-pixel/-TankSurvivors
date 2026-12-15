using UnityEngine;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        private void MovePmc(Unit unit, float dt)
        {
            var body = unit.Body;
            var position = body.position;
            var target = tank.position + Vector3.up * PlayerTargetHeight;
            var offset = Vector3.ProjectOnPlane(target - position, Vector3.up);
            float range = offset.magnitude;
            bool enraged = unit.Health <= unit.MaxHealth * .5f;
            float aimDt = GetEnemyAimDelta(dt);
            var heading = Vector3.ProjectOnPlane(body.forward, Vector3.up).normalized;
            var desired = bossPhase == BossPhase.Charge ? chargeDirection
                : bossPhase == BossPhase.Approach && streetNavigation != null
                    ? streetNavigation.DirectionToPlayer(position, tank.position) : offset.normalized;
            if (desired.sqrMagnitude < .01f) desired = heading;

            var rotation = Quaternion.RotateTowards(Quaternion.LookRotation(heading), Quaternion.LookRotation(desired), 105f * aimDt);
            var forward = rotation * Vector3.forward;
            var origin = unit.Gun != null ? unit.Gun.AimOrigin
                : bossMuzzle != null ? bossMuzzle.position : position + Vector3.up * .55f;
            bool clear = !TankBattlefield.LineBlocked(origin, target);
            bool facingCharge = Vector3.Dot(forward, offset.normalized) > .95f;
            float requestedSpeed = bossPhase == BossPhase.Charge ? 8.8f
                : bossPhase == BossPhase.Approach && (!clear || range > 12f) ? 4.2f : 0f;
            unit.Speed = Mathf.MoveTowards(unit.Speed, requestedSpeed, dt * 9f);
            var motion = forward * (unit.Speed * dt);
            var movement = MoveWithTankCollision(position, motion, PmcRadius, unit, unit.Speed, dt,
                groundY: position.y - PmcGroundOffset);
            position += movement;
            position.y = TankBattlefield.HeightAt(position) + PmcGroundOffset;
            body.SetPositionAndRotation(position, TankBattlefield.GroundRotation(position, rotation, 1.53f, .97f));
            float yawRadians = Vector3.SignedAngle(heading, forward, Vector3.up) * Mathf.Deg2Rad;
            unit.Treads?.Advance(Vector3.Dot(movement, forward) / PmcModelScale, yawRadians);

            unit.Gun?.AimAt(target, aimDt);
            var direction = (target - origin).normalized;
            bool aligned = unit.Gun != null ? unit.Gun.TryGetShot(target, out origin, out direction) : clear && facingCharge;

            if (bossPhase == BossPhase.Charge)
            {
                if (bossTimer <= 0f || (unit.Speed > 2f && movement.sqrMagnitude < motion.sqrMagnitude * .16f))
                {
                    bossPhase = BossPhase.Approach;
                    bossTimer = 2.5f;
                }
                return;
            }

            if (bossTimer > 0f) return;
            if (bossPhase == BossPhase.Approach)
            {
                if (!clear || !aligned || range > 20f) return;
                bossPhase = BossPhase.Warning;
                bossTimer = enraged ? .85f : 1.1f;
                return;
            }

            if (clear && aligned)
            {
                // Phase 2 (below half health): a wider five-shell fan.
                int spread = enraged ? 2 : 1;
                for (int i = -spread; i <= spread; ++i)
                    FireShell(origin, Quaternion.Euler(0f, i * (enraged ? 7f : 9f), 0f) * direction, true, 9, DamageSource.PmcShell);
            }
            if (enraged && clear && aligned && facingCharge && range > 5f)
            {
                chargeDirection = offset.normalized;
                bossPhase = BossPhase.Charge;
                bossTimer = 1.25f;
            }
            else
            {
                bossPhase = BossPhase.Approach;
                bossTimer = 2.5f;
            }
        }
    }
}
