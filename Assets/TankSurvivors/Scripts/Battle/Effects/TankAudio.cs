using UnityEngine;

namespace TankSurvivors
{
    /// <summary>
    /// Uses imported audio where available and shares synthesized fallback clips across stages.
    /// One-shots are 2D and attenuated by distance from the listener's tank, which reads clearly from the chase camera.
    /// Also runs the engine loop (pitch follows speed) and a looping background track.
    /// </summary>
    internal sealed class TankAudio : MonoBehaviour
    {
        internal enum Sound
        {
            Cannon, EnemyCannon, Explosion, Impact, Clank, Hurt, BombHurt, Coin, Heal, LevelUp, Warning, Click, Purchase,
            BossHorn, Engine, Music, DangerMusic, BossMusic, VictoryMusic, ShieldBreak, Ricochet, DashImpact, Count
        }

        private const int Rate = 22050;
        private static AudioClip[] cache;
        private const int Voices = 8;
        // One-shots rotate over a few sources: pitch is per source, so jittering a single shared source would
        // re-pitch every sound still playing on it.
        private readonly AudioSource[] voices = new AudioSource[Voices];
        private int nextVoice;
        private AudioSource engine, music, helicopterLoop;
        private bool hasStageMusic, rotorLoadAttempted;
        private Transform listener;
        private float nextImpact, nextExplosion, nextDashImpact;

        private const string SfxKey = "TankSurvivors.SfxVolume", MusicKey = "TankSurvivors.MusicVolume";
        private static float? sfxVolume, musicVolume;

        internal static float SfxVolume
        {
            get => sfxVolume ??= PlayerPrefs.GetFloat(SfxKey, 1f);
            set { sfxVolume = Mathf.Clamp01(value); PlayerPrefs.SetFloat(SfxKey, sfxVolume.Value); }
        }

        internal static float MusicVolume
        {
            get => musicVolume ??= PlayerPrefs.GetFloat(MusicKey, 1f);
            set { musicVolume = Mathf.Clamp01(value); PlayerPrefs.SetFloat(MusicKey, musicVolume.Value); }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            cache = null;
            sfxVolume = musicVolume = null;
        }

        internal void Initialize(Transform follow, string musicResource)
        {
            listener = follow;
            for (int i = 0; i < Voices; i++)
            {
                voices[i] = gameObject.AddComponent<AudioSource>();
                voices[i].playOnAwake = false;
                voices[i].spatialBlend = 0f;
            }
            engine = Loop(Get(Sound.Engine), 0f);
            var track = string.IsNullOrEmpty(musicResource)
                ? null : Resources.Load<AudioClip>("TankAudio/" + musicResource);
            hasStageMusic = track != null;
            music = Loop(hasStageMusic ? track : Get(Sound.Music), .21f * MusicVolume);
        }

        internal void SetHelicopterLoop(Transform follow)
        {
            if (follow == null)
            {
                if (helicopterLoop != null && helicopterLoop.isPlaying) helicopterLoop.Stop();
                return;
            }
            if (helicopterLoop == null)
            {
                if (rotorLoadAttempted) return;
                rotorLoadAttempted = true;
                var clip = Resources.Load<AudioClip>("TankAudio/HelicopterLoop");
                if (clip == null) return;
                var audioObject = new GameObject("Helicopter Rotor Audio");
                audioObject.transform.SetParent(transform, false);
                helicopterLoop = audioObject.AddComponent<AudioSource>();
                helicopterLoop.clip = clip;
                helicopterLoop.loop = true;
                helicopterLoop.playOnAwake = false;
                helicopterLoop.spatialBlend = 1f;
                helicopterLoop.dopplerLevel = 0f;
                helicopterLoop.rolloffMode = AudioRolloffMode.Logarithmic;
                helicopterLoop.minDistance = 8f;
                helicopterLoop.maxDistance = 75f;
            }

            helicopterLoop.transform.position = follow.position;
            helicopterLoop.volume = .55f * SfxVolume;
            if (!helicopterLoop.isPlaying) helicopterLoop.Play();
        }

