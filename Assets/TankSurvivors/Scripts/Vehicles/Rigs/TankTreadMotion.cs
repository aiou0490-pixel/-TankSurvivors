using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace TankSurvivors
{
    public sealed class TankTreadMotion : MonoBehaviour
    {
        [Serializable]
        private sealed class Belt
        {
            public float centerX;
            public float width;
            public Vector2[] outline;

            private float[] distances;
            private Vector2[] directions;
            private float length, pitch, phase;
            private Mesh mesh;
            private Vector3[] positions, normals;

            public void Initialize(Transform parent, Material material, string label)
            {
                distances = new float[outline.Length + 1];
                directions = new Vector2[outline.Length];
                for (int i = 0; i < outline.Length; i++)
                {
                    var edge = outline[(i + 1) % outline.Length] - outline[i];
                    distances[i + 1] = distances[i] + edge.magnitude;
                    directions[i] = edge.normalized;
                }
                length = distances[outline.Length];
                int links = Mathf.Max(12, Mathf.RoundToInt(length / .121f));
                pitch = length / links;
                positions = new Vector3[links * 4];
                normals = new Vector3[positions.Length];
                var triangles = new int[links * 6];
                for (int i = 0; i < links; i++)
                {
                    int v = i * 4;
                    int index = i * 6;
                    triangles[index] = v;
                    triangles[index + 1] = v + 1;
                    triangles[index + 2] = v + 2;
                    triangles[index + 3] = v + 2;
                    triangles[index + 4] = v + 1;
                    triangles[index + 5] = v + 3;
                }

                var child = new GameObject(label);
                child.transform.SetParent(parent, false);
                mesh = new Mesh { name = label };
                mesh.MarkDynamic();
                child.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = child.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = true;
                Pose();
                mesh.triangles = triangles;
                mesh.RecalculateBounds();
                var bounds = mesh.bounds;
                bounds.Expand(.22f);
                mesh.bounds = bounds;
            }

            public void Advance(float distance)
            {
                phase = Mathf.Repeat(phase - distance, length);
                Pose();
            }

            public void Reset()
            {
                phase = 0f;
                Pose();
            }

            public void Dispose()
            {
                if (mesh != null) UnityEngine.Object.Destroy(mesh);
            }

            private Vector2 PointAt(float distance, ref int segment)
            {
                if (distance < 0f) distance += length;
                else if (distance >= length) distance -= length;
                // The links are walked in order, with at most one wrap per sampling pass.
                if (distance < distances[segment]) segment = 0;
                while (segment + 1 < outline.Length && distance >= distances[segment + 1]) segment++;
                // directions contains the unit tangent, and distance is already in local metres.
                return outline[segment] + directions[segment] * (distance - distances[segment]);
            }

            private void Pose()
            {
                int centerSegment = 0, leadSegment = 0, trailSegment = 0;
                float x0 = centerX - width * .46f, x1 = centerX + width * .46f;
                float halfLink = pitch * .34f;
                float reach = pitch * .3f;
                for (int i = 0; i < positions.Length / 4; i++)
                {
                    float at = phase + i * pitch;
                    if (at >= length) at -= length;
                    var point = PointAt(at, ref centerSegment);
                    var direction = directions[centerSegment];
                    if (at - reach < distances[centerSegment] || at + reach > distances[centerSegment + 1])
                    {
                        var leading = PointAt(at + reach, ref leadSegment);
                        var trailing = PointAt(at - reach, ref trailSegment);
                        direction = (leading - trailing).normalized;
                    }
                    var normal = new Vector3(0f, -direction.x, direction.y);
                    float y = point.y + normal.y * .009f, z = point.x + normal.z * .009f;
                    float dy = direction.y * halfLink, dz = direction.x * halfLink;
                    int vertex = i * 4;
                    positions[vertex] = new Vector3(x0, y - dy, z - dz);
                    positions[vertex + 1] = new Vector3(x1, y - dy, z - dz);
                    positions[vertex + 2] = new Vector3(x0, y + dy, z + dz);
                    positions[vertex + 3] = new Vector3(x1, y + dy, z + dz);
                    normals[vertex] = normals[vertex + 1] = normals[vertex + 2] = normals[vertex + 3] = normal;
                }
                mesh.SetVertices(positions, 0, positions.Length, MeshUpdateFlags.DontRecalculateBounds);
                mesh.SetNormals(normals, 0, normals.Length, MeshUpdateFlags.DontRecalculateBounds);
            }
        }

        [SerializeField] private Material shoeMaterial;
        [SerializeField] private Belt left, right;
        [SerializeField] private Transform[] wheels;
        [SerializeField] private float[] wheelRadii;
        private bool[] wheelOnLeft;

        private float halfTrackSpacing;

        private void Awake()
        {
            wheelOnLeft = TankTrackAnimation.WheelSides(wheels);
            halfTrackSpacing = (right.centerX - left.centerX) * .5f;
            left.Initialize(transform, shoeMaterial, "Moving left track shoes");
            right.Initialize(transform, shoeMaterial, "Moving right track shoes");
        }

        public void ResetTracks()
        {
            left.Reset();
            right.Reset();
            foreach (var wheel in wheels) wheel.localRotation = Quaternion.identity;
        }

        public void Advance(float distance, float yawRadians)
        {
            TankTrackAnimation.GetTravel(distance, yawRadians, halfTrackSpacing, out float leftDistance, out float rightDistance);
            if (Mathf.Abs(leftDistance) + Mathf.Abs(rightDistance) < .00001f) return;

            left.Advance(leftDistance);
            right.Advance(rightDistance);
            TankTrackAnimation.SpinWheels(wheels, wheelRadii, wheelOnLeft, leftDistance, rightDistance);
        }

        private void OnDestroy()
        {
            left.Dispose();
            right.Dispose();
        }
    }
}
