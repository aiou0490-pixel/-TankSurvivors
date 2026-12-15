using UnityEngine;

namespace TankSurvivors
{
    public sealed class PlayerTankRig : MonoBehaviour
    {
        private const int LeftTrackSlot = 1;
        private const int RightTrackSlot = 2;
        private const float HalfTrackSpacing = .74f;
        private const float TrackRepeatsPerMeter = 3.02f;
        private const float SprocketRadius = .20f;
        private const float RoadWheelRadius = .215f;

        [SerializeField] private SkinnedMeshRenderer skin;
        [SerializeField] private Transform turretBone;
        [SerializeField] private Transform muzzle;
        [SerializeField] private Transform barrelPitchPivot;
        [SerializeField] private Transform[] leftWheels;
        [SerializeField] private Transform[] rightWheels;

        private Quaternion turretRest;
        private Quaternion[] leftRest;
        private Quaternion[] rightRest;
        private MaterialPropertyBlock trackBlock;
        private Vector4 trackTextureTransform;
        private float leftDistance;
        private float rightDistance;

        public Transform TurretBone => turretBone;
        public Transform Muzzle => muzzle;
        public Transform BarrelPitchPivot => barrelPitchPivot != null ? barrelPitchPivot : muzzle.parent;

        private void OnEnable()
        {
            if (leftRest == null || rightRest == null)
            {
                turretRest = Quaternion.Inverse(transform.rotation) * turretBone.rotation;
                leftRest = ReadRestRotations(leftWheels);
                rightRest = ReadRestRotations(rightWheels);
            }

            trackBlock ??= new MaterialPropertyBlock();
            trackTextureTransform = TankTrackAnimation.ReadTextureTransform(skin, LeftTrackSlot);
        }

        private static Quaternion[] ReadRestRotations(Transform[] wheels)
        {
            var rotations = new Quaternion[wheels.Length];
            for (int i = 0; i < wheels.Length; i++)
                rotations[i] = wheels[i].localRotation;
            return rotations;
        }

        public void ResetVisuals()
        {
            leftDistance = rightDistance = 0f;
            ApplyTrack(LeftTrackSlot, leftWheels, leftRest, 0f);
            ApplyTrack(RightTrackSlot, rightWheels, rightRest, 0f);
            AimTurret(transform.rotation);
        }

        public void AdvanceTracks(float forwardDistance, float yawRadians)
        {
            if (forwardDistance == 0f && yawRadians == 0f) return;
            TankTrackAnimation.GetTravel(forwardDistance, yawRadians, HalfTrackSpacing, out float left, out float right);
            leftDistance += left;
            rightDistance += right;
            ApplyTrack(LeftTrackSlot, leftWheels, leftRest, leftDistance);
            ApplyTrack(RightTrackSlot, rightWheels, rightRest, rightDistance);
        }

        public void AimTurret(Quaternion worldAim) => turretBone.rotation = worldAim * turretRest;

        private void ApplyTrack(int slot, Transform[] wheels, Quaternion[] rest, float distance)
        {
            float phase = Mathf.Repeat(distance * TrackRepeatsPerMeter, 1f);
            TankTrackAnimation.ApplyTexturePhase(skin, trackBlock, slot, trackTextureTransform, phase);

            for (int i = 0; i < wheels.Length; i++)
            {
                float radius = i == 0 || i == wheels.Length - 1 ? SprocketRadius : RoadWheelRadius;
                float spin = Mathf.Repeat(distance / radius * Mathf.Rad2Deg, 360f);
                wheels[i].localRotation = rest[i] * Quaternion.AngleAxis(spin, Vector3.forward);
            }
        }
    }
}