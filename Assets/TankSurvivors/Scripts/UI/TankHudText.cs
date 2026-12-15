using System.Collections.Generic;

namespace TankSurvivors
{
    /// <summary>
    /// Allocation-free HUD strings. IMGUI redraws every frame, and formatting numbers there produced dozens of
    /// garbage strings per frame; these helpers only build a string when the value behind it changes.
    /// </summary>
    internal static class TankHudText
    {
        private const int CachedNumbers = 4096;
        private static readonly string[] numbers = new string[CachedNumbers];
        private static readonly Dictionary<int, string> meters = new();

        /// <summary>Cached decimal text for small non-negative integers.</summary>
        internal static string Num(int value)
        {
            if (value < 0 || value >= CachedNumbers) return value.ToString();
            return numbers[value] ??= value.ToString();
        }

        /// <summary>"42 m", cached per distance.</summary>
        internal static string Meters(int value)
        {
            if (!meters.TryGetValue(value, out var text))
            {
                text = value + " m";
                if (meters.Count < 1024) meters[value] = text;
            }
            return text;
        }

        /// <summary>m:ss.</summary>
        internal static string Clock(int seconds) => $"{seconds / 60}:{seconds % 60:00}";
    }

    /// <summary>A HUD line that is re-formatted only when its key changes: <c>if (label.Changed(k)) label.Text = ...</c>.</summary>
    internal sealed class HudLabel
    {
        private long key = long.MinValue;
        internal string Text = "";

        internal bool Changed(long value)
        {
            if (value == key) return false;
            key = value;
            return true;
        }

        /// <summary>Packs up to four small non-negative values into one key.</summary>
        internal static long Key(int a, int b = 0, int c = 0, int d = 0) =>
            ((long)(a & 0xFFFF) << 48) | ((long)(b & 0xFFFF) << 32) | ((long)(c & 0xFFFF) << 16) | (long)(d & 0xFFFF);
    }
}
