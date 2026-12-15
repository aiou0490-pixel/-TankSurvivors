using UnityEngine;

namespace TankSurvivors
{
    public sealed class TankStreetNavigation : MonoBehaviour
    {
        [SerializeField, Min(10f)] private float mapHalfWidth = 43f;
        [SerializeField, Min(0f)] private float northBoundary;

        private const float CellSize = 2f;
        private const int CoverMask = 1 << TankBattlefield.CoverLayer;
        private static readonly Vector2Int[] Neighbors =
        {
            Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left
        };

        private bool[] walkable;
        private int[] steps, visitQueue;
        private byte[] lineOfSight;
        private Vector2Int lineTarget = new(int.MinValue, int.MinValue);
        private int width, targetIndex = -1;
        private float origin;

        private void Awake()
        {
            width = Mathf.CeilToInt(mapHalfWidth * 2f / CellSize);
            origin = -width * CellSize * .5f;
            walkable = new bool[width * width];
            steps = new int[walkable.Length];
            visitQueue = new int[walkable.Length];
            lineOfSight = new byte[walkable.Length];
            Physics.SyncTransforms();
            for (int i = 0; i < walkable.Length; i++) CheckCell(i);
            System.Array.Fill(steps, -1);
        }

        internal void RefreshCover(Bounds bounds)
        {
            bounds.Expand(TankSurvivalGame.NavigationClearance * 2f);
            var min = Cell(bounds.min);
            var max = Cell(bounds.max);
            for (int z = Mathf.Max(0, min.y); z <= Mathf.Min(width - 1, max.y); z++)
            for (int x = Mathf.Max(0, min.x); x <= Mathf.Min(width - 1, max.x); x++)
                CheckCell(x + z * width);

            targetIndex = -1;
            System.Array.Clear(lineOfSight, 0, lineOfSight.Length);
        }

        private void CheckCell(int index)
        {
            var center = Center(index);
            if (northBoundary > 0f && center.z > northBoundary)
            {
                walkable[index] = false;
                return;
            }
            center.y += TankBattlefield.HeightAt(center);
            walkable[index] = !Physics.CheckSphere(center, TankSurvivalGame.NavigationClearance,
                CoverMask, QueryTriggerInteraction.Ignore);
        }

        internal void UpdateTarget(Vector3 position)
        {
            int target = FindOpenCell(position);
            if (target == targetIndex || target < 0) return;
            targetIndex = target;
            System.Array.Fill(steps, -1);
            int read = 0, write = 0;
            visitQueue[write++] = target;
            steps[target] = 0;
            while (read < write)
            {
                int current = visitQueue[read++];
                int column = current % width;
                int distance = steps[current] + 1;
                if (current < steps.Length - width) Enqueue(current + width, distance, ref write);
                if (column < width - 1) Enqueue(current + 1, distance, ref write);
                if (current >= width) Enqueue(current - width, distance, ref write);
                if (column > 0) Enqueue(current - 1, distance, ref write);
            }
        }

        private void Enqueue(int next, int distance, ref int write)
        {
            if (!walkable[next] || steps[next] >= 0) return;
            steps[next] = distance;
            visitQueue[write++] = next;
        }

        internal bool CanReach(Vector3 position)
        {
            int index = Index(Cell(position));
            return index >= 0 && steps[index] >= 0;
        }

        internal Vector3 DirectionToPlayer(Vector3 position, Vector3 player)
        {
            var direct = Vector3.ProjectOnPlane(player - position, Vector3.up).normalized;
            var from = Cell(position);
            var to = Cell(player);
            if (HasClearRoute(from, to)) return direct;

            int current = FindOpenCell(position);
            if (current < 0 || steps[current] <= 0) return direct;
            var cell = new Vector2Int(current % width, current / width);
            int best = -1;
            float alignment = float.NegativeInfinity;
            foreach (var offset in Neighbors)
            {
                int next = Index(cell + offset);
                if (next < 0 || steps[next] < 0 || steps[next] >= steps[current]) continue;
                var nextDirection = Vector3.ProjectOnPlane(Center(next) - position, Vector3.up).normalized;
                float dot = Vector3.Dot(direct, nextDirection);
                if (dot <= alignment) continue;
                best = next;
                alignment = dot;
            }
            return best < 0 ? direct : Vector3.ProjectOnPlane(Center(best) - position, Vector3.up).normalized;
        }

        private bool HasClearRoute(Vector2Int from, Vector2Int to)
        {
            int index = Index(from);
            if (index < 0) return ClearLine(from, to);

            if (lineTarget != to)
            {
                lineTarget = to;
                System.Array.Clear(lineOfSight, 0, lineOfSight.Length);
            }

            if (lineOfSight[index] == 0) lineOfSight[index] = ClearLine(from, to) ? (byte)2 : (byte)1;
            return lineOfSight[index] == 2;
        }

        private bool ClearLine(Vector2Int from, Vector2Int to)
        {
            int xDistance = Mathf.Abs(to.x - from.x);
            int zDistance = Mathf.Abs(to.y - from.y);
            int xDirection = from.x < to.x ? 1 : -1;
            int zDirection = from.y < to.y ? 1 : -1;
            int error = xDistance - zDistance;
            while (from != to)
            {
                int doubled = error * 2;
                if (doubled > -zDistance)
                {
                    error -= zDistance;
                    from.x += xDirection;
                    if (!IsOpen(from)) return false;
                }
                if (doubled < xDistance)
                {
                    error += xDistance;
                    from.y += zDirection;
                    if (!IsOpen(from)) return false;
                }
            }
            return true;
        }

        private int FindOpenCell(Vector3 position)
        {
            var cell = Cell(position);
            int index = Index(cell);
            if (index >= 0 && walkable[index]) return index;
            float closest = float.PositiveInfinity;
            int best = -1;
            for (int z = -1; z <= 1; z++)
            for (int x = -1; x <= 1; x++)
            {
                index = Index(cell + new Vector2Int(x, z));
                if (index < 0 || !walkable[index]) continue;
                float distance = (Center(index) - position).sqrMagnitude;
                if (distance >= closest) continue;
                closest = distance;
                best = index;
            }
            return best;
        }

        private bool IsOpen(Vector2Int cell)
        {
            int index = Index(cell);
            return index >= 0 && walkable[index];
        }

        private int Index(Vector2Int cell) => (uint)cell.x < width && (uint)cell.y < width ? cell.x + cell.y * width : -1;
        private Vector2Int Cell(Vector3 position) => new(Mathf.FloorToInt((position.x - origin) / CellSize),
            Mathf.FloorToInt((position.z - origin) / CellSize));
        private Vector3 Center(int index) => new(origin + (index % width + .5f) * CellSize, 1f,
            origin + (index / width + .5f) * CellSize);
    }
}
