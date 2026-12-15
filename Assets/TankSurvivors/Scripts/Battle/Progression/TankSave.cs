using System.Globalization;
using UnityEngine;

namespace TankSurvivors
{
    /// <summary>
    /// Campaign checkpoint: written whenever a campaign stage starts, so "Continue" restarts that stage with
    /// the upgrades the player entered it with. Cleared when the campaign is completed.
    /// </summary>
    internal static class TankSave
    {
        private const string Key = "TankSurvivors.Save";

        // This flag belongs to the saved stage entry. It does not travel to the next stage.
        internal const int StageRewardPaid = 4;

        internal static bool MarkStageReward(string scene)
        {
            if (!TryRead(out var entry, out int loadout, out var stats) || entry != scene || (stats.Flags & StageRewardPaid) != 0)
                return false;
            stats.Flags |= StageRewardPaid;
            Write(entry, loadout, stats, false);
            return true;
        }

        internal static bool HasSave => PlayerPrefs.HasKey(Key) && TryRead(out _, out _, out _);

        private static string F(float value) => value.ToString(CultureInfo.InvariantCulture);
        private static float P(string value) => float.Parse(value, CultureInfo.InvariantCulture);

        internal static void Write(string scene, int loadout, TankCampaign.Stats s, bool flush = true)
        {
            string data = string.Join(";", scene, loadout, s.Health, s.Kills, s.Gold, s.Level, s.Experience, s.Goal,
                s.UpgradeChoices, s.Damage, F(s.Speed), F(s.FireInterval), s.MaxHealthBonus, s.Multishot, s.Pierce,
                F(s.Splash), F(s.Magnet), F(s.Ram), s.Route, s.Evolutions, s.Volatile, s.Regen, s.Ricochet, s.Operation, s.StageSeed, s.Owned, s.Banned, s.Skill, s.BanCount, s.Flags,
                s.FirstMap ?? "", s.SecondMap ?? "", s.SecondRoute, s.LegacyJourney ? 1 : 0);
            PlayerPrefs.SetString(Key, data);
            if (flush) PlayerPrefs.Save();
        }

        internal static bool TryRead(out string scene, out int loadout, out TankCampaign.Stats s)
        {
            scene = null;
            loadout = 0;
            s = default;
            var parts = PlayerPrefs.GetString(Key, "").Split(';');
            if (parts.Length < 23) return false;
            try
            {
                scene = parts[0];
                loadout = int.Parse(parts[1]);
                s = new TankCampaign.Stats
                {
                    Health = int.Parse(parts[2]), Kills = int.Parse(parts[3]), Gold = int.Parse(parts[4]),
                    Level = int.Parse(parts[5]), Experience = int.Parse(parts[6]), Goal = int.Parse(parts[7]),
                    UpgradeChoices = int.Parse(parts[8]), Damage = int.Parse(parts[9]), Speed = P(parts[10]),
                    FireInterval = P(parts[11]), MaxHealthBonus = int.Parse(parts[12]), Multishot = int.Parse(parts[13]),
                    Pierce = int.Parse(parts[14]), Splash = P(parts[15]), Magnet = P(parts[16]), Ram = P(parts[17]),
                    Route = int.Parse(parts[18]), Evolutions = int.Parse(parts[19]), Volatile = int.Parse(parts[20]),
                    Regen = int.Parse(parts[21]), Ricochet = int.Parse(parts[22]),
                    Operation = parts.Length > 23 ? int.Parse(parts[23]) : -1,
                    StageSeed = parts.Length > 24 ? int.Parse(parts[24]) : 0,
                    Owned = parts.Length >= 30 ? long.Parse(parts[25]) : 0,
                    Banned = parts.Length >= 30 ? long.Parse(parts[26]) : 0,
                    Skill = parts.Length >= 30 ? Mathf.Clamp(int.Parse(parts[27]),0,2) : 0,
                    BanCount = parts.Length >= 30 ? Mathf.Clamp(int.Parse(parts[28]),0,3) : 0,
                    Flags = parts.Length >= 30 ? int.Parse(parts[29]) : 0,
                    FirstMap = parts.Length >= 34 && TankCampaign.IndexOf(parts[30]) == 0 ? parts[30] : null,
                    SecondMap = parts.Length >= 34 && TankCampaign.IndexOf(parts[31]) == 1 ? parts[31] : null,
                    SecondRoute = parts.Length >= 34 && int.TryParse(parts[32], out int route) && route >= 0 && route <= 2 ? route : 0,
                    LegacyJourney = parts.Length >= 34 ? parts[33] == "1" : TankCampaign.IndexOf(scene) > 0
                };
                return TankCampaign.IndexOf(scene) >= 0 && (uint)loadout < TankLoadout.Options.Length
                    && s.Operation >= -1 && s.Operation < TankSurvivalGame.OperationCount
                    && s.Health > 0 && s.Goal > 0 && s.Route >= 0 && s.Route <= 2
                    && s.Speed > 0f && float.IsFinite(s.Speed)
                    && s.FireInterval > 0f && float.IsFinite(s.FireInterval)
                    && float.IsFinite(s.Splash) && float.IsFinite(s.Magnet) && float.IsFinite(s.Ram)
                    && Application.CanStreamedLevelBeLoaded(scene);
            }
            catch (System.Exception ex) when (ex is System.FormatException || ex is System.OverflowException)
            {
                return false;
            }
        }

        internal static void Clear()
        {
            PlayerPrefs.DeleteKey(Key);
            PlayerPrefs.Save();
        }
    }
}
