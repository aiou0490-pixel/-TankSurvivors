using UnityEngine;

namespace TankSurvivors
{
    public sealed class TankServiceShutter : MonoBehaviour
    {
        public SkinnedMeshRenderer[] Slats;
        private Transform tank;
        private float opening;
        private float nextSearch;

        private void Update()
        {
            if (!tank && Time.time >= nextSearch)
            {
                nextSearch = Time.time + .35f;
                tank = GameObject.Find("Player Tank")?.transform;
            }
            if (!tank) return;
            Vector3 p = transform.InverseTransformPoint(tank.position);
            bool approaching = Mathf.Abs(p.x - 6.92f) < 6f && p.z > -3f && p.z < 21f;
            float target = approaching ? 100f : 0f;
            if (Mathf.Approximately(opening, target)) return;
            opening = Mathf.MoveTowards(opening, target, Time.deltaTime * 145f);
            foreach (var slat in Slats) slat.SetBlendShapeWeight(0, opening);
        }
    }
}
