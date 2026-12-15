#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TankSurvivors.EditorTools
{
    /// <summary>
    /// Builds the extra campaign maps (Military Airbase for stage 2, Downtown Siege for stage 3) from the asset packs
    /// plus procedural low-poly props (sandbags, hedgehogs, jersey barriers, ruined buildings, craters).
    /// Each map starts from a copy of Urban Crossroads so camera, lighting and the game component stay configured;
    /// the environment is then rebuilt. Re-running a menu item rebuilds that map from scratch.
    /// </summary>
    internal static class TankMapBuilder
    {
        private const string SourceScene = "Assets/Scenes/UrbanCrossroads.unity";
        private const string MaterialFolder = "Assets/TankSurvivors/Materials/Generated";
        private const int GroundLayer = 28, CoverLayer = 29;
        private static float Arena = 120f;

        private static Dictionary<string, string> prefabPaths;
        private static Transform env, fixtures;
        private static int seed;

        // ================================================================ menu
        [MenuItem("Tank Survivors/Build Maps/Military Airbase (stage 2)")]
        internal static void BuildAirbase() => Build("MilitaryAirbase", "Military Airbase", BuildAirbaseLayout, 72f, 0f,
            new Color(1f, .95f, .86f), new Vector3(48f, -35f, 0f), new Color(.78f, .76f, .66f), 110f, 260f);

        [MenuItem("Tank Survivors/Build Maps/Downtown Siege (stage 3)")]
        internal static void BuildDowntown() => Build("DowntownSiege", "Downtown Siege", BuildDowntownLayout, 72f, 73f,
            new Color(1f, .72f, .5f), new Vector3(22f, 120f, 0f), new Color(.62f, .5f, .45f), 80f, 260f, 180f);

        [MenuItem("Tank Survivors/Build Maps/Oil Refinery (stage 3)")]
        internal static void BuildRefinery() => Build("OilRefinery", "Oil Refinery", BuildRefineryLayout, 70f, 71f,
            new Color(1f, .82f, .62f), new Vector3(38f, 210f, 0f), new Color(.7f, .6f, .48f), 80f, 260f, 180f);

        [MenuItem("Tank Survivors/Build Maps/Build All")]
        internal static void BuildAll()
        {
            BuildAirbase();
            BuildDowntown();
            BuildRefinery();
        }

        // ================================================================ scene scaffolding
        private static void Build(string sceneName, string rootName, System.Action layout, float helicopterTime, float pmcTime,
            Color sunColor, Vector3 sunEuler, Color fogColor, float fogStart, float fogEnd, float arena = 120f)
        {
            Arena = arena;
            string path = $"Assets/Scenes/{sceneName}.unity";
            EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo();
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CopyAsset(SourceScene, path);
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            seed = sceneName.GetHashCode();
            Random.InitState(seed);

            GameObject game = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.GetComponent<TankStreetNavigation>() != null) env = root.transform;
                else if (root.name.StartsWith("Pushable")) fixtures = root.transform;
                else if (root.GetComponent<TankSurvivalGame>() != null) game = root;
                else if (root.TryGetComponent<Light>(out var sun) && sun.type == LightType.Directional)
                {
                    sun.color = sunColor;
                    sun.transform.rotation = Quaternion.Euler(sunEuler);
                }
            }
            Clear(env);
            Clear(fixtures);
            env.name = rootName;
            fixtures.name = "Pushable fixtures";

            var navigation = new SerializedObject(env.GetComponent<TankStreetNavigation>());
            navigation.FindProperty("mapHalfWidth").floatValue = Arena;
            navigation.FindProperty("northBoundary").floatValue = 0f;
            navigation.ApplyModifiedPropertiesWithoutUndo();

            var settings = new SerializedObject(game.GetComponent<TankSurvivalGame>());
            settings.FindProperty("arenaLimit").floatValue = Arena;
            settings.FindProperty("helicopterBossTime").floatValue = helicopterTime;
            settings.FindProperty("pmcBossTime").floatValue = pmcTime;
            settings.FindProperty("ambientSmokeSources").arraySize = 0;
            settings.ApplyModifiedPropertiesWithoutUndo();

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogStartDistance = fogStart;
            RenderSettings.fogEndDistance = fogEnd;

            layout();
            smokeSources.Clear();
            layout = null;
            CollectSmoke(game);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AddToBuild(path);
            Debug.Log($"[TankMapBuilder] Built {sceneName}: {env.GetComponentsInChildren<Collider>().Length} cover colliders.");
        }

        private static readonly List<Transform> smokeSources = new();

        private static void CollectSmoke(GameObject game)
        {
            var settings = new SerializedObject(game.GetComponent<TankSurvivalGame>());
            var sources = new List<Transform>();
            foreach (var t in env.GetComponentsInChildren<Transform>())
                if (t.name == "Smoke source" && sources.Count < 14) sources.Add(t);
            var array = settings.FindProperty("ambientSmokeSources");
            array.arraySize = sources.Count;
            for (int i = 0; i < sources.Count; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = sources[i];
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Clear(Transform root)
        {
            for (int i = root.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.GetChild(i).gameObject);
        }

        private static void AddToBuild(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (scenes.Exists(s => s.path == path)) return;
            scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        // ================================================================ materials
        private static readonly Dictionary<string, Material> materials = new();

        private static Material Mat(string name, Color color, float smoothness = .15f)
        {
            if (materials.TryGetValue(name, out var cached) && cached != null) return cached;
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
            {
                if (!AssetDatabase.IsValidFolder("Assets/TankSurvivors/Materials")) AssetDatabase.CreateFolder("Assets/TankSurvivors", "Materials");
                AssetDatabase.CreateFolder("Assets/TankSurvivors/Materials", "Generated");
            }
            string path = $"{MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            materials[name] = material;
            return material;
        }

        // ================================================================ primitives
        private static Transform Group(string name, Vector3 position, float yaw = 0f, Transform parent = null)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent != null ? parent : env, false);
            group.localPosition = position;
            group.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return group;
        }

        /// <summary>A coloured primitive. cover = solid (shells and tanks collide with it).</summary>
        private static Transform Shape(Transform parent, string name, PrimitiveType type, Vector3 position, Vector3 scale, Material material,
            bool cover, Vector3 euler = default)
        {
            var part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localRotation = Quaternion.Euler(euler);
            part.transform.localScale = scale;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (cover)
            {
                part.layer = CoverLayer;
                if (type != PrimitiveType.Cube)
                {
                    Object.DestroyImmediate(part.GetComponent<Collider>());
                    part.AddComponent<BoxCollider>();
                }
            }
            else Object.DestroyImmediate(part.GetComponent<Collider>());
            return part.transform;
        }

        private static Transform Flat(string name, Vector3 center, Vector2 size, Material material, float height = .02f, float yaw = 0f)
            => Shape(env, name, PrimitiveType.Cube, center + Vector3.up * (height * .5f), new Vector3(size.x, height, size.y), material, false,
                new Vector3(0f, yaw, 0f));

        private static void Ground(Color color, string name)
        {
            var ground = Shape(env, "Battlefield ground", PrimitiveType.Cube, new Vector3(0f, -.5f, 0f),
                new Vector3(Arena * 2f + 80f, 1f, Arena * 2f + 80f), Mat(name, color), false);
            ground.gameObject.layer = GroundLayer;
            ground.gameObject.AddComponent<BoxCollider>();
        }

        // ================================================================ asset-pack props
        private static GameObject Prefab(string name)
        {
            if (prefabPaths == null)
            {
                prefabPaths = new Dictionary<string, string>();
                foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    prefabPaths[System.IO.Path.GetFileNameWithoutExtension(path)] = path;
                }
            }
            return prefabPaths.TryGetValue(name, out var found) ? AssetDatabase.LoadAssetAtPath<GameObject>(found) : null;
        }

        /// <summary>
        /// Places a pack prefab. Cover props get their own colliders stripped and one box collider on the root fitted to
        /// the renderers, on the cover layer (that is what shells, tanks and navigation test against).
        /// </summary>
        private static Transform Place(string name, Vector3 position, float yaw, float scale, bool cover = true, Transform parent = null)
        {
            var prefab = Prefab(name);
            if (prefab == null)
            {
                Debug.LogWarning("[TankMapBuilder] Missing prefab " + name);
                return null;
            }
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent != null ? parent : env);
            var t = instance.transform;
            t.localPosition = position;
            t.localRotation = Quaternion.Euler(0f, yaw, 0f);
            t.localScale = Vector3.one * scale;
            foreach (var collider in instance.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
            if (!cover) return t;
            var renderers = instance.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return t;
            var local = new Bounds();
            bool first = true;
            foreach (var renderer in renderers)
            {
                var b = renderer.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3(i % 2 == 0 ? b.min.x : b.max.x, (i / 2) % 2 == 0 ? b.min.y : b.max.y, i < 4 ? b.min.z : b.max.z);
                    var p = t.InverseTransformPoint(corner);
                    if (first) { local = new Bounds(p, Vector3.zero); first = false; }
                    else local.Encapsulate(p);
                }
            }
            var box = instance.AddComponent<BoxCollider>();
            box.center = local.center;
            box.size = local.size;
            instance.layer = CoverLayer;
            return t;
        }

        private static void Crushable(string name, Vector3 position, float yaw = 0f)
        {
            var prefab = Prefab(name);
            if (prefab == null) return;
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, fixtures);
            instance.transform.localPosition = position;
            instance.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }

        // ================================================================ procedural props (custom low-poly models)
        private static void Sandbags(Vector3 position, float yaw, int length = 5, bool curved = false)
        {
            var root = Group("Sandbag wall", position, yaw);
            var bag = Mat("Sandbag", new Color(.62f, .55f, .38f));
            var dark = Mat("Sandbag dark", new Color(.5f, .44f, .3f));
            for (int row = 0; row < 3; row++)
                for (int i = 0; i < length; i++)
                {
                    float x = (i - (length - 1) * .5f) * 1.05f + (row % 2) * .5f;
                    float z = curved ? -Mathf.Pow(x * .22f, 2f) : 0f;
                    Shape(root, "Bag", PrimitiveType.Capsule, new Vector3(x, .25f + row * .42f, z), new Vector3(.5f, .55f, .5f),
                        (i + row) % 3 == 0 ? dark : bag, false, new Vector3(0f, 0f, 90f));
                }
            Shape(root, "Wall collider", PrimitiveType.Cube, new Vector3(0f, .65f, curved ? -.4f : 0f), new Vector3(length * 1.05f + .4f, 1.3f, .9f),
                bag, true).GetComponent<MeshRenderer>().enabled = false;
        }

        private static void Hedgehog(Vector3 position, float yaw)
        {
            var root = Group("Czech hedgehog", position, yaw);
            var steel = Mat("Rusted steel", new Color(.36f, .27f, .2f), .3f);
            Shape(root, "Beam", PrimitiveType.Cube, new Vector3(0f, .9f, 0f), new Vector3(.22f, 2.6f, .22f), steel, false, new Vector3(45f, 0f, 0f));
            Shape(root, "Beam", PrimitiveType.Cube, new Vector3(0f, .9f, 0f), new Vector3(.22f, 2.6f, .22f), steel, false, new Vector3(0f, 0f, 45f));
            Shape(root, "Beam", PrimitiveType.Cube, new Vector3(0f, .9f, 0f), new Vector3(.22f, 2.6f, .22f), steel, false, new Vector3(-45f, 90f, 45f));
            Shape(root, "Collider", PrimitiveType.Cube, new Vector3(0f, .9f, 0f), new Vector3(1.8f, 1.8f, 1.8f), steel, true)
                .GetComponent<MeshRenderer>().enabled = false;
        }

        private static void JerseyBarriers(Vector3 position, float yaw, int count)
        {
            var root = Group("Jersey barriers", position, yaw);
            var concrete = Mat("Concrete barrier", new Color(.72f, .71f, .68f));
            var stripe = Mat("Barrier stripe", new Color(.9f, .55f, .12f));
            for (int i = 0; i < count; i++)
            {
                float x = (i - (count - 1) * .5f) * 3.1f;
                Shape(root, "Barrier base", PrimitiveType.Cube, new Vector3(x, .35f, 0f), new Vector3(3f, .7f, .9f), concrete, true);
                Shape(root, "Barrier top", PrimitiveType.Cube, new Vector3(x, .95f, 0f), new Vector3(3f, .55f, .45f), concrete, false);
                Shape(root, "Stripe", PrimitiveType.Cube, new Vector3(x, .75f, .47f), new Vector3(2.6f, .12f, .02f), stripe, false);
            }
        }

        private static void Crater(Vector3 position, float radius)
        {
            var scorch = Mat("Scorch", new Color(.16f, .14f, .12f), 0f);
            var dirt = Mat("Crater rim", new Color(.35f, .28f, .2f), 0f);
            var root = Group("Crater", position, Random.Range(0f, 360f));
            Shape(root, "Scorch", PrimitiveType.Cylinder, new Vector3(0f, .015f, 0f), new Vector3(radius * 2f, .01f, radius * 2f), scorch, false);
            for (int i = 0; i < 7; i++)
            {
                float a = i / 7f * Mathf.PI * 2f;
                Shape(root, "Rim", PrimitiveType.Sphere, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius * .9f,
                    new Vector3(radius * .7f, .45f, radius * .5f), dirt, false, new Vector3(0f, -a * Mathf.Rad2Deg, 0f));
            }
        }

        private static void Rubble(Transform parent, Vector3 center, float spread, int pieces, Material material)
        {
            for (int i = 0; i < pieces; i++)
            {
                var offset = new Vector3(Random.Range(-spread, spread), 0f, Random.Range(-spread, spread));
                float size = Random.Range(.4f, 1.3f);
                Shape(parent, "Rubble", PrimitiveType.Cube, center + offset + Vector3.up * size * .3f, new Vector3(size, size * .6f, size * .8f),
                    material, false, new Vector3(Random.Range(-25f, 25f), Random.Range(0f, 360f), Random.Range(-25f, 25f)));
            }
        }

        /// <summary>A shelled-out building: broken walls with jagged tops, holes, a collapsed floor slab and rubble.</summary>
        private static void RuinedBuilding(Vector3 position, float yaw, Vector2 size, float height, Color tint, bool smoke)
        {
            var root = Group("Ruined building", position, yaw);
            var wall = Mat("Ruin wall " + ColorUtility.ToHtmlStringRGB(tint), tint);
            var inner = Mat("Ruin interior", new Color(.42f, .4f, .38f));
            var rubble = Mat("Ruin rubble", Color.Lerp(tint, new Color(.4f, .38f, .35f), .5f));
            float hx = size.x * .5f, hz = size.y * .5f;
            // Each wall is cut into columns of random height for a jagged, bombed-out silhouette; some columns are gone.
            void Wall(Vector3 a, Vector3 b)
            {
                float length = Vector3.Distance(a, b);
                int columns = Mathf.Max(2, Mathf.RoundToInt(length / 2.2f));
                var dir = (b - a) / length;
                float yawWall = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg + 90f;
                for (int i = 0; i < columns; i++)
                {
                    if (Random.value < .14f && i > 0 && i < columns - 1) continue;
                    float h = height * Random.Range(.35f, 1f);
                    var mid = Vector3.Lerp(a, b, (i + .5f) / columns);
                    Shape(root, "Wall", PrimitiveType.Cube, mid + Vector3.up * h * .5f, new Vector3(length / columns + .05f, h, .6f), wall, true,
                        new Vector3(0f, yawWall, 0f));
                    if (h > 3.5f && Random.value < .6f)
                        Shape(root, "Window hole", PrimitiveType.Cube, mid + Vector3.up * Mathf.Min(h - 1f, 2.6f), new Vector3(length / columns * .5f, 1.1f, .64f),
                            Mat("Window dark", new Color(.08f, .08f, .09f)), false, new Vector3(0f, yawWall, 0f));
                }
            }
            Wall(new Vector3(-hx, 0f, -hz), new Vector3(hx, 0f, -hz));
            Wall(new Vector3(hx, 0f, -hz), new Vector3(hx, 0f, hz));
            Wall(new Vector3(hx, 0f, hz), new Vector3(-hx, 0f, hz));
            Wall(new Vector3(-hx, 0f, hz), new Vector3(-hx, 0f, -hz));
            Shape(root, "Collapsed slab", PrimitiveType.Cube, new Vector3(hx * .2f, height * .3f, 0f), new Vector3(size.x * .8f, .35f, size.y * .6f),
                inner, false, new Vector3(Random.Range(10f, 22f), 0f, Random.Range(-8f, 8f)));
            Rubble(root, Vector3.zero, Mathf.Min(hx, hz) * .7f, 10, rubble);
            Rubble(root, new Vector3(0f, 0f, -hz - 1.6f), hx * .8f, 6, rubble);
            if (smoke)
            {
                var source = new GameObject("Smoke source").transform;
                source.SetParent(root, false);
                source.localPosition = new Vector3(0f, height * .6f, 0f);
            }
        }

        private static void WreckedCar(string prefab, Vector3 position, float yaw)
        {
            var car = Place(prefab, position, yaw, 1f);
            if (car == null) return;
            // Burnt-out look: tip it a little and darken it.
            car.localRotation = Quaternion.Euler(Random.Range(-6f, 6f), yaw, Random.Range(-10f, 10f));
            var burnt = Mat("Burnt metal", new Color(.15f, .14f, .13f), .2f);
            foreach (var renderer in car.GetComponentsInChildren<MeshRenderer>())
            {
                var shared = renderer.sharedMaterials;
                for (int i = 0; i < shared.Length; i++) if (Random.value < .7f) shared[i] = burnt;
                renderer.sharedMaterials = shared;
            }
        }

        private static bool NearSpawn(Vector3 p, float radius = 16f) => new Vector2(p.x, p.z).sqrMagnitude < radius * radius;

        // ================================================================ MILITARY AIRBASE
        private static void BuildAirbaseLayout()
        {
            Ground(new Color(.55f, .55f, .38f), "Airbase grass");
            var asphalt = Mat("Runway asphalt", new Color(.2f, .21f, .22f));
            var apron = Mat("Apron concrete", new Color(.58f, .58f, .55f));
            var paint = Mat("Runway paint", new Color(.95f, .95f, .9f));
            var yellow = Mat("Taxi paint", new Color(.95f, .78f, .2f));

            // Runway across the north, taxiways down to a wide apron in front of the spawn.
            Flat("Runway", new Vector3(0f, 0f, 62f), new Vector2(236f, 26f), asphalt);
            for (float x = -108f; x <= 108f; x += 12f) Flat("Centerline", new Vector3(x, .01f, 62f), new Vector2(6f, .6f), paint, .03f);
            foreach (float x in new[] { -106f, 106f })
                for (int i = 0; i < 6; i++) Flat("Threshold", new Vector3(x, .01f, 53.5f + i * 3.4f), new Vector2(10f, 1.4f), paint, .03f);
            foreach (float x in new[] { -70f, 0f, 70f }) Flat("Taxiway", new Vector3(x, 0f, 38f), new Vector2(14f, 26f), asphalt);
            Flat("Apron", new Vector3(0f, 0f, 14f), new Vector2(210f, 26f), apron, .025f);
            for (float x = -100f; x <= 100f; x += 25f) Flat("Taxi line", new Vector3(x, .03f, 14f), new Vector2(.5f, 22f), yellow, .03f);
            Flat("Service road", new Vector3(0f, 0f, -44f), new Vector2(220f, 12f), asphalt);
            Flat("Service road", new Vector3(-42f, 0f, -80f), new Vector2(12f, 70f), asphalt);
            Flat("Service road", new Vector3(48f, 0f, -80f), new Vector2(12f, 70f), asphalt);

            // Hangar row beyond the runway.
            Place("Hangar2", new Vector3(-75f, 0f, 98f), 180f, 1f);
            Place("Hangar1", new Vector3(-30f, 0f, 98f), 180f, 1f);
            Place("Hangar4", new Vector3(10f, 0f, 98f), 180f, 1f);
            Place("VehicleHangar_03_Prefeb", new Vector3(50f, 0f, 96f), 180f, 1.8f);
            Place("ControlTower_Prefeb", new Vector3(92f, 0f, 92f), 200f, 1.8f);
            Place("Radar_Prefeb", new Vector3(-108f, 0f, 88f), 0f, 2.4f);
            Place("Radar_Prefeb", new Vector3(108f, 0f, 108f), 90f, 2f);
            foreach (float x in new[] { -95f, -52f, -8f, 32f, 72f }) Place("LightTower_Prefeb", new Vector3(x, 0f, 80f), 0f, 1.6f);

            // Parked aircraft on the apron are the main cover in the open middle.
            Place("Jet_01_Prefeb", new Vector3(-58f, 0f, 18f), 180f, 1.3f);
            Place("Jet_02_Prefeb", new Vector3(-36f, 0f, 18f), 180f, 1.3f);
            Place("Bomber_01_Prefeb", new Vector3(36f, 0f, 20f), 180f, 1.15f);
            Place("Jet_03_Prefeb", new Vector3(62f, 0f, 16f), 160f, 1.3f);
            Place("HeliPad_Prefeb", new Vector3(92f, 0f, 12f), 0f, 3f, false);
            Place("Chopper_01_Prefeb", new Vector3(92f, 0f, 12f), 30f, 1.1f);
            Place("HeliPad_Prefeb", new Vector3(-94f, 0f, 10f), 0f, 3f, false);
            Place("Chopper_02_Prefeb", new Vector3(-94f, 0f, 10f), -20f, 1.1f);
            Place("Jet_Fuel_Tank_Prefeb", new Vector3(-20f, .6f, 26f), 90f, 1.5f);
            Place("Jet_Fuel_Tank02_Prefeb", new Vector3(18f, .6f, 27f), 90f, 1.5f);

            // Base facilities in the south.
            Place("MilitaryBase_Prefeb", new Vector3(-75f, 0f, -72f), 30f, 1.6f);
            Place("Garage1", new Vector3(-12f, 0f, -78f), 0f, 1f);
            Place("Tower1", new Vector3(10f, 0f, -104f), 0f, 1.4f);
            for (int i = 0; i < 4; i++) Place("PersonLivePlace_Prefeb", new Vector3(70f + (i % 2) * 14f, 0f, -66f - (i / 2) * 16f), 90f, 2.4f);
            for (int i = 0; i < 3; i++) Place("OilTank_Prefeb", new Vector3(95f, 0f, -18f - i * 9f), 90f, 1.4f);
            Place("MissilePort_Prefeb", new Vector3(-104f, 0f, -36f), 0f, 6f);
            Place("SpeakerTower_Prefeb", new Vector3(-30f, 0f, -52f), 0f, 1.5f);
            foreach (var p in new[] { new Vector3(-20f, 0f, -96f), new Vector3(-28f, 0f, -110f), new Vector3(30f, 0f, -90f), new Vector3(108f, 0f, -96f) })
                Place("Container" + (1 + Random.Range(0, 4)), p, Random.Range(0, 4) * 90f, 1f);

            // Guard posts on the corners and a fence line (visual only; the arena edge stops tanks).
            foreach (var p in new[] { new Vector3(-114f, 0f, -114f), new Vector3(114f, 0f, -114f), new Vector3(-114f, 0f, 114f), new Vector3(114f, 0f, 114f) })
                Place("GuardPoint_0" + (1 + Random.Range(0, 3)) + "_Prefeb", p, 45f, 1.6f);
            for (float s = -110f; s <= 110f; s += 4.6f)
            {
                Place("Fence_01_Prefeb", new Vector3(s, 0f, 119f), 90f, 1.5f, false);
                Place("Fence_01_Prefeb", new Vector3(s, 0f, -119f), 90f, 1.5f, false);
                Place("Fence_01_Prefeb", new Vector3(119f, 0f, s), 0f, 1.5f, false);
                Place("Fence_01_Prefeb", new Vector3(-119f, 0f, s), 0f, 1.5f, false);
            }

            // Field fortifications break up the long sight lines between the apron and the base.
            var fortifications = new[]
            {
                new Vector3(-24f, 0f, -16f), new Vector3(26f, 0f, -18f), new Vector3(-62f, 0f, -24f), new Vector3(64f, 0f, -28f),
                new Vector3(-98f, 0f, -12f), new Vector3(100f, 0f, 40f), new Vector3(-100f, 0f, 40f), new Vector3(0f, 0f, -28f),
                new Vector3(-40f, 0f, 44f), new Vector3(40f, 0f, 44f)
            };
            foreach (var p in fortifications) Sandbags(p, Random.Range(-30f, 30f), Random.Range(4, 7), Random.value < .5f);
            for (int i = 0; i < 22; i++)
            {
                var p = new Vector3(Random.Range(-108f, 108f), 0f, Random.Range(-60f, 46f));
                if (NearSpawn(p, 18f) || Mathf.Abs(p.z - 14f) < 14f && Mathf.Abs(p.x) < 100f) continue;
                Hedgehog(p, Random.Range(0f, 90f));
            }
            JerseyBarriers(new Vector3(-30f, 0f, -36f), 0f, 4);
            JerseyBarriers(new Vector3(34f, 0f, -36f), 0f, 4);
            JerseyBarriers(new Vector3(-84f, 0f, -44f), 90f, 3);
            for (int i = 0; i < 9; i++)
            {
                var p = new Vector3(Random.Range(-110f, 110f), 0f, Random.Range(-110f, 110f));
                if (!NearSpawn(p, 22f)) Crater(p, Random.Range(2.5f, 4.5f));
            }
            // Burning wreck on the runway.
            var wreck = Group("Burning wreck", new Vector3(-12f, 0f, 60f), 30f);
            Place("Jet_04_Prefeb", Vector3.zero, 0f, 1.2f, true, wreck);
            var smoke = new GameObject("Smoke source").transform;
            smoke.SetParent(wreck, false);
            smoke.localPosition = new Vector3(0f, 2f, 0f);

            foreach (var p in new[] { new Vector3(-8f, 0f, 30f), new Vector3(8f, 0f, 30f), new Vector3(-50f, 0f, -36f), new Vector3(50f, 0f, -36f) })
                for (int i = 0; i < 3; i++) Crushable("Crushable Barrel", p + new Vector3(i * 1.1f, 0f, 0f));
            for (float x = -100f; x <= 100f; x += 20f) Crushable("Crushable Bollard", new Vector3(x, 0f, 28f));
        }

        // ================================================================ DOWNTOWN SIEGE (5x5 blocks)
        private static readonly float[] Avenues = { -150f, -90f, -30f, 30f, 90f, 150f };
        private static readonly float[] Blocks = { -120f, -60f, 0f, 60f, 120f };

        private static void BuildDowntownLayout()
        {
            Ground(new Color(.24f, .24f, .25f), "Street asphalt");
            var sidewalk = Mat("Sidewalk", new Color(.62f, .61f, .58f));
            var lane = Mat("Lane paint", new Color(.92f, .9f, .82f));
            var park = Mat("Park grass", new Color(.33f, .5f, .28f));
            float edge = Arena - 4f;

            foreach (float a in Avenues)
                for (float s = -edge; s <= edge; s += 8f)
                {
                    if (Mathf.Abs(s - Nearest(s)) < 9f) continue;
                    Flat("Lane", new Vector3(a, .01f, s), new Vector2(.35f, 3.5f), lane, .03f);
                    Flat("Lane", new Vector3(s, .01f, a), new Vector2(3.5f, .35f), lane, .03f);
                }

            string[] towers = { "Building Sky_big_color01", "Building Sky_big_color02", "Building Sky_big_color03", "Building Sky_small_color01",
                "Building Sky_small_color02", "Building Sky_small_color03", "Building_Residential_color01", "Building_Residential_color02",
                "Building_Residential_color03" };
            string[] shops = { "Building_Bakery", "Building_Bar", "Building_Books Shop", "Building_Coffee Shop", "Building_Drug Store",
                "Building_Pizza", "Building_Music Store", "Building_Restaurant", "Building_Clothing" };
            Color[] ruinTints = { new Color(.66f, .58f, .5f), new Color(.55f, .52f, .5f), new Color(.6f, .45f, .38f) };

            foreach (float bx in Blocks)
                foreach (float bz in Blocks)
                {
                    var center = new Vector3(bx, 0f, bz);
                    if (bx == 0f && bz == 0f)
                    {
                        // Spawn plaza: a park with a fountain, low cover only.
                        Flat("Plaza", center, new Vector2(44f, 44f), sidewalk, .18f);
                        Flat("Park lawn", center, new Vector2(30f, 30f), park, .22f);
                        var fountain = Group("Fountain", new Vector3(0f, 0f, 22f));
                        Shape(fountain, "Basin", PrimitiveType.Cylinder, new Vector3(0f, .5f, 0f), new Vector3(6f, .5f, 6f), sidewalk, true);
                        Shape(fountain, "Water", PrimitiveType.Cylinder, new Vector3(0f, .95f, 0f), new Vector3(5.2f, .05f, 5.2f),
                            Mat("Water", new Color(.3f, .5f, .65f), .9f), false);
                        foreach (var p in new[] { new Vector3(-17f, 0f, -17f), new Vector3(17f, 0f, -17f), new Vector3(-17f, 0f, 17f), new Vector3(17f, 0f, 17f) })
                            Place("Natures_Big Tree", p, Random.Range(0f, 360f), 1f, false);
                        Sandbags(new Vector3(-12f, 0f, 14f), 20f, 5, true);
                        Sandbags(new Vector3(13f, 0f, -14f), 200f, 5, true);
                        continue;
                    }
                    Flat("Block", center, new Vector2(44f, 44f), sidewalk, .18f);
                    if (bx == 120f && bz == 120f)
                    {
                        Place("Building_Stadium", center, 0f, .9f);
                        continue;
                    }
                    if (bx == -120f && bz == 120f || bx == 120f && bz == -120f)
                    {
                        // Small parks give the outer districts a breather and some low cover.
                        Flat("Park lawn", center, new Vector2(36f, 36f), park, .22f);
                        for (int i = 0; i < 5; i++)
                            Place("Natures_Big Tree", center + new Vector3(Random.Range(-14f, 14f), .2f, Random.Range(-14f, 14f)), Random.Range(0f, 360f), 1f, false);
                        Sandbags(center + new Vector3(0f, .2f, -8f), Random.Range(0f, 360f), 6, true);
                        Hedgehog(center + new Vector3(8f, .2f, 8f), 20f);
                        continue;
                    }
                    if (Random.value < .34f)
                    {
                        RuinedBuilding(center + new Vector3(-9f, 0f, -8f), Random.Range(0, 4) * 90f, new Vector2(16f, 14f), Random.Range(7f, 12f),
                            ruinTints[Random.Range(0, ruinTints.Length)], Random.value < .6f);
                        RuinedBuilding(center + new Vector3(10f, 0f, 10f), Random.Range(0, 4) * 90f, new Vector2(14f, 12f), Random.Range(5f, 9f),
                            ruinTints[Random.Range(0, ruinTints.Length)], Random.value < .3f);
                        Rubble(Group("Street rubble", center + new Vector3(12f, 0f, -12f)), Vector3.zero, 5f, 12, Mat("Ruin rubble", new Color(.5f, .47f, .44f)));
                    }
                    else
                    {
                        Place(towers[Random.Range(0, towers.Length)], center + new Vector3(-11f, .18f, -11f), Random.Range(0, 4) * 90f, 1f);
                        Place(shops[Random.Range(0, shops.Length)], center + new Vector3(11f, .18f, -12f), 0f, 1f);
                        Place(towers[Random.Range(0, towers.Length)], center + new Vector3(11f, .18f, 11f), Random.Range(0, 4) * 90f, 1f);
                        if (Random.value < .6f) Place(shops[Random.Range(0, shops.Length)], center + new Vector3(-12f, .18f, 12f), 180f, 1f);
                        else RuinedBuilding(center + new Vector3(-11f, .18f, 11f), 0f, new Vector2(13f, 12f), 8f, ruinTints[0], true);
                    }
                    foreach (var corner in new[] { new Vector3(-21f, 0f, -21f), new Vector3(21f, 0f, -21f), new Vector3(-21f, 0f, 21f), new Vector3(21f, 0f, 21f) })
                        Crushable("Crushable Streetlight", center + corner, Random.Range(0, 4) * 90f);
                }

            // Outer ring between the last avenue and the arena edge: factories, a market, a gas station and ruins.
            float ring = Arena - 11f;
            Place("Building_Factory", new Vector3(-ring, 0f, -60f), 0f, 1f);
            Place("Building_Factory", new Vector3(ring, 0f, 60f), 180f, 1f);
            Place("Building_Super Market", new Vector3(60f, 0f, -ring), 0f, .85f);
            Place("Building_Gas Station", new Vector3(-60f, 0f, ring), 90f, .8f);
            for (int i = 0; i < 10; i++)
            {
                float along = -150f + i * 33f;
                int side = i % 4;
                var p = side switch
                {
                    0 => new Vector3(ring, 0f, along),
                    1 => new Vector3(-ring, 0f, along),
                    2 => new Vector3(along, 0f, ring),
                    _ => new Vector3(along, 0f, -ring)
                };
                if (Mathf.Abs(Mathf.Abs(along) - 60f) < 18f) continue;
                RuinedBuilding(p, side < 2 ? 90f : 0f, new Vector2(16f, 12f), Random.Range(7f, 12f), ruinTints[i % 3], i % 3 == 0);
            }

            string[] wrecks = { "Vehicle_Bus_color01", "Vehicle_Car_color01", "Vehicle_Car_color02", "Vehicle_SUV_color01", "Vehicle_Taxi",
                "Vehicle_Truck_color01", "Vehicle_Police Car", "Vehicle_Pick up Truck_color02" };
            foreach (float a in Avenues)
                foreach (float b in Avenues)
                {
                    var crossing = new Vector3(a, 0f, b);
                    if (Random.value < .55f) JerseyBarriers(crossing + new Vector3(Random.Range(-4f, 4f), 0f, Random.Range(-4f, 4f)),
                        Random.Range(0, 2) * 90f + Random.Range(-15f, 15f), Random.Range(2, 4));
                    else Sandbags(crossing, Random.Range(0f, 360f), 5, true);
                }
            for (int i = 0; i < 60; i++)
            {
                bool alongX = Random.value < .5f;
                float a = Avenues[Random.Range(0, Avenues.Length)];
                float s = Random.Range(-edge, edge);
                var p = alongX ? new Vector3(s, 0f, a + Random.Range(-4f, 4f)) : new Vector3(a + Random.Range(-4f, 4f), 0f, s);
                if (NearSpawn(p, 20f) || Mathf.Abs(s - Nearest(s)) < 10f) continue;
                if (Random.value < .55f) WreckedCar(wrecks[Random.Range(0, wrecks.Length)], p, (alongX ? 90f : 0f) + Random.Range(-35f, 35f));
                else Hedgehog(p, Random.Range(0f, 90f));
            }
            for (int i = 0; i < 26; i++)
            {
                float a = Avenues[Random.Range(0, Avenues.Length)];
                var p = Random.value < .5f ? new Vector3(Random.Range(-edge, edge), 0f, a) : new Vector3(a, 0f, Random.Range(-edge, edge));
                if (!NearSpawn(p, 20f)) Crater(p, Random.Range(2f, 3.5f));
            }
            foreach (float a in Avenues)
                for (float s = -edge + 10f; s <= edge - 10f; s += 30f)
                    Crushable("Crushable Bollard", new Vector3(a + 7.5f, 0f, s + 15f));
        }

        private static float Nearest(float s)
        {
            float best = Avenues[0];
            foreach (float a in Avenues) if (Mathf.Abs(a - s) < Mathf.Abs(best - s)) best = a;
            return best;
        }

        // ================================================================ OIL REFINERY (custom industrial models)
        private static void StorageTank(Vector3 position, float radius, float height, bool burnt)
        {
            var root = Group(burnt ? "Burnt storage tank" : "Storage tank", position, Random.Range(0f, 360f));
            var shell = burnt ? Mat("Burnt metal", new Color(.15f, .14f, .13f), .2f) : Mat("Tank white", new Color(.86f, .85f, .8f), .35f);
            var band = Mat("Tank band", new Color(.75f, .32f, .18f), .3f);
            var steel = Mat("Rusted steel", new Color(.36f, .27f, .2f), .3f);
            float h = burnt ? height * .55f : height;
            Shape(root, "Shell", PrimitiveType.Cylinder, new Vector3(0f, h * .5f, 0f), new Vector3(radius * 2f, h * .5f, radius * 2f), shell, true);
            if (!burnt)
            {
                Shape(root, "Roof", PrimitiveType.Cylinder, new Vector3(0f, h + .3f, 0f), new Vector3(radius * 1.9f, .3f, radius * 1.9f), shell, false);
                Shape(root, "Band", PrimitiveType.Cylinder, new Vector3(0f, h * .78f, 0f), new Vector3(radius * 2.03f, .45f, radius * 2.03f), band, false);
            }
            // Spiral stair hint: a slanted strip up the side and a railing on top.
            Shape(root, "Stair", PrimitiveType.Cube, new Vector3(radius + .25f, h * .5f, 0f), new Vector3(.5f, h * 1.1f, 1.2f), steel, false,
                new Vector3(0f, 0f, 0f) + new Vector3(35f, 0f, 0f));
            if (burnt)
            {
                for (int i = 0; i < 8; i++)
                {
                    float a = i / 8f * Mathf.PI * 2f;
                    float jag = Random.Range(.5f, 2.6f);
                    Shape(root, "Torn plate", PrimitiveType.Cube, new Vector3(Mathf.Cos(a) * radius * .95f, h + jag * .5f, Mathf.Sin(a) * radius * .95f),
                        new Vector3(.25f, jag, radius * .7f), shell, false, new Vector3(Random.Range(-15f, 15f), -a * Mathf.Rad2Deg, Random.Range(-10f, 10f)));
                }
                var source = new GameObject("Smoke source").transform;
                source.SetParent(root, false);
                source.localPosition = new Vector3(0f, h + 1f, 0f);
            }
        }

        private static void TankFarm(Vector3 center, int columns, int rows, float spacing, float radius, float height)
        {
            var concrete = Mat("Concrete barrier", new Color(.72f, .71f, .68f));
            float w = columns * spacing, d = rows * spacing;
            var bund = Group("Bund wall", center);
            // Low containment wall with gaps for the access roads so tanks can drive between the storage tanks.
            void Side(Vector3 a, Vector3 b)
            {
                var mid = (a + b) * .5f;
                float length = Vector3.Distance(a, b);
                float gap = 10f;
                var dir = (b - a).normalized;
                float half = (length - gap) * .5f;
                foreach (float sign in new[] { -1f, 1f })
                {
                    var c = mid + dir * sign * (gap * .5f + half * .5f);
                    Shape(bund, "Bund", PrimitiveType.Cube, c + Vector3.up * .6f,
                        Mathf.Abs(dir.x) > .5f ? new Vector3(half, 1.2f, .8f) : new Vector3(.8f, 1.2f, half), concrete, true);
                }
            }
            Side(new Vector3(-w * .5f, 0f, -d * .5f), new Vector3(w * .5f, 0f, -d * .5f));
            Side(new Vector3(-w * .5f, 0f, d * .5f), new Vector3(w * .5f, 0f, d * .5f));
            Side(new Vector3(-w * .5f, 0f, -d * .5f), new Vector3(-w * .5f, 0f, d * .5f));
            Side(new Vector3(w * .5f, 0f, -d * .5f), new Vector3(w * .5f, 0f, d * .5f));
            for (int x = 0; x < columns; x++)
                for (int z = 0; z < rows; z++)
                {
                    var p = center + new Vector3((x - (columns - 1) * .5f) * spacing, 0f, (z - (rows - 1) * .5f) * spacing);
                    if (Random.value < .12f) continue;
                    StorageTank(p, radius * Random.Range(.85f, 1.05f), height * Random.Range(.8f, 1.1f), Random.value < .2f);
                }
        }

        private static void DistillationColumn(Vector3 position, float radius, float height)
        {
            var root = Group("Distillation column", position);
            var metal = Mat("Column metal", new Color(.7f, .7f, .68f), .45f);
            var steel = Mat("Rusted steel", new Color(.36f, .27f, .2f), .3f);
            var yellow = Mat("Safety yellow", new Color(.92f, .74f, .18f), .3f);
            Shape(root, "Skirt", PrimitiveType.Cylinder, new Vector3(0f, 1.5f, 0f), new Vector3(radius * 2.4f, 1.5f, radius * 2.4f), steel, true);
            Shape(root, "Column", PrimitiveType.Cylinder, new Vector3(0f, height * .5f, 0f), new Vector3(radius * 2f, height * .5f, radius * 2f), metal, false);
            Shape(root, "Cap", PrimitiveType.Sphere, new Vector3(0f, height, 0f), new Vector3(radius * 2f, radius * 1.2f, radius * 2f), metal, false);
            for (float y = 5f; y < height - 2f; y += 5f)
                Shape(root, "Platform", PrimitiveType.Cylinder, new Vector3(0f, y, 0f), new Vector3(radius * 3f, .08f, radius * 3f), yellow, false);
            Shape(root, "Ladder", PrimitiveType.Cube, new Vector3(radius + .3f, height * .5f, 0f), new Vector3(.15f, height, .6f), yellow, false);
        }

        private static void PipeRack(Vector3 a, Vector3 b, float height = 4.5f)
        {
            var steel = Mat("Rack steel", new Color(.45f, .3f, .2f), .25f);
            Material[] pipeColors =
            {
                Mat("Pipe grey", new Color(.6f, .6f, .58f), .4f), Mat("Pipe yellow", new Color(.85f, .7f, .2f), .4f),
                Mat("Pipe red", new Color(.65f, .2f, .15f), .4f)
            };
            var root = Group("Pipe rack", (a + b) * .5f);
            var dir = b - a;
            float length = dir.magnitude;
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            root.localRotation = Quaternion.Euler(0f, yaw, 0f);
            for (float z = -length * .5f; z <= length * .5f + .1f; z += 9f)
            {
                // Supports are solid; tanks drive under the pipes between them.
                Shape(root, "Support", PrimitiveType.Cube, new Vector3(-2.2f, height * .5f, z), new Vector3(.5f, height, .5f), steel, true);
                Shape(root, "Support", PrimitiveType.Cube, new Vector3(2.2f, height * .5f, z), new Vector3(.5f, height, .5f), steel, true);
                Shape(root, "Beam", PrimitiveType.Cube, new Vector3(0f, height, z), new Vector3(5f, .35f, .35f), steel, false);
            }
            for (int i = 0; i < 3; i++)
                Shape(root, "Pipe", PrimitiveType.Cylinder, new Vector3(-1.4f + i * 1.4f, height + .55f, 0f), new Vector3(.7f, length * .5f, .7f),
                    pipeColors[i], false, new Vector3(90f, 0f, 0f));
        }

        private static void FlareStack(Vector3 position, float height)
        {
            var root = Group("Flare stack", position);
            var red = Mat("Stack red", new Color(.75f, .2f, .15f), .3f);
            var white = Mat("Tank white", new Color(.86f, .85f, .8f), .35f);
            for (int i = 0; i < 6; i++)
                Shape(root, "Stack", PrimitiveType.Cylinder, new Vector3(0f, height / 12f * (2 * i + 1), 0f), new Vector3(1.4f, height / 12f, 1.4f),
                    i % 2 == 0 ? red : white, i == 0);
            var flame = Shape(root, "Flame", PrimitiveType.Sphere, new Vector3(0f, height + 1.2f, 0f), new Vector3(1.6f, 2.8f, 1.6f),
                Mat("Flame", new Color(1f, .55f, .1f), 0f), false);
            var material = flame.GetComponent<MeshRenderer>().sharedMaterial;
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", new Color(4f, 1.6f, .3f));
            var glow = new GameObject("Flare light").AddComponent<Light>();
            glow.transform.SetParent(root, false);
            glow.transform.localPosition = new Vector3(0f, height + 1.5f, 0f);
            glow.type = LightType.Point;
            glow.color = new Color(1f, .6f, .25f);
            glow.range = 30f;
            glow.intensity = 6f;
            var source = new GameObject("Smoke source").transform;
            source.SetParent(root, false);
            source.localPosition = new Vector3(0f, height + 3f, 0f);
        }

        /// <summary>Scatters sheds, container stacks and small tanks into open ground that is off the roads and not already built on.</summary>
        private static void FillEmptyLots(float edge)
        {
            Physics.SyncTransforms();
            int mask = 1 << CoverLayer;
            int placed = 0;
            for (int attempt = 0; attempt < 400 && placed < 46; attempt++)
            {
                var p = new Vector3(Random.Range(-edge + 6f, edge - 6f), 0f, Random.Range(-edge + 6f, edge - 6f));
                if (Mathf.Abs(p.x) < 14f || Mathf.Abs(p.z) < 14f || NearSpawn(p, 30f)) continue;
                if (Mathf.Abs(Mathf.Abs(p.x) - 100f) < 12f || Mathf.Abs(Mathf.Abs(p.z) - 100f) < 12f) continue;
                if (Physics.CheckBox(p + Vector3.up * 2f, new Vector3(9f, 2f, 9f), Quaternion.identity, mask)) continue;
                float yaw = Random.Range(0, 4) * 90f;
                switch (Random.Range(0, 6))
                {
                    case 0:
                    case 1:
                        Place("Container" + (1 + Random.Range(0, 4)), p, yaw, 1f);
                        if (Random.value < .5f) Place("Container" + (1 + Random.Range(0, 4)), p + new Vector3(0f, 3.6f, 0f), yaw + Random.Range(-8f, 8f), 1f);
                        break;
                    case 2: Place("PersonLivePlace_Prefeb", p, yaw, 2.4f); break;
                    case 3: Place("OilTank_Prefeb", p, yaw, 1.5f); break;
                    case 4: StorageTank(p, Random.Range(3f, 4.5f), Random.Range(4f, 6f), Random.value < .3f); break;
                    default: Sandbags(p, yaw, 6, true); Hedgehog(p + new Vector3(4f, 0f, 3f), 30f); break;
                }
                Physics.SyncTransforms();
                placed++;
            }
        }

        private static void BuildRefineryLayout()
        {
            Ground(new Color(.6f, .5f, .38f), "Refinery dirt");
            var asphalt = Mat("Runway asphalt", new Color(.2f, .21f, .22f));
            var concrete = Mat("Apron concrete", new Color(.58f, .58f, .55f));
            var yellow = Mat("Taxi paint", new Color(.95f, .78f, .2f));
            float edge = Arena - 6f;

            // Road grid: a central cross and a ring road; process units sit in the four quadrants.
            Flat("Main road", Vector3.zero, new Vector2(Arena * 2f, 14f), asphalt);
            Flat("Main road", Vector3.zero, new Vector2(14f, Arena * 2f), asphalt);
            foreach (float r in new[] { -100f, 100f })
            {
                Flat("Ring road", new Vector3(0f, 0f, r), new Vector2(214f, 12f), asphalt);
                Flat("Ring road", new Vector3(r, 0f, 0f), new Vector2(12f, 214f), asphalt);
            }
            for (float s = -edge; s <= edge; s += 10f)
            {
                if (Mathf.Abs(s) < 10f) continue;
                Flat("Road line", new Vector3(s, .01f, 0f), new Vector2(5f, .4f), yellow, .03f);
                Flat("Road line", new Vector3(0f, .01f, s), new Vector2(.4f, 5f), yellow, .03f);
            }
            Flat("Control pad", Vector3.zero, new Vector2(34f, 34f), concrete, .025f);

            // NE: main tank farm. SE: smaller farm with horizontal tanks and the truck loading rack.
            TankFarm(new Vector3(55f, 0f, 55f), 3, 3, 24f, 8f, 9f);
            TankFarm(new Vector3(140f, 0f, 140f), 2, 2, 22f, 7f, 8f);
            TankFarm(new Vector3(55f, 0f, -140f), 3, 2, 22f, 7f, 8f);
            for (int i = 0; i < 4; i++) Place("OilTank_Prefeb", new Vector3(40f + i * 12f, 0f, -55f), 90f, 1.6f);
            var loading = Group("Loading rack", new Vector3(140f, 0f, -55f));
            for (int i = 0; i < 4; i++)
            {
                Shape(loading, "Canopy post", PrimitiveType.Cube, new Vector3(-12f + i * 8f, 3f, -4f), new Vector3(.6f, 6f, .6f), Mat("Rack steel", new Color(.45f, .3f, .2f), .25f), true);
                Shape(loading, "Canopy post", PrimitiveType.Cube, new Vector3(-12f + i * 8f, 3f, 4f), new Vector3(.6f, 6f, .6f), Mat("Rack steel", new Color(.45f, .3f, .2f), .25f), true);
            }
            Shape(loading, "Canopy roof", PrimitiveType.Cube, new Vector3(0f, 6.2f, 0f), new Vector3(30f, .4f, 10f), Mat("Pipe yellow", new Color(.85f, .7f, .2f), .4f), false);
            foreach (float x in new[] { -8f, 4f }) Place("Vehicle_Truck_color01", loading.position + new Vector3(x, 0f, 0f), 90f, 1.2f);

            // NW: process units — distillation columns linked by pipe racks, the flare stack in the corner.
            DistillationColumn(new Vector3(-45f, 0f, 45f), 2.6f, 26f);
            DistillationColumn(new Vector3(-62f, 0f, 58f), 2.2f, 20f);
            DistillationColumn(new Vector3(-40f, 0f, 72f), 3f, 30f);
            DistillationColumn(new Vector3(-130f, 0f, 60f), 2.4f, 22f);
            DistillationColumn(new Vector3(-60f, 0f, 135f), 2.4f, 24f);
            FlareStack(new Vector3(-150f, 0f, 150f), 34f);
            Place("Building_Factory", new Vector3(-75f, 0f, 30f), 90f, 1f);
            Place("Building_Factory", new Vector3(-140f, 0f, 120f), 0f, 1f);

            // SW: workshops, warehouses and a container yard.
            Place("Garage1", new Vector3(-50f, 0f, -45f), 0f, 1f);
            Place("Hangar1", new Vector3(-140f, 0f, -55f), 90f, .9f);
            Place("MilitaryBase_Prefeb", new Vector3(-55f, 0f, -140f), 0f, 1.5f);
            Place("Tower1", new Vector3(-80f, 0f, -80f), 0f, 1.4f);
            for (int i = 0; i < 10; i++)
            {
                var p = new Vector3(-150f + (i % 5) * 9f, 0f, -150f + (i / 5) * 18f);
                Place("Container" + (1 + Random.Range(0, 4)), p, Random.value < .5f ? 0f : 90f, 1f);
            }
            for (int i = 0; i < 6; i++)
                Place("Container" + (1 + Random.Range(0, 4)), new Vector3(-30f - i * 6f, 0f, -80f + Random.Range(-3f, 3f)), 0f, 1f);

            // Pipe racks run along the main roads and between the units.
            PipeRack(new Vector3(-95f, 0f, 14f), new Vector3(-12f, 0f, 14f));
            PipeRack(new Vector3(14f, 0f, 95f), new Vector3(14f, 0f, 18f));
            PipeRack(new Vector3(-14f, 0f, -18f), new Vector3(-14f, 0f, -95f));
            PipeRack(new Vector3(18f, 0f, -14f), new Vector3(95f, 0f, -14f));
            PipeRack(new Vector3(-110f, 0f, 110f), new Vector3(-110f, 0f, 30f));
            PipeRack(new Vector3(30f, 0f, 110f), new Vector3(110f, 0f, 110f));
            PipeRack(new Vector3(-30f, 0f, -110f), new Vector3(-110f, 0f, -110f));
            PipeRack(new Vector3(110f, 0f, -30f), new Vector3(110f, 0f, -110f));

            // Fortifications and battle damage.
            foreach (var p in new[] { new Vector3(-20f, 0f, 22f), new Vector3(22f, 0f, -22f), new Vector3(-24f, 0f, -26f), new Vector3(26f, 0f, 24f) })
                Sandbags(p, Random.Range(0f, 360f), 5, true);
            foreach (float a in new[] { -100f, 100f })
                foreach (float b in new[] { -100f, 0f, 100f })
                {
                    JerseyBarriers(new Vector3(a, 0f, b) + new Vector3(Random.Range(-3f, 3f), 0f, Random.Range(-3f, 3f)), Random.Range(0, 2) * 90f, 3);
                    Sandbags(new Vector3(b, 0f, a) + new Vector3(8f, 0f, 8f), Random.Range(0f, 360f), 5, Random.value < .5f);
                }
            for (int i = 0; i < 36; i++)
            {
                var p = new Vector3(Random.Range(-edge, edge), 0f, Random.Range(-edge, edge));
                if (NearSpawn(p, 22f)) continue;
                Hedgehog(p, Random.Range(0f, 90f));
            }
            for (int i = 0; i < 20; i++)
            {
                var p = new Vector3(Random.Range(-edge, edge), 0f, Random.Range(-edge, edge));
                if (!NearSpawn(p, 24f)) Crater(p, Random.Range(2.5f, 4.5f));
            }
            string[] wrecks = { "Vehicle_Truck_color01", "Vehicle_Pick up Truck_color02", "Vehicle_SUV_color01", "Vehicle_Car_color01" };
            for (int i = 0; i < 14; i++)
            {
                float s = Random.Range(-edge, edge);
                var p = Random.value < .5f ? new Vector3(s, 0f, Random.Range(-4f, 4f)) : new Vector3(Random.Range(-4f, 4f), 0f, s);
                if (!NearSpawn(p, 24f)) WreckedCar(wrecks[Random.Range(0, wrecks.Length)], p, Random.Range(0f, 360f));
            }
            for (int i = 0; i < 18; i++)
            {
                var p = new Vector3(Random.Range(-edge, edge), 0f, Random.Range(-edge, edge));
                if (NearSpawn(p, 14f)) continue;
                for (int j = 0; j < 3; j++) Crushable("Crushable Barrel", p + new Vector3(j * 1.1f, 0f, Random.Range(-.4f, .4f)));
            }
            FillEmptyLots(edge);
            for (float s = -edge + 10f; s <= edge - 10f; s += 24f)
            {
                if (Mathf.Abs(s) < 14f) continue;
                Crushable("Crushable Streetlight", new Vector3(s, 0f, 9f));
                Crushable("Crushable Streetlight", new Vector3(9f, 0f, s));
            }
        }
    }
}
#endif
