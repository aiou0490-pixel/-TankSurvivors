using UnityEngine;

namespace TankSurvivors
{
    internal static class TankBattlefield
    {
        internal const int GroundLayer = 28;
        internal const int CoverLayer = 29;
        private const int GroundMask = 1 << GroundLayer;
        private const int CoverMask = 1 << CoverLayer;
        private const int ShotMask = GroundMask | CoverMask | (1 << TankRailCrossing.TrainLayer);

        internal static float HeightAt(Vector3 point)
        {
            var above = new Vector3(point.x, 30f, point.z);
            return Physics.Raycast(above, Vector3.down, out var hit, 60f, GroundMask, QueryTriggerInteraction.Ignore)
                ? hit.point.y : 0f;
        }

        internal static Quaternion GroundRotation(Vector3 point, Quaternion heading, float halfLength, float halfWidth)
        {
            var forward = heading * Vector3.forward * halfLength;
            var right = heading * Vector3.right * halfWidth;
            forward.y = (HeightAt(point + forward) - HeightAt(point - forward)) * .5f;
            right.y = (HeightAt(point + right) - HeightAt(point - right)) * .5f;
            return Quaternion.LookRotation(forward, Vector3.Cross(forward, right));
        }

        internal static bool CoverAt(Vector3 point, float radius)
        {
            point.y = HeightAt(point) + .65f;
            return Physics.CheckSphere(point, radius, CoverMask, QueryTriggerInteraction.Ignore);
        }

        internal static Vector3 Drive(Vector3 start, Vector3 displacement, float radius)
        {
            float length = displacement.magnitude;
            if (length < .001f) return Vector3.zero;
            var direction = displacement / length;
            if (!Physics.SphereCast(start, radius, direction, out var hit,
                    length, CoverMask, QueryTriggerInteraction.Ignore))
                return displacement;

            var normal = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
            var approach = direction * Mathf.Max(0f, hit.distance - .035f);
            var slide = Vector3.ProjectOnPlane(displacement - approach, normal);
            float slideLength = slide.magnitude;
            if (slideLength < .001f) return approach;
            var slideDirection = slide / slideLength;
            if (Physics.SphereCast(start + approach, radius, slideDirection, out var second,
                    slideLength, CoverMask, QueryTriggerInteraction.Ignore))
                slide = slideDirection * Mathf.Max(0f, second.distance - .035f);
            return approach + slide;
        }

        internal static bool LineBlocked(Vector3 from, Vector3 to)
            => Physics.Linecast(from, to, ShotMask, QueryTriggerInteraction.Ignore);

        internal static float ShotLimit(Vector3 start, Vector3 travel) => ShotLimit(start, travel, out _);

        internal static float ShotLimit(Vector3 start, Vector3 travel, out Collider obstacle)
        {
            obstacle = null;
            float length = travel.magnitude;
            if (length <= .0001f) return 0f;
            if (!Physics.SphereCast(start, .12f, travel / length, out var hit, length, ShotMask,
                    QueryTriggerInteraction.Ignore))
                return 1f;

            obstacle = hit.collider;
            return hit.distance / length;
        }

        internal static bool IntersectsTank(Vector3 start, Vector3 travel, Vector3 center, float radius, out float fraction)
        {
            var offset = start - center;
            float c = offset.sqrMagnitude - radius * radius;
            fraction = 0f;
            if (c <= 0f) return true;
            float a = travel.sqrMagnitude;
            float b = Vector3.Dot(offset, travel);
            float discriminant = b * b - a * c;
            if (a <= .000001f || b >= 0f || discriminant < 0f) return false;
            fraction = (-b - Mathf.Sqrt(discriminant)) / a;
            return fraction >= 0f && fraction <= 1f;
        }
    }
}