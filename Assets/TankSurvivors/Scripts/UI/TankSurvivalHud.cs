using UnityEngine;
using static TankSurvivors.TankGui;

namespace TankSurvivors
{
    internal static class TankSurvivalHud
    {
        private static GUIStyle text, hint;
        private static readonly Color PanelColor = new Color(.035f, .065f, .085f, .96f);
        private static readonly Color AccentColor = new Color(.35f, .91f, .78f);
        private static readonly Color TextColor = new Color(.88f, .94f, .96f);

        internal static void DrawTraining(string lesson, string instruction, int hits, Vector3 reticle, float reload,
            Vector3 guide, float reloadFlash, float skillFlash, string skillName)
        {
            InitializeStyles();
            var previous = GUI.matrix;
            float scale = HudScale;
            float width = Screen.width / scale;
            float height = Screen.height / scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));

            float panelWidth = Mathf.Min(520f, width - 166f);
            float instructionHeight = Mathf.Max(32f, hint.CalcHeight(new GUIContent(instruction), panelWidth - 28f));
            var panel = new Rect(16f, 16f, panelWidth, 40f + instructionHeight);
            Fill(panel, PanelColor);
            Fill(new Rect(panel.x, panel.y, 3f, panel.height), AccentColor);
            GUI.Label(new Rect(29f, 21f, 352f, 27f), lesson, text);
            GUI.Label(new Rect(29f, 48f, panelWidth - 28f, instructionHeight), instruction, hint);
            Fill(new Rect(width - 132f, 16f, 116f, 37f), PanelColor);
            GUI.Label(new Rect(width - 120f, 22f, 100f, 24f), (TankGui.Ko ? $"명중  {hits}" : $"HITS  {hits}"), text);

            string controls = TankTrainingRange.ControlGuide;
            float controlHeight = Mathf.Max(20f, hint.CalcHeight(new GUIContent(controls), width - 56f));
            Fill(new Rect(16f, height - controlHeight - 24f, width - 32f, controlHeight + 8f), PanelColor);
            GUI.Label(new Rect(28f, height - controlHeight - 20f, width - 56f, controlHeight), controls, hint);

            if (guide.z > 0f && guide.x > .07f && guide.x < .93f && guide.y > .13f && guide.y < .75f)
            {
                float x = guide.x * width;
                float y = (1f - guide.y) * height;
                Fill(new Rect(x - 3f, y - 3f, 7f, 7f), PanelColor);
                Fill(new Rect(x - 2f, y - 2f, 5f, 5f), AccentColor);
                Fill(new Rect(x, y + 4f, 1f, 12f), AccentColor);
            }
            if (skillFlash > 0f)
            {
                var previousColor = GUI.color;
                float alpha = Mathf.Clamp01(skillFlash * 2.5f);
                Fill(new Rect(width - 132f, 57f, 116f, 30f), new Color(.035f, .065f, .085f, .96f * alpha));
                Fill(new Rect(width - 132f, 57f, 3f, 30f), new Color(.35f, .91f, .78f, alpha));
                GUI.color = new Color(1f, 1f, 1f, alpha);
                GUI.Label(new Rect(width - 121f, 62f, 101f, 22f), skillName + (Ko ? " 준비" : " READY"), hint);
                GUI.color = previousColor;
            }
            DrawReticle(reticle, reload, width, height, reloadFlash);
            GUI.matrix = previous;
        }

        private static GUIStyle drillButton;
        internal static int DrawTrainingChoices(bool confirm)
        {
            drillButton ??= TankGui.FlatButton(14);
            var previous = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(HudScale, HudScale, 1f));
            int choice = 0;
            string first = confirm ? (TankGui.Ko ? "[3] 취소" : "[3] Cancel") : (TankGui.Ko ? "[1] 30초 실전 코스" : "[1] 30-second field drill");
            string deploy = confirm ? (TankGui.Ko ? "[2] 체크포인트 교체 · 출격" : "[2] Replace save and deploy")
                : (TankGui.Ko ? "[2] 이 전차로 캠페인 출격" : "[2] Deploy in this tank");
            if (GUI.Button(new Rect(16f, 112f, 200f, 38f), first, drillButton)) choice = confirm ? 3 : 1;
            if (GUI.Button(new Rect(224f, 112f, 240f, 38f), deploy, drillButton)) choice = 2;
            GUI.matrix = previous;
            return choice;
        }

        private static float HudScale => Mathf.Min(Screen.width / 960f, Screen.height / 540f);

        private static void DrawReticle(Vector3 point, float reload, float width, float height, float flash)
        {
            if (point.z <= 0f || point.x <= .025f || point.x >= .975f || point.y <= .035f || point.y >= .965f)
                return;

            float x = width * point.x;
            float y = height * (1f - point.y);
            var color = reload >= 1f ? Color.white : new Color(1f, .73f, .44f);
            Fill(new Rect(x - 12, y - 1, 25, 3), PanelColor);
            Fill(new Rect(x - 1, y - 12, 3, 25), PanelColor);
            Fill(new Rect(x - 10, y, 21, 1), color);
            Fill(new Rect(x, y - 10, 1, 21), color);
            if (flash > 0f)
            {
                var glow = new Color(.55f, 1f, .87f, flash);
                Fill(new Rect(x - 14f, y - 1f, 29f, 3f), glow);
                Fill(new Rect(x - 1f, y - 14f, 3f, 29f), glow);
            }
            if (reload < 1f) Bar(new Rect(x - 12, y + 17, 25, 3), reload, color);
        }

        private static void InitializeStyles()
        {
            if (text != null) return;
            text = new GUIStyle(GUI.skin.label) { font = TankGui.UiFont,  fontSize = 17, fontStyle = FontStyle.Bold, normal = { textColor = TextColor } };
            hint = new GUIStyle(GUI.skin.label) { font = TankGui.UiFont,  fontSize = 13, wordWrap = true, normal = { textColor = TextColor } };
        }

        private static void Bar(Rect bounds, float fraction, Color color)
        {
            Fill(bounds, new Color(.15f, .21f, .24f));
            bounds.width *= Mathf.Clamp01(fraction);
            Fill(bounds, color);
        }

    }
}
