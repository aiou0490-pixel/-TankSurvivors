using UnityEngine;

namespace TankSurvivors
{
    public sealed class TankTrackRig : MonoBehaviour
    {
        [SerializeField] private SkinnedMeshRenderer drivetrain;
        [SerializeField] private Transform[] wheels;
        [SerializeField] private float[] wheelRadii;
        private bool[] wheelOnLeft;
        [SerializeField] private int leftTrackSlot;
        [SerializeField] private int rightTrackSlot;
        [SerializeField] private float halfTrackSpacing;
        [SerializeField] private float repeatsPerMeter;

        private MaterialPropertyBlock trackBlock;
        private Vector4 textureTransform;
        private float leftPhase, rightPhase;

        private void Awake()
        {
            wheelOnLeft = TankTrackAnimation.WheelSides(wheels);
            trackBlock = new MaterialPropertyBlock();
            textureTransform = TankTrackAnimation.ReadTextureTransform(drivetrain, leftTrackSlot);
        }

        public void ResetTracks()
        {
            leftPhase = rightPhase = 0f;
            ApplyBelt(leftTrackSlot, leftPhase);
            ApplyBelt(rightTrackSlot, rightPhase);
            foreach (var wheel in wheels) wheel.localRotation = Quaternion.identity;
        }

        public void Advance(float distance, float yawRadians)
        {
            if (Mathf.Abs(distance) < .00001f && Mathf.Abs(yawRadians) < .00001f) return;

            TankTrackAnimation.GetTravel(distance, yawRadians, halfTrackSpacing, out float left, out float right);
            leftPhase = Mathf.Repeat(leftPhase + left * repeatsPerMeter, 1f);
            rightPhase = Mathf.Repeat(rightPhase + right * repeatsPerMeter, 1f);
            ApplyBelt(leftTrackSlot, leftPhase);
            ApplyBelt(rightTrackSlot, rightPhase);

            TankTrackAnimation.SpinWheels(wheels, wheelRadii, wheelOnLeft, left, right);
        }

        private void ApplyBelt(int slot, float phase) =>
            TankTrackAnimation.ApplyTexturePhase(drivetrain, trackBlock, slot, textureTransform, phase);
    }

    internal static class TankTrackAnimation
    {
        private static readonly int BaseMapTransform = Shader.PropertyToID("_BaseMap_ST");

        internal static void GetTravel(float distance, float yawRadians, float halfSpacing, out float left, out float right)
        {
            float differential = yawRadians * halfSpacing;
            left = distance + differential;
            right = distance - differential;
        }

        internal static Vector4 ReadTextureTransform(Renderer renderer, int slot)
        {
            var material = renderer.sharedMaterials[slot];
            var scale = material.mainTextureScale;
            var offset = material.mainTextureOffset;
            return new Vector4(scale.x, scale.y, offset.x, offset.y);
        }

        internal static void ApplyTexturePhase(Renderer renderer, MaterialPropertyBlock block, int slot,
            Vector4 textureTransform, float phase)
        {
            textureTransform.w += phase;
            block.SetVector(BaseMapTransform, textureTransform);
            renderer.SetPropertyBlock(block, slot);
        }

        // The wheel mounts stay on the same side even as the wheel transforms rotate.
        internal static bool[] WheelSides(Transform[] wheels)
        {
            var sides = new bool[wheels.Length];
            for (int i = 0; i < wheels.Length; i++) sides[i] = wheels[i].localPosition.x < 0f;
            return sides;
        }

        internal static void SpinWheels(Transform[] wheels, float[] radii, bool[] onLeft, float left, float right)
        {
            float lastAngle = 0f;
            var delta = Quaternion.identity;
            for (int i = 0; i < wheels.Length; i++)
            {
                float angle = (onLeft[i] ? left : right) / radii[i] * Mathf.Rad2Deg;
                if (angle == 0f) continue;
                // Adjacent road wheels often share a radius and travel distance.
                if (angle != lastAngle)
                {
                    delta = Quaternion.AngleAxis(angle, Vector3.right);
                    lastAngle = angle;
                }
                wheels[i].localRotation *= delta;
            }
        }
    }
}