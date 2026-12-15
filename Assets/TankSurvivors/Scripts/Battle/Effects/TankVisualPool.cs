using System.Collections.Generic;
using UnityEngine;

namespace TankSurvivors
{
    internal sealed class TankVisualPool : MonoBehaviour
    {
        private const int MaxCached = 144;

        private readonly Stack<MeshRenderer> available = new(MaxCached);
        private Mesh sphereMesh;

        internal MeshRenderer Rent(string label, Vector3 position, Quaternion rotation, Vector3 scale, Material material)
        {
            if (sphereMesh == null)
            {
                var template = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                template.SetActive(false);
                sphereMesh = template.GetComponent<MeshFilter>().sharedMesh;
                Destroy(template);
            }

            var renderer = available.Count == 0 ? CreateVisual(label) : available.Pop();
            var visual = renderer.transform;
            visual.SetPositionAndRotation(position, rotation);
            visual.localScale = scale;
            renderer.sharedMaterial = material;
            visual.gameObject.SetActive(true);
            return renderer;
        }

        internal void Return(MeshRenderer renderer)
        {
            renderer.gameObject.SetActive(false);
            if (available.Count < MaxCached)
                available.Push(renderer);
            else
                Destroy(renderer.gameObject);
        }

        private MeshRenderer CreateVisual(string label)
        {
            var visual = new GameObject(label); // named once; renaming pooled objects on every rent is wasted work
            visual.SetActive(false);
            visual.transform.SetParent(transform, false);
            visual.AddComponent<MeshFilter>().sharedMesh = sphereMesh;
            return visual.AddComponent<MeshRenderer>();
        }
    }
}