        private AudioSource Loop(AudioClip clip, float volume)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.spatialBlend = 0f;
            source.volume = volume;
            source.Play();
            return source;
        }

        internal void Play(Sound sound, float volume = 1f, float pitchJitter = .05f)
        {
            var voice = voices[nextVoice];
            if (!voice) return;
            nextVoice = (nextVoice + 1) % Voices;
            float pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            voice.pitch = sound == Sound.BombHurt ? pitch * .943874f : pitch;
            voice.PlayOneShot(Get(sound), volume * SfxVolume);
        }

        /// <summary>Plays a world sound, quieter with distance from the tank (silent beyond ~70 m).</summary>
        internal void PlayAt(Sound sound, Vector3 position, float volume = 1f)
        {
            if (!voices[0]) return;
            // Many simultaneous impacts/explosions would clip; keep a short gap between repeats.
            if (sound == Sound.Impact) { if (Time.time < nextImpact) return; nextImpact = Time.time + .04f; }
            if (sound == Sound.Explosion) { if (Time.time < nextExplosion) return; nextExplosion = Time.time + .06f; }
            // A single dash can resolve several contacts together. Play one crash for the group.
            if (sound == Sound.DashImpact)
            {
                if (Time.unscaledTime < nextDashImpact) return;
                nextDashImpact = Time.unscaledTime + .18f;
            }
            float distance = listener ? Vector3.Distance(listener.position, position) : 0f;
            float falloff = Mathf.Clamp01(1f - distance / 70f);
            if (falloff <= .02f) return;
            Play(sound, volume * falloff * falloff, sound == Sound.DashImpact ? 0f : .08f);
        }

        /// <summary>Engine loop: idles low, rises with speed. Silent while the tank is destroyed or the game paused.</summary>
        internal void SetEngine(float speedFraction, bool running)
        {
            if (!engine) return;
            float target = (running ? .12f + .16f * speedFraction : 0f) * SfxVolume;
            engine.volume = Mathf.MoveTowards(engine.volume, target, Time.unscaledDeltaTime * .8f);
            engine.pitch = Mathf.Lerp(.75f, 1.45f, speedFraction);
        }

        private Sound score = Sound.Music;

        internal void SetMusicIntensity(Sound target)
        {
            if (!music) return;
            if (hasStageMusic)
            {
                float baseVolume = target switch
                {
                    Sound.BossMusic => .24f,
                    Sound.DangerMusic => .23f,
                    Sound.VictoryMusic => .21f,
                    _ => .21f
                };
                float targetVolume = baseVolume * MusicVolume;
                music.volume = Mathf.MoveTowards(music.volume, targetVolume, Time.unscaledDeltaTime * .55f);
                return;
            }
            float volume=target==score?.21f*MusicVolume:0;
            music.volume=Mathf.MoveTowards(music.volume,volume,Time.unscaledDeltaTime*.55f);
            if(target!=score && music.volume<=.001f) {
                score=target;music.clip=Get(score);music.Play();
            }
        }

        internal static AudioClip Get(Sound sound)
        {
            cache ??= new AudioClip[(int)Sound.Count];
            int index = (int)sound;
            if (!cache[index])
            {
                var replacement = Resources.Load<AudioClip>("TankAudio/" + sound);
                cache[index] = replacement != null ? replacement : Build(sound);
            }
            return cache[index];
        }

