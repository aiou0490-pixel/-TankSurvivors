using UnityEngine;

namespace TankSurvivors
{
    public sealed class TankEnemyGunRig : MonoBehaviour
    {
        [SerializeField] private Transform turret, barrel;
        [SerializeField] private Transform[] muzzles;
        [SerializeField] private float turretSpeed = 95f;
        [SerializeField] private float elevationSpeed = 48f;
        [SerializeField] private Vector2 elevationLimits = new(-16f, 30f);

        private Quaternion turretRest, barrelRest;
        private float yaw, elevation;
        private int muzzleIndex;

        internal Vector3 AimOrigin => barrel.position;

        private void Awake()
        {
            turretRest = turret.localRotation;
            barrelRest = barrel.localRotation;
        }

        internal void ResetAim()
        {
            yaw = elevation = 0f;
            muzzleIndex = 0;
            turret.localRotation = turretRest;
            barrel.localRotation = barrelRest;
        }

        internal void AimAt(Vector3 target, float dt)
        {
            var turretBase = turret.parent.rotation * turretRest;
            var local = Quaternion.Inverse(turretBase) * (target - turret.position);
            float targetYaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            yaw = Mathf.MoveTowardsAngle(yaw, targetYaw, turretSpeed * dt);
            turret.localRotation = turretRest * Quaternion.Euler(0f, yaw, 0f);

            var barrelBase = barrel.parent.rotation * barrelRest;
            local = Quaternion.Inverse(barrelBase) * (target - barrel.position);
            float desiredElevation = Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg;
            elevation = Mathf.MoveTowards(elevation, Mathf.Clamp(desiredElevation, elevationLimits.x, elevationLimits.y), elevationSpeed * dt);
            barrel.localRotation = barrelRest * Quaternion.Euler(-elevation, 0f, 0f);
        }

        internal bool TryGetShot(Vector3 target, out Vector3 start, out Vector3 direction)
        {
            var muzzle = muzzles[muzzleIndex];
            start = muzzle.position;
            direction = muzzle.forward;
            float forwardDistance = Vector3.Dot(target - start, direction);
            if (forwardDistance <= 0f || (target - start - direction * forwardDistance).sqrMagnitude > .85f * .85f)
                return false;

            var boreCenter = start - direction * Vector3.Dot(start - barrel.position, direction);
            return !TankBattlefield.LineBlocked(boreCenter, start) && !TankBattlefield.LineBlocked(start, target);
        }

        internal void AdvanceMuzzle()
        {
            muzzleIndex = (muzzleIndex + 1) % muzzles.Length;
        }
    }
}
