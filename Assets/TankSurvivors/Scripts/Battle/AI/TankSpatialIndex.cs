using System.Collections.Generic;
using UnityEngine;

namespace TankSurvivors
{
    internal sealed class TankSpatialIndex<T>
    {
        private const float CellSize = 4f;
        private readonly Dictionary<Vector2Int, List<T>> cells = new();
        private readonly Stack<List<T>> freeBuckets = new();
        private readonly List<T> matches = new();

        private static Vector2Int CellOf(Vector3 position) =>
            new(Mathf.FloorToInt(position.x / CellSize), Mathf.FloorToInt(position.z / CellSize));

        internal void Add(T item, Vector3 position) => AddToCell(item, CellOf(position));

        private void AddToCell(T item, Vector2Int cell)
        {
            if (!cells.TryGetValue(cell, out var bucket))
            {
                bucket = freeBuckets.Count > 0 ? freeBuckets.Pop() : new List<T>(4);
                cells.Add(cell, bucket);
            }
            bucket.Add(item);
        }

        internal void Move(T item, Vector3 previous, Vector3 position)
        {
            var previousCell = CellOf(previous);
            var nextCell = CellOf(position);
            if (previousCell == nextCell) return;
            RemoveFromCell(item, previousCell);
            AddToCell(item, nextCell);
        }

        internal void Remove(T item, Vector3 position) => RemoveFromCell(item, CellOf(position));

        private void RemoveFromCell(T item, Vector2Int cell)
        {
            if (!cells.TryGetValue(cell, out var bucket)) return;
            bucket.Remove(item);
            if (bucket.Count != 0) return;
            cells.Remove(cell);
            freeBuckets.Push(bucket);
        }

        // Consume the candidates before issuing another query on this index.
        internal List<T> Query(Vector3 start, Vector3 end, float padding)
        {
            matches.Clear();
            if (cells.Count == 0) return matches;
            var margin = new Vector3(padding, 0f, padding);
            var first = CellOf(Vector3.Min(start, end) - margin);
            var last = CellOf(Vector3.Max(start, end) + margin);
            for (int z = first.y; z <= last.y; z++)
            for (int x = first.x; x <= last.x; x++)
                if (cells.TryGetValue(new Vector2Int(x, z), out var bucket))
                    matches.AddRange(bucket);
            return matches;
        }

        // Visit only cells within the padded segment, rather than its full bounding rectangle.
        internal List<T> QuerySegment(Vector3 start, Vector3 end, float padding)
        {
            matches.Clear();
            if (cells.Count == 0) return matches;
            var delta = end - start;
            float minZ = Mathf.Min(start.z, end.z);
            float maxZ = Mathf.Max(start.z, end.z);
            int firstRow = Mathf.FloorToInt((minZ - padding) / CellSize);
            int lastRow = Mathf.FloorToInt((maxZ + padding) / CellSize);

            for (int z = firstRow; z <= lastRow; z++)
            {
                float firstTime = 0f;
                float lastTime = 1f;
                if (delta.z != 0f)
                {
                    float near = (z * CellSize - padding - start.z) / delta.z;
                    float far = ((z + 1) * CellSize + padding - start.z) / delta.z;
                    firstTime = Mathf.Clamp01(Mathf.Min(near, far));
                    lastTime = Mathf.Clamp01(Mathf.Max(near, far));
                }

                float firstX = start.x + delta.x * firstTime;
                float lastX = start.x + delta.x * lastTime;
                int firstColumn = Mathf.FloorToInt((Mathf.Min(firstX, lastX) - padding) / CellSize);
                int lastColumn = Mathf.FloorToInt((Mathf.Max(firstX, lastX) + padding) / CellSize);
                for (int x = firstColumn; x <= lastColumn; x++)
                    if (cells.TryGetValue(new Vector2Int(x, z), out var bucket))
                        matches.AddRange(bucket);
            }

            return matches;
        }

        internal void Clear()
        {
            foreach (var bucket in cells.Values)
            {
                bucket.Clear();
                freeBuckets.Push(bucket);
            }
            cells.Clear();
            matches.Clear();
        }
    }
}