        private static AudioClip Build(Sound sound)
        {
            if (sound == Sound.DashImpact) return Get(Sound.Clank);
            float seconds = sound switch
            {
                Sound.Cannon => .9f, Sound.EnemyCannon => .7f, Sound.Explosion => 1.4f, Sound.Impact => .35f,
                Sound.ShieldBreak => .28f, Sound.Ricochet => .32f, Sound.BombHurt => .8f, Sound.Clank => .3f, Sound.Hurt => .3f, Sound.Coin => .22f, Sound.Heal => .4f, Sound.LevelUp => .7f,
                Sound.Warning => .5f, Sound.Click => .06f, Sound.Purchase => .35f, Sound.BossHorn => 1.6f,
                Sound.Engine => 1f, Sound.DangerMusic or Sound.BossMusic or Sound.VictoryMusic => 8f, Sound.Music => 16f, _ => .2f
            };
            int length = Mathf.CeilToInt(seconds * Rate);
            var samples = new float[length];
            var random = new System.Random(911 + (int)sound);
            float low = 0f, low2 = 0f, phase = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)Rate;
                float noise = (float)random.NextDouble() * 2f - 1f;
                low = Mathf.Lerp(low, noise, .12f);
                low2 = Mathf.Lerp(low2, noise, .03f);
                float v;
                switch (sound)
                {
                    case Sound.Cannon:
                        // Sharp crack, a deep body thump and a rolling low tail.
                        v = noise * Mathf.Exp(-t * 55f) * .9f + Mathf.Sin(Tau * 48f * t) * Mathf.Exp(-t * 7f) * .9f
                            + low2 * 3.2f * Mathf.Exp(-t * 3.2f);
                        break;
                    case Sound.EnemyCannon:
                        v = noise * Mathf.Exp(-t * 70f) * .6f + Mathf.Sin(Tau * 70f * t) * Mathf.Exp(-t * 10f) * .6f
                            + low * 1.2f * Mathf.Exp(-t * 6f);
                        break;
                    case Sound.Explosion:
                        v = low2 * 4f * Mathf.Exp(-t * 2.4f) + Mathf.Sin(Tau * 38f * t) * Mathf.Exp(-t * 5f) * .8f
                            + noise * Mathf.Exp(-t * 30f) * .5f;
                        break;
                    case Sound.Impact:
                        v = noise * Mathf.Exp(-t * 28f) * .8f + Mathf.Sin(Tau * 120f * t) * Mathf.Exp(-t * 18f) * .4f;
                        break;
                    case Sound.Clank:
                        v = (Mathf.Sin(Tau * 410f * t) + Mathf.Sin(Tau * 663f * t) * .7f) * Mathf.Exp(-t * 16f) * .35f
                            + noise * Mathf.Exp(-t * 60f) * .5f;
                        break;
                    case Sound.ShieldBreak:
                        phase += Mathf.Lerp(1320f, 360f, t / seconds) / Rate;
                        v = (.42f * Mathf.Sin(Tau * phase) + .17f * Mathf.Sin(Tau * 1.61f * phase)) * Mathf.Exp(-t * 14f)
                            + .38f * noise * Mathf.Exp(-t * 65f);
                        break;
                    case Sound.BombHurt:
                    case Sound.Hurt:
                        v = (Mathf.Sin(Tau * 95f * t) * .7f + low * 1.2f) * Mathf.Exp(-t * 11f)
                            + Mathf.Sin(Tau * 520f * t) * Mathf.Exp(-t * 25f) * .25f;
                        break;
                    case Sound.Coin:
                        v = Mathf.Sin(Tau * (t < .07f ? 1320f : 1760f) * t) * Mathf.Exp(-t * 14f) * .35f;
                        break;
                    case Sound.Heal:
                        phase += Mathf.Lerp(520f, 1040f, t / seconds) / Rate;
                        v = Mathf.Sin(Tau * phase) * Mathf.Sin(Mathf.PI * t / seconds) * .3f;
                        break;
                    case Sound.LevelUp:
                        v = Note(t, 0f, 523.25f) + Note(t, .11f, 659.25f) + Note(t, .22f, 783.99f) + Note(t, .33f, 1046.5f);
                        break;
                    case Sound.Warning:
                        v = Mathf.Sign(Mathf.Sin(Tau * 880f * t)) * .18f * ((t % .25f) < .15f ? 1f : 0f) * Mathf.Exp(-t * 1.5f);
                        break;
                    case Sound.Click:
                        v = Mathf.Sin(Tau * 1400f * t) * Mathf.Exp(-t * 70f) * .3f;
                        break;
                    case Sound.Purchase:
                        v = Note(t, 0f, 987.77f) + Note(t, .08f, 1318.5f);
                        break;
                    case Sound.BossHorn:
                        v = (Mathf.Sign(Mathf.Sin(Tau * 110f * t)) * .5f + Mathf.Sin(Tau * 165f * t) * .5f)
                            * .25f * Mathf.Clamp01(t / .1f) * Mathf.Clamp01((seconds - t) / .4f);
                        break;
                    case Sound.Engine:
                        // Loop: 1 s, every component an integer number of cycles so it repeats seamlessly.
                        v = Mathf.Sin(Tau * 32f * t) * .45f + Mathf.Sign(Mathf.Sin(Tau * 64f * t)) * .12f
                            + low * .6f * (.6f + .4f * Mathf.Sin(Tau * 8f * t));
                        break;
                    case Sound.DangerMusic: v=Music(t*1.5f,noise)*.8f+.14f*Mathf.Sin(t*345.575f)*Mathf.Exp(-Mathf.Repeat(t,.5f)*12);break;
                    case Sound.BossMusic: v=Music(t*2,noise)*.85f+.21f*Mathf.Sin(t*259.181f)*Mathf.Exp(-Mathf.Repeat(t,.25f)*15);break;
                    case Sound.VictoryMusic: v=Music(t*.75f,noise)*.55f+.14f*Mathf.Sin(t*6.283185f*(Mathf.Repeat(t,2)<1?330:440))*Mathf.Exp(-Mathf.Repeat(t,.5f)*5);break;
                    case Sound.Music:
                        v = Music(t, noise);
                        break;
                    default:
                        v = 0f;
                        break;
                }
                samples[i] = Mathf.Clamp(v, -1f, 1f);
            }
            var clip = AudioClip.Create("Tank " + sound, length, 1, Rate, false);
            clip.hideFlags = HideFlags.HideAndDontSave;
            clip.SetData(samples, 0);
            return clip;
        }

        private const float Tau = Mathf.PI * 2f;

        private static float Note(float t, float start, float frequency)
        {
            float local = t - start;
            if (local < 0f) return 0f;
            return Mathf.Sin(Tau * frequency * local) * Mathf.Exp(-local * 9f) * .22f;
        }

        /// <summary>16 s march loop at 120 BPM: kick, snare on 2 and 4, and a bass line in D minor.</summary>
        private static float Music(float t, float noise)
        {
            const float beat = .5f;
            float inBeat = t % beat;
            int beatIndex = Mathf.FloorToInt(t / beat);
            float kick = Mathf.Sin(Tau * Mathf.Lerp(85f, 45f, Mathf.Clamp01(inBeat * 10f)) * inBeat) * Mathf.Exp(-inBeat * 12f) * .5f;
            float snare = beatIndex % 2 == 1 ? noise * Mathf.Exp(-inBeat * 22f) * .22f : 0f;
            float inEighth = t % (beat * .5f);
            int bar = Mathf.FloorToInt(t / (beat * 4f)) % 4;
            float root = bar switch { 0 => 73.42f, 1 => 58.27f, 2 => 65.41f, _ => 55f };
            float bass = Mathf.Sign(Mathf.Sin(Tau * root * t)) * .09f * Mathf.Exp(-inEighth * 7f);
            float pad = (Mathf.Sin(Tau * root * 2f * t) + Mathf.Sin(Tau * root * 3f * t) * .5f) * .035f;
            return kick + snare + bass + pad;
        }
    }
}
