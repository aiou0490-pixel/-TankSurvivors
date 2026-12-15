using UnityEngine;

namespace TankSurvivors
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class TankNeutralVehicle : MonoBehaviour
    {
        [SerializeField, Min(1)] private int durability = 2;
        [SerializeField] private GameObject intactVisual, wreckVisual;

        private BoxCollider obstacle;
        private int remaining;

        internal bool IsDestroyed => remaining <= 0;
        internal Bounds CoverBounds => obstacle.bounds;

        internal void Configure(GameObject intact, GameObject wreck, int hits)
        {
            intactVisual = intact;
            wreckVisual = wreck;
            durability = hits;
        }

        private void Awake()
        {
            obstacle = GetComponent<BoxCollider>();
            Restore();
        }

        internal void Restore()
        {
            remaining = durability;
            obstacle.enabled = true;
            intactVisual.SetActive(true);
            wreckVisual.SetActive(false);
        }

        internal bool TakeHit(int damage)
        {
            if (IsDestroyed || damage <= 0) return false;
            remaining -= damage;
            if (!IsDestroyed) return false;

            obstacle.enabled = false;
            intactVisual.SetActive(false);
            wreckVisual.SetActive(true);
            return true;
        }
    }
}
