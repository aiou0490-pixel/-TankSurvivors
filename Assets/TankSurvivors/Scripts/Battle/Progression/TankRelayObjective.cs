using UnityEngine;

namespace TankSurvivors
{
    public sealed class TankRelayObjective : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float radius = 8f;
        [SerializeField, Min(1f)] private float holdSeconds = 10f;
        [SerializeField] private Renderer captureRing;
        [SerializeField] private Material securedMaterial;

        private Material startingMaterial;
        private float held;
        internal bool Secured => held >= holdSeconds;
        internal bool Contested { get; private set; }
        internal Vector3 Marker => transform.position + Vector3.up * 1.8f;
        internal float Progress => held / holdSeconds;

        private void Awake() => startingMaterial = captureRing.sharedMaterial;

        internal void ResetObjective()
        {
            held = 0f;
            Contested = false;
            captureRing.sharedMaterial = startingMaterial;
        }

        internal bool Contains(Vector3 point) => DistanceTo(point) <= radius;

        internal float DistanceTo(Vector3 point)
        {
            var offset = point - transform.position;
            return new Vector2(offset.x, offset.z).magnitude;
        }

        internal void Tick(Vector3 player, bool enemyInside, float dt)
        {
            if (Secured) return;
            bool inside = Contains(player);
            Contested = inside && enemyInside;
            if (!inside || Contested) return;
            held = Mathf.Min(holdSeconds, held + dt);
            if (Secured) captureRing.sharedMaterial = securedMaterial;
        }
    }
}
