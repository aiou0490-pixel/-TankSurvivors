using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TankSurvivors
{
    internal sealed class TankBattleEffects : MonoBehaviour
    {
        private Material particleMaterial;
        private Texture2D particleTexture;
        private const int MaxCachedPerKind = 32;
        private Transform effectsRoot;
        private readonly Dictionary<string, Stack<Transform>> pools = new();
        private readonly List<RunningEffect> running = new(64);
        private TankAudio audioCache;
        private TankAudio Audio => audioCache != null ? audioCache : audioCache = GetComponent<TankAudio>();

        private struct RunningEffect
        {
            internal Transform Root;
            internal string Kind; // pool key (reading Object.name allocates a new string every time)
            internal float EndTime;
        }

        internal void ShellImpact(Vector3 position, Vector3 incoming, bool hostile)
        {
            if (Audio != null) Audio.PlayAt(TankAudio.Sound.Impact, position, hostile ? .45f : .55f);
            var effect = BeginEffect("Shell impact", position, 1.25f);
            var outward = -incoming * .65f + Vector3.up * .6f;
            var fire = hostile ? new Color32(255, 102, 63, 255) : new Color32(255, 184, 72, 255);
            Burst(effect, "Flash", 6, outward, 1.8f, 4f, .27f, .60f, .12f, .28f, -.05f, fire, 2f);
            Burst(effect, "Sparks", 13, outward, 3f, 8f, .045f, .12f, .12f, .37f, .55f,
                new Color32(255, 211, 125, 255), .4f);
            Burst(effect, "Dust", 7, Vector3.up * .25f, .35f, 1.8f, .24f, .46f, .40f, .85f, -.08f,
                new Color32(146, 115, 91, 205), 2.4f);
        }

        internal void TrackDust(Vector3 position,Color tint,Quaternion heading,Material tread)
        {
            var print=BeginEffect("Tread impression",position+Vector3.up*.023f,2.9f);
            print.rotation=heading;
            if(print.childCount==0) {
                var pad=GameObject.CreatePrimitive(PrimitiveType.Cube);
                var collider=pad.GetComponent<Collider>();collider.enabled=false;Destroy(collider);
                pad.transform.SetParent(print,false);pad.transform.localScale=new Vector3(.37f,.018f,.68f);
                var renderer=pad.GetComponent<MeshRenderer>();renderer.sharedMaterial=tread;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
            }
            var plume=BeginEffect("Track dust",position,.65f);
            Burst(plume,"Grit",4,Vector3.up*.45f,.2f,.8f,.08f,.19f,.25f,.55f,.1f,tint,1.6f);
        }

        internal void TankCollision(Vector3 position, bool dashImpact = false)
        {
            var clip = dashImpact ? TankAudio.Sound.DashImpact : TankAudio.Sound.Clank;
            if (Audio != null) Audio.PlayAt(clip, position, .6f);
            var effect = BeginEffect("Tank collision", position, .9f);
            Burst(effect, "Metal sparks", 17, Vector3.up * .25f, 2.4f, 6.2f, .046f, .11f, .14f, .34f, .65f,
                new Color32(255, 218, 147, 255), .5f);
            Burst(effect, "Collision dust", 9, Vector3.up * .46f, .45f, 2.1f, .28f, .56f, .34f, .72f, -.08f,
                new Color32(171, 128, 87, 205), 2.2f);
        }

        internal void TankExplosion(Vector3 position)
        {
            if (Audio != null) Audio.PlayAt(TankAudio.Sound.Explosion, position, .9f);
            var effect = BeginEffect("Tank explosion", position, 2.6f);
            Burst(effect, "Fireball", 24, Vector3.up * .27f, 2.2f, 5.5f, .44f, 1.1f, .22f, .66f, -.12f,
                new Color32(255, 147, 52, 255), 2.2f);
            Burst(effect, "Hot fragments", 26, Vector3.up * .6f, 4.5f, 10f, .065f, .17f, .27f, .68f, .85f,
                new Color32(255, 208, 91, 255), .5f);
            Burst(effect, "Smoke plume", 20, Vector3.up * 1.15f, .28f, 2.05f, .48f, 1.25f, .85f, 2.1f, -.12f,
                new Color32(89, 75, 68, 225), 2.5f);
        }

        /// <summary>Thick grey smoke wall around a point (Toramaru's skill).</summary>
        internal void SmokeScreen(Vector3 position, float duration, float radius)
        {
            if (Audio != null) Audio.PlayAt(TankAudio.Sound.Impact, position, .6f);
            for (int i = 0; i < 6; i++)
            {
                float angle = i * 60f * Mathf.Deg2Rad;
                var point = position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius * .45f;
                var effect = BeginEffect("Smoke screen", point, duration + 2f);
                Burst(effect, "Smoke wall", 26, Vector3.up * .15f, .4f, 1.6f, 2.4f, 4f, duration * .75f, duration + 1f, -.015f,
                    new Color32(168, 166, 158, 225), 2.2f);
            }
        }

        /// <summary>Looping sand or snow streaks in a box around the camera (Storm operation).</summary>
        internal ParticleSystem StartWeather(Transform follow, Color color, bool snow)
        {
            var emitter = CreateBurst(follow, "Weather", 900, snow ? .05f : 0f, 1f);
            emitter.transform.localPosition = new Vector3(0f, 2f, 18f);
            var main = emitter.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(snow ? 2f : 9f, snow ? 4f : 16f);
            main.startSize = new ParticleSystem.MinMaxCurve(snow ? .15f : .12f, snow ? .3f : .28f);
            main.startColor = color;
            var shape = emitter.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(44f, 16f, 36f);
            // Sand is blown sideways; snow drifts down.
            emitter.transform.localRotation = snow ? Quaternion.Euler(80f, 0f, 0f) : Quaternion.Euler(0f, -90f, 0f);
            var emission = emitter.emission;
            emission.enabled = true;
            emission.rateOverTime = snow ? 380f : 600f;
            emitter.Play(false);
            return emitter;
        }

        internal void StartAmbientSmoke(Transform source)
        {
            var emitter = CreateBurst(source, "Ambient smoke", 24, -.08f, 2.6f);
            var main = emitter.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4.2f, 6.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.65f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.6f, 2.4f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color32(65, 60, 57, 133), new Color32(109, 97, 89, 116));

            var shape = emitter.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 13f;
            shape.radius = .24f;
            emitter.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            var emission = emitter.emission;
            emission.enabled = true;
            emission.rateOverTime = 3.1f;
            emitter.Simulate(4.5f, false);
            emitter.Play(false);
        }

        // Three world-space emitters serve the whole scene. No per-wreck objects or gameplay RNG.
        private ParticleSystem wreckSmoke, wreckFire, hullSmoke;
        private readonly (Vector3 point, float end)[] wrecks = new (Vector3, float)[10];
        private int wreckCount, replaceWreck;
        private float nextEmberAt, nextHullAt;

        internal void LeaveEmbers(Vector3 point)
        {
            int slot = wreckCount < wrecks.Length ? wreckCount++ : replaceWreck++ % wrecks.Length;
            wrecks[slot] = (point + Vector3.up * .13f, Time.time + 2.7f);
        }

        private static void Puff(ParticleSystem system, Vector3 point, Vector3 velocity,
            float size, float lifetime, Color color)
        {
            if (!system.isPlaying) system.Play(false);
            system.Emit(new ParticleSystem.EmitParams
            {
                position = point, velocity = velocity, startSize = size,
                startLifetime = lifetime, startColor = color
            }, 1);
        }

        private void TickEmbers(float now)
        {
            if (wreckCount == 0 || now < nextEmberAt) return;
            nextEmberAt = now + .13f;
            if (wreckSmoke == null) wreckSmoke = CreateBurst(transform, "Wreck smoke", 120, -.035f, 2.4f);
            if (wreckFire == null) wreckFire = CreateBurst(transform, "Wreck flames", 120, -.065f, .22f);
            for (int i = wreckCount - 1; i >= 0; --i)
            {
                var (point, end) = wrecks[i];
                if (now >= end) { wrecks[i] = wrecks[--wreckCount]; continue; }
                float t = now * 9f + i * 2.4f, strength = Mathf.Clamp01((end - now) / 1.25f);
                var drift = new Vector3(Mathf.Sin(t), 0f, Mathf.Cos(t * .7f));
                Puff(wreckSmoke, point + drift * .24f, Vector3.up * 1.65f + drift * .39f,
                    1.52f, 1.5f, new Color(.14f, .15f, .16f, .74f * strength));
                if (strength < .28f) continue;
                float flicker = 1f + .18f * Mathf.Sin(t * 2.3f);
                Puff(wreckFire, point + drift * .4f, Vector3.up * (2.3f * flicker), 1.42f * strength, .58f,
                    new Color(1f, .28f, .034f, .97f));
                Puff(wreckFire, point - drift * .29f, Vector3.up * 1.55f, .95f * strength, .39f,
                    new Color(1f, .76f, .16f, .99f));
                Puff(wreckFire, point + drift * .52f, Vector3.up * 3.3f + drift, .15f, .56f,
                    new Color(1f, .68f, .16f, .94f));
            }
        }

        internal void DamageSmoke(Transform hull, float scale, float hp, float clock)
        {
            if (clock < nextHullAt) return;
            float damage = Mathf.Clamp01((.6f - hp) / .5f);
            nextHullAt = clock + Mathf.Lerp(.46f, .095f, damage);
            if (hullSmoke == null) hullSmoke = CreateBurst(transform, "Hull damage smoke", 18, -.04f, 2f);
            // Trail off the left rear deck, clear of the centre of the sight.
            Vector3 point = hull.position + (hull.up * .94f - hull.forward * 1.02f - hull.right * .47f) * scale;
            Vector3 drift = -hull.right * (.52f + .24f * Mathf.Sin(clock * 6f)) - hull.forward * .48f;
            float shade = Mathf.Lerp(.48f, .11f, damage);
            Puff(hullSmoke, point, Vector3.up * 1.72f + drift,
                .65f + .58f * damage, 1.52f, new Color(shade, shade, shade + .02f, .32f + .46f * damage));
        }

        internal void Clear()
        {
            wreckCount = replaceWreck = 0;
            nextHullAt = nextEmberAt = 0f;
            if (wreckSmoke) wreckSmoke.Clear(false);
            if (wreckFire) wreckFire.Clear(false);
            if (hullSmoke) hullSmoke.Clear(false);
            foreach (var effect in running) Release(effect.Root, effect.Kind);
            running.Clear();
        }

        private void Update()
        {
            float now = Time.time;
            TickEmbers(now);
            for (int i = running.Count - 1; i >= 0; i--)
            {
                var effect = running[i];
                if (effect.EndTime > now) continue;
                Release(effect.Root, effect.Kind);
                int last = running.Count - 1;
                running[i] = running[last];
                running.RemoveAt(last);
            }
        }

        private Transform BeginEffect(string objectName, Vector3 position, float life)
        {
            if (effectsRoot == null)
            {
                effectsRoot = new GameObject("Battle effects").transform;
                effectsRoot.SetParent(transform, false);
            }

            if (!pools.TryGetValue(objectName, out var pool))
            {
                pool = new Stack<Transform>();
                pools.Add(objectName, pool);
            }

            Transform effect;
            if (pool.Count > 0)
                effect = pool.Pop();
            else
            {
                effect = new GameObject(objectName).transform;
                effect.SetParent(effectsRoot, false);
            }

            effect.position = position;
            effect.gameObject.SetActive(true);
            running.Add(new RunningEffect { Root = effect, Kind = objectName, EndTime = Time.time + life });
            return effect;
        }

        private void Release(Transform effect, string kind)
        {
            for (int i = 0; i < effect.childCount; i++)
                if (effect.GetChild(i).TryGetComponent<ParticleSystem>(out var particles))
                    particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            effect.gameObject.SetActive(false);
            var pool = pools[kind];
            if (pool.Count < MaxCachedPerKind)
                pool.Push(effect);
            else
                Destroy(effect.gameObject);
        }

        private void Burst(Transform parent, string partName, int count, Vector3 upwardBias, float minSpeed, float maxSpeed,
            float minSize, float maxSize, float minLife, float maxLife, float gravity, Color color, float growth)
        {
            var existing = parent.Find(partName);
            var particles = existing != null
                ? existing.GetComponent<ParticleSystem>()
                : CreateBurst(parent, partName, count, gravity, growth);
            particles.Play();
            for (int i = 0; i < count; i++)
            {
                var direction = (Random.insideUnitSphere + upwardBias).normalized;
                var particle = new ParticleSystem.EmitParams
                {
                    velocity = direction * Random.Range(minSpeed, maxSpeed),
                    startSize = Random.Range(minSize, maxSize),
                    startLifetime = Random.Range(minLife, maxLife),
                    startColor = color
                };
                particles.Emit(particle, 1);
            }
        }

        private ParticleSystem CreateBurst(Transform parent, string partName, int count, float gravity, float growth)
        {
            var obj = new GameObject(partName);
            obj.SetActive(false);
            obj.transform.SetParent(parent, false);
            var particles = obj.AddComponent<ParticleSystem>();
            var main = particles.main;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = count;
            main.startSpeed = 0;
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;

            var colorByLife = particles.colorOverLifetime;
            colorByLife.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.86f, .35f), new GradientAlphaKey(0f, 1f) });
            colorByLife.color = fade;

            var sizeByLife = particles.sizeOverLifetime;
            sizeByLife.enabled = true;
            sizeByLife.size = new ParticleSystem.MinMaxCurve(1f,
                AnimationCurve.Linear(0f, growth > 1f ? .4f : 1f, 1f, growth));

            var renderer = obj.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = GetParticleMaterial();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            obj.SetActive(true);
            return particles;
        }

        private Material GetParticleMaterial()
        {
            if (particleMaterial != null) return particleMaterial;
            const int resolution = 32;
            particleTexture = new Texture2D(resolution, resolution, TextureFormat.RGBA32, false)
                { name = "Soft explosion particle", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[resolution * resolution];
            for (int y = 0; y < resolution; y++)
            for (int x = 0; x < resolution; x++)
            {
                var uv = new Vector2((x + .5f) / resolution, (y + .5f) / resolution) * 2f - Vector2.one;
                float alpha = 1f - Mathf.SmoothStep(.12f, 1f, uv.magnitude);
                pixels[x + y * resolution] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
            particleTexture.SetPixels32(pixels);
            particleTexture.Apply(false, true);
            particleMaterial = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"))
                { name = "Battle explosion particles", mainTexture = particleTexture, renderQueue = (int)RenderQueue.Transparent };
            particleMaterial.SetFloat("_Surface", 1f);
            particleMaterial.SetFloat("_SrcBlend", (int)BlendMode.SrcAlpha);
            particleMaterial.SetFloat("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            particleMaterial.SetFloat("_SrcBlendAlpha", (int)BlendMode.One);
            particleMaterial.SetFloat("_DstBlendAlpha", (int)BlendMode.OneMinusSrcAlpha);
            particleMaterial.SetFloat("_ZWrite", 0f);
            particleMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            return particleMaterial;
        }

        private void OnDestroy()
        {
            Destroy(particleMaterial);
            Destroy(particleTexture);
        }
    }
}
