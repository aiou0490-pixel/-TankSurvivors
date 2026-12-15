using System.Collections.Generic;
using UnityEngine;

namespace TankSurvivors
{
    /// <summary>Shared IMGUI helpers for the battle overlays: solid fills and the flat War Thunder-style button.</summary>
    internal static class TankGui
    {
        private const string LanguageKey = "TankSurvivors.Korean";
        private static int language = -1;
        private static Font korean;
        internal static bool Ko
        {
            get
            {
                if (language < 0) language = PlayerPrefs.GetInt(LanguageKey, 1);
                return language == 1;
            }
        }
        internal static void ToggleLanguage()
        {
            language = Ko ? 0 : 1;
            PlayerPrefs.SetInt(LanguageKey, language);
            PlayerPrefs.Save();
        }
        internal static Font UiFont
        {
            get
            {
                if (!korean) korean = Font.CreateDynamicFontFromOSFont(
                    new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR", "Arial" }, 18);
                return korean;
            }
        }

        private static readonly Dictionary<Color, Texture2D> solids = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => solids.Clear();

        internal static void Fill(Rect bounds, Color color) => DrawTinted(bounds, Texture2D.whiteTexture, color);

        internal static void DrawTinted(Rect bounds, Texture texture, Color color)
        {
            if (color.a <= 0f || bounds.width <= 0f || bounds.height <= 0f) return;
            GUI.DrawTexture(bounds, texture, ScaleMode.StretchToFill, true, 1f, color, 0f, 0f);
        }

        /// <summary>1x1 texture of a colour, created once per colour.</summary>
        internal static Texture2D Solid(Color color)
        {
            if (solids.TryGetValue(color, out var texture) && texture != null) return texture;
            texture = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            texture.SetPixel(0, 0, color);
            texture.Apply(false, true);
            solids[color] = texture;
            return texture;
        }

        /// <summary>Flat dark button (lighter on hover, amber when pressed).</summary>
        internal static GUIStyle FlatButton(int fontSize)
        {
            var style = new GUIStyle(GUI.skin.button) { font = TankGui.UiFont,  fontSize = fontSize, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            style.normal.background = Solid(new Color(.12f, .14f, .14f, .92f));
            style.hover.background = Solid(new Color(.24f, .27f, .26f, .95f));
            style.active.background = Solid(new Color(.36f, .3f, .16f, .95f));
            style.normal.textColor = style.hover.textColor = style.active.textColor = new Color(.95f, .96f, .95f);
            style.onNormal = style.normal;
            style.border = new RectOffset(0, 0, 0, 0);
            return style;
        }
    }
}
