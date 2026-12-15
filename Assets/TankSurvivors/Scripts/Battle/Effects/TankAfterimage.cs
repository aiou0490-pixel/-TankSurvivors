using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TankSurvivors
{
    /// <summary>Creates render-only copies of the player's tank pose for a dash smear.</summary>
    public sealed class TankAfterimage : MonoBehaviour
    {
        // Keep a bounded number of poses for the next dash. Extra samples still render on fast displays.
        private const int MaxCachedPoses = 24;
        private sealed class Echo
        {
            internal GameObject Root;
            internal readonly List<(Renderer source, MeshRenderer copy, Mesh baked)> Parts = new();
            internal readonly List<Material> Materials = new();
            internal readonly List<(Material material, int property, Color original)> Colors = new();
        }

        private readonly List<Renderer> sources = new();
        private readonly List<Echo> echoes = new();
        private int activeCount;
        private Transform sourceRoot;
        private bool useCherinoTransparentShader;

        internal void Initialize(Transform root, bool cherino = false)
        {
            if (sourceRoot == root && useCherinoTransparentShader == cherino) return;
            ReleasePoses(0);
            sourceRoot = root;
            useCherinoTransparentShader = cherino;
            sources.Clear();
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                if (renderer is MeshRenderer || renderer is SkinnedMeshRenderer) sources.Add(renderer);
        }

        internal void Capture(float progress)
        {
            if (sourceRoot == null || sources.Count == 0) return;
            if (activeCount == echoes.Count) echoes.Add(CreateEcho());
            var echo = echoes[activeCount++];
            echo.Root.transform.position = sourceRoot.position;
            echo.Root.SetActive(true);

            float colorProgress = 1f - Mathf.Pow(1f - Mathf.Clamp01(progress), 1.8f);
            Color tint = Color.HSVToRGB(HueAtProgress(colorProgress), 1f, 1f);
            tint.a = .3f;
            foreach (var entry in echo.Colors)
                entry.material.SetColor(entry.property, entry.original * tint);

            foreach (var part in echo.Parts)
            {
                var source = part.source;
                bool visible = source != null && source.enabled && source.gameObject.activeInHierarchy;
                part.copy.enabled = visible;
                if (!visible) continue;
                if (source is SkinnedMeshRenderer skinned) skinned.BakeMesh(part.baked, false);
                var pose = part.copy.transform;
                pose.SetPositionAndRotation(source.transform.position, source.transform.rotation);
                pose.localScale = source.transform.lossyScale;
                MatchSourceSize(source, part.copy, pose);
            }
        }

        private Echo CreateEcho()
        {
            var echo = new Echo { Root = new GameObject("Dash Tank Snapshot") };
            echo.Root.layer = TankSurvivalGame.ShiftPlayerVisualLayer;
            var copies = new Dictionary<Material, Material>();
            foreach (var source in sources)
            {
                if (!source) continue;
                var sourceMaterials = source.sharedMaterials;
                if (sourceMaterials.Length == 0) continue;
                var skinned = source as SkinnedMeshRenderer;
                var mesh = skinned != null ? skinned.sharedMesh : source.GetComponent<MeshFilter>()?.sharedMesh;
                if (!mesh) continue;
                var materials = new Material[mesh.subMeshCount];
                for (int i = 0; i < materials.Length; i++)
                {
                    var original = sourceMaterials[Mathf.Min(i, sourceMaterials.Length - 1)];
                    if (!original) continue;
                    if (!copies.TryGetValue(original, out var copy))
                    {
                        copy = CreateMaterial(original, echo);
                        copies.Add(original, copy);
                        echo.Materials.Add(copy);
                    }
                    materials[i] = copy;
                }

                var visual = new GameObject(source.gameObject.name + " Snapshot");
                visual.layer = TankSurvivalGame.ShiftPlayerVisualLayer;
                visual.transform.SetParent(echo.Root.transform, false);
                var baked = skinned != null ? new Mesh { name = "Dash pose snapshot" } : null;
                visual.AddComponent<MeshFilter>().sharedMesh = baked != null ? baked : mesh;
                var renderer = visual.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.sortingLayerID = source.sortingLayerID;
                renderer.sortingOrder = source.sortingOrder;
                echo.Parts.Add((source, renderer, baked));
            }
            return echo;
        }

        private static float HueAtProgress(float progress)
        {
            // Spend more of the dash in green, chartreuse, and yellow; reserve the final stretch for red.
            if (progress < .18f) return Mathf.Lerp(240f, 180f, progress / .18f) / 360f;
            if (progress < .30f) return Mathf.Lerp(180f, 120f, (progress - .18f) / .12f) / 360f;
            if (progress < .46f) return Mathf.Lerp(120f, 90f, (progress - .30f) / .16f) / 360f;
            if (progress < .63f) return Mathf.Lerp(90f, 60f, (progress - .46f) / .17f) / 360f;
            if (progress < .76f) return Mathf.Lerp(60f, 30f, (progress - .63f) / .13f) / 360f;
            return Mathf.Lerp(30f, 0f, (progress - .76f) / .24f) / 360f;
        }

        private Material CreateMaterial(Material original, Echo echo)
        {
            // Cherino's imported material needs a URP Lit copy for transparency.
            var shader = useCherinoTransparentShader ? Shader.Find("Universal Render Pipeline/Lit") : null;
            var material = shader != null ? new Material(shader) : new Material(original);
            material.name = original.name + " (Dash Hue)";
            if (useCherinoTransparentShader && material.HasProperty("_BaseMap"))
            {
                var map = original.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
                if (original.HasProperty(map))
                {
                    material.SetTexture("_BaseMap", original.GetTexture(map));
                    material.SetTextureScale("_BaseMap", original.GetTextureScale(map));
                    material.SetTextureOffset("_BaseMap", original.GetTextureOffset(map));
                }
                var color = original.HasProperty("_BaseColor") ? original.GetColor("_BaseColor")
                    : original.HasProperty("_Color") ? original.GetColor("_Color") : Color.white;
                material.SetColor("_BaseColor", color);
            }
            RememberColor(echo, material, "_BaseColor");
            if (!useCherinoTransparentShader)
            {
                RememberColor(echo, material, "_Color");
                RememberColor(echo, material, "_TintColor");
                if (material.HasProperty("_Mode")) material.SetFloat("_Mode", 3f);
            }
            if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
            if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
            if (material.HasProperty("_SrcBlend")) material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (material.HasProperty("_DstBlend")) material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty("_SrcBlendAlpha")) material.SetInt("_SrcBlendAlpha", (int)BlendMode.One);
            if (material.HasProperty("_DstBlendAlpha")) material.SetInt("_DstBlendAlpha", (int)BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty("_ZWrite")) material.SetInt("_ZWrite", 0);
            if (useCherinoTransparentShader && material.HasProperty("_AlphaClip")) material.SetFloat("_AlphaClip", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.EnableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.renderQueue = (int)RenderQueue.Transparent;
            return material;
        }

        private static void RememberColor(Echo echo, Material material, string name)
        {
            int id = Shader.PropertyToID(name);
            if (material.HasProperty(id)) echo.Colors.Add((material, id, material.GetColor(id)));
        }

        private static void MatchSourceSize(Renderer source, Renderer copy, Transform copyTransform)
        {
            float sourceSize = source.bounds.size.magnitude;
            float copySize = copy.bounds.size.magnitude;
            if (sourceSize < .0001f || copySize < .0001f) return;

            float correction = sourceSize / copySize;
            if (float.IsNaN(correction) || float.IsInfinity(correction) || correction <= 0f) return;
            copyTransform.localScale *= correction;
        }

        internal void Clear()
        {
            for (int i = 0; i < activeCount; i++)
                if (echoes[i].Root != null) echoes[i].Root.SetActive(false);
            activeCount = 0;
            ReleasePoses(MaxCachedPoses);
        }

        private void ReleasePoses(int keep)
        {
            while (echoes.Count > keep)
            {
                var echo = echoes[^1];
                echoes.RemoveAt(echoes.Count - 1);
                if (echo.Root != null) Destroy(echo.Root);
                foreach (var part in echo.Parts)
                    if (part.baked != null) Destroy(part.baked);
                foreach (var material in echo.Materials)
                    if (material != null) Destroy(material);
            }
            activeCount = Mathf.Min(activeCount, echoes.Count);
        }

        private void OnDestroy() => ReleasePoses(0);
    }
}
