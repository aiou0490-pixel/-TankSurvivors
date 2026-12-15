using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TankSurvivors
{
    internal static class TankCampaign
    {
        internal const string MenuScene = "TankMainMenu";
        internal const int StageCount = 3;
        internal const string WinterScene = "WinterOutpost";
        internal const string PlainsScene = "PlainsRelay";
        internal const string RailScene = "UrbanRailDistrict";
        internal const string AirbaseScene = "MilitaryAirbase";
        internal const string DowntownScene = "DowntownSiege";
        internal const string RefineryScene = "OilRefinery";

        /// <summary>Candidate maps per campaign stage; each stage picks one (routes offer two different ones).</summary>
        private static readonly string[][] DefaultPools =
        {
            new[] { "DesertOutpost", WinterScene, PlainsScene },
            new[] { "UrbanCrossroads", RailScene, AirbaseScene },
            new[] { "FreightTerminal", DowntownScene, RefineryScene }
        };
        private static string[][] pools = Copy(DefaultPools);

        private static string[][] Copy(string[][] source)
        {
            var copy = new string[source.Length][];
            for (int i = 0; i < source.Length; i++) copy[i] = (string[])source[i].Clone();
            return copy;
        }

        internal struct Stats
        {
            internal int Health, Kills, Gold, Level, Experience, Goal, UpgradeChoices, Damage;
            internal float Speed, FireInterval;
            internal int MaxHealthBonus, Multishot, Pierce;
            internal float Splash, Magnet, Ram;
            internal int Route, Evolutions, Volatile, Regen, Ricochet;
            /// <summary>Operation to restore when resuming a save; -1 rolls a new one.</summary>
            internal int Operation, StageSeed;
            internal long Owned, Banned;
            internal int Skill, BanCount, Flags;
            internal string FirstMap, SecondMap;
            internal int SecondRoute;
            internal bool LegacyJourney;
        }

        private static Stats? carriedStats;
        private static string destination;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            pools = Copy(DefaultPools);
            ClearProgress();
        }

        internal static void ClearProgress()
        {
            carriedStats = null;
            destination = null;
        }

        /// <summary>The menu can rename the first map of each stage (serialized scene names).</summary>
        internal static void Configure(string desert, string city, string terminal)
        {
            pools[0][0] = desert;
            pools[1][0] = city;
            pools[2][0] = terminal;
        }

        internal static int IndexOf(string scene)
        {
            for (int stage = 0; stage < pools.Length; stage++)
                if (Array.IndexOf(pools[stage], scene) >= 0) return stage;
            return -1;
        }

        internal static string Label(int stage, string scene) => scene switch
        {
            WinterScene => (TankGui.Ko ? "설원 전초기지" : "Winter Outpost"),
            PlainsScene => (TankGui.Ko ? "평원 중계소" : "Plains Relay"),
            RailScene => (TankGui.Ko ? "철도 지구" : "Rail District"),
            AirbaseScene => (TankGui.Ko ? "군사 공항" : "Military Airbase"),
            DowntownScene => (TankGui.Ko ? "도심 공방전" : "Downtown Siege"),
            RefineryScene => (TankGui.Ko ? "정유 시설" : "Oil Refinery"),
            _ => stage == 1 ? (TankGui.Ko ? "도심 교차로" : "Urban Crossroads") : Label(stage)
        };

        internal static string StageNumber(int stage, string scene)
        {
            if (stage < 0 || stage >= pools.Length) return string.Empty;
            int variant = Array.IndexOf(pools[stage], scene);
            return $"{stage + 1}-{Mathf.Max(0, variant) + 1}";
        }

        internal static string Label(int stage) => stage switch
        {
            0 => (TankGui.Ko ? "사막 전초기지" : "Desert Outpost"),
            1 => (TankGui.Ko ? "도심 전투" : "City Battle"),
            2 => (TankGui.Ko ? "폐쇄 항구" : "Closed Harbor"),
            _ => string.Empty
        };

        private static bool Playable(string scene) => !string.IsNullOrEmpty(scene) && Application.CanStreamedLevelBeLoaded(scene);

        /// <summary>A random playable map for the stage, avoiding 'exclude' when there is an alternative.</summary>
        internal static string RandomScene(int stage, string exclude = null)
        {
            var pool = pools[Mathf.Clamp(stage, 0, pools.Length - 1)];
            int start = UnityEngine.Random.Range(0, pool.Length);
            string fallback = null;
            for (int i = 0; i < pool.Length; i++)
            {
                string scene = pool[(start + i) % pool.Length];
                if (!Playable(scene)) continue;
                if (scene != exclude) return scene;
                fallback = scene;
            }
            return fallback ?? pool[0];
        }

        private static string ChooseScene(int stage, bool? variant)
        {
            if (!variant.HasValue) return RandomScene(stage);
            var pool = pools[Mathf.Clamp(stage, 0, pools.Length - 1)];
            string chosen = pool[Mathf.Min(variant.Value ? 1 : 0, pool.Length - 1)];
            return Playable(chosen) ? chosen : RandomScene(stage);
        }

        internal static void Start(int stage, bool? variant = null)
        {
            ClearProgress();
            SceneManager.LoadScene(ChooseScene(stage, variant));
        }

        /// <summary>Continue from a checkpoint: load the saved stage with the saved upgrades.</summary>
        internal static void Resume(string scene, Stats stats)
        {
            destination = scene;
            carriedStats = stats;
            SceneManager.LoadScene(scene);
        }

        internal static void Advance(int stage, Stats stats, string scene = null)
        {
            destination = Playable(scene) ? scene : RandomScene(stage);
            carriedStats = stats;
            SceneManager.LoadScene(destination);
        }

        internal static Stats? TakeProgress(string scene)
        {
            Stats? stats = destination == scene ? carriedStats : null;
            ClearProgress();
            return stats;
        }
    }
}
