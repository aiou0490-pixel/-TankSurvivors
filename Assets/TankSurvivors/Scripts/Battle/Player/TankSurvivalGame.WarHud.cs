using System.Collections.Generic;
using UnityEngine;

namespace TankSurvivors
{
    /// <summary>
    /// War Thunder-style battle HUD: team-style status bar and objective markers, a green compass tape with gun and
    /// hull markers, a sweeping radar, a top-down damage model with gear/RPM/speed, an action bar, a rendered minimap
    /// with a grid, a kill feed, an event log, world markers and a circular gun reticle with a reload arc.
    /// Laid out on a 1920x1080 design canvas and scaled to the screen.
    /// </summary>
    public sealed partial class TankSurvivalGame
    {
        private static readonly Color WtGreen = new(.45f, .95f, .45f, .95f);
        private static readonly Color WtGreenDim = new(.45f, .95f, .45f, .35f);
        private static readonly Color WtWhite = new(.93f, .95f, .93f, 1f);
        private static readonly Color WtGrey = new(.75f, .78f, .76f, .9f);
        private static readonly Color WtCyan = new(.38f, .88f, .84f, 1f);
        private static readonly Color WtRed = new(.96f, .28f, .25f, 1f);
        private static readonly Color WtOrange = new(1f, .63f, .22f, 1f);
        private static readonly Color WtShade = new(0f, 0f, 0f, .42f);

        private static Texture2D ringTexture, discTexture;
        private static GUIStyle wtLabel, wtButton;
        private float hudScale, hudWidth;
        private readonly List<GUIContent> labelSlots = new(64);
        private int nextLabel;
        private readonly Dictionary<(int size, TextAnchor anchor, bool bold), GUIStyle> textStyles = new();
        private float lastStyleScale;
        private Matrix4x4 hudMatrix;
        private Texture2D dashColors;
        private readonly HudLabel dashSeconds = new(), comboLabel = new(), archiveLabel = new();

        private struct FeedEntry
        {
            internal string Line, Victim;
            internal float Time;
        }

        private readonly List<FeedEntry> killFeed = new();
        private readonly List<FeedEntry> eventLog = new();
        private float destroyedBannerUntil;
        private string destroyedBanner;
        private bool cueRelay;

        private RenderTexture mapTexture;
        private Camera mapCamera;

        // ---------------------------------------------------------------- feed
        private void PushKill(string victim)
        {
            killFeed.Add(new FeedEntry { Line = (TankGui.Ko ? $"{TankLoadout.Selected.Name} (나)  >  {victim}" : $"{TankLoadout.Selected.Name} (player)  >  {victim}"), Victim = victim, Time = Time.time });
            if (killFeed.Count > 6) killFeed.RemoveAt(0);
            destroyedBanner = victim;
            destroyedBannerUntil = Time.time + 1.6f;
        }

        private void PushEvent(string text)
        {
            eventLog.Add(new FeedEntry { Line = (TankGui.Ko ? $"{TankHudText.Clock(Mathf.FloorToInt(elapsed))} [아군] {text}" : $"{TankHudText.Clock(Mathf.FloorToInt(elapsed))} [Team] {text}"), Time = elapsed });
            if (eventLog.Count > 6) eventLog.RemoveAt(0);
        }

        private static string UnitName(Unit unit) => unit.DisplayName ??= unit.Boss switch
        {
            BossKind.Helicopter => L("암시장 헬기", "Black Market Helicopter"),
            BossKind.Pmc => L("카이저 PMC 크루세이더", "Kaiser PMC Crusader"),
            BossKind.Battleship => L("전함", "Battleship"),
            _ => unit.NavalSupport ? L("구축함", "Destroyer") : NiceName(unit)
        };

        /// <summary>"HelmetGangCrusaderEnemy" -> "Elite Helmet Gang Crusader" (role prefix, spaced words, no "Enemy").</summary>
        private static string NiceName(Unit unit)
        {
            string raw = unit.Body != null ? unit.Body.name.Replace("(Clone)", "").Replace("Enemy", "").Replace('_', ' ').Trim() : "Tank";
            var builder = new System.Text.StringBuilder(raw.Length + 8);
            for (int i = 0; i < raw.Length; i++)
            {
                if (i > 0 && char.IsUpper(raw[i]) && raw[i - 1] != ' ' && !char.IsUpper(raw[i - 1])) builder.Append(' ');
                builder.Append(raw[i]);
            }
            string prefix = unit.Role switch
            {
                EnemyRole.Elite => L("정예 ", "Elite "), EnemyRole.Artillery => L("포병 ", "Artillery "), EnemyRole.Raider => L("습격병 ", "Raider "), _ => ""
            };
            return TraitName(unit.Trait) + prefix + builder.ToString().Trim();
        }

        // ---------------------------------------------------------------- entry point
        private void PrepareHudLayout()
        {
            EnsureHudResources();
            nextLabel = 0;
            if (Event.current.type == EventType.Repaint) hudMatrix = GUI.matrix;
            hudScale = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
            if (health > 0 && !helpOpen) hudScale *= displayScale;
            if (lastStyleScale != hudScale)
            {
                lastStyleScale = hudScale;
                foreach (var pair in textStyles)
                    pair.Value.fontSize = Mathf.Max(8, Mathf.RoundToInt(pair.Key.size * hudScale));
            }
            hudWidth = Screen.width / hudScale;
        }

        private void DrawWarHud()
        {
            PrepareHudLayout();
            float height = Screen.height / hudScale;

            if (health <= 0)
            {
                if(crewDown && TankCrewLink.Connected){Text(0,height/2,hudWidth,50,L("지원 포수의 부활 대기","Waiting for crew revive"),30,WtCyan,TextAnchor.MiddleCenter);return;}
                DrawDestroyedScreen(height);
                return;
            }
            bool overlay = upgrades > 0 || stageCleared || FieldOpen;
            if (!overlay && Event.current.type == EventType.MouseDown && Event.current.button == 0
                && ShiftAutoAimButtonRect(height).Contains(Event.current.mousePosition))
            {
                ToggleShiftAutoAim();
                Event.current.Use();
                return;
            }
            // The live HUD has no controls: only the Repaint pass needs to draw it (OnGUI also runs for Layout/input events).
            if (Event.current.type != EventType.Repaint) return;
            DrawWorldMarkers();
            DrawStatusBar();
            if(TankEndgame.Special)Text(40,130,610,28,SpecialStatus(),18,WtCyan);
            DrawCompass();
            DrawRadar(new Vector2(205f, 330f), 118f);
            DrawMission(40f, 478f);
            DrawDamageModel(new Vector2(205f, 872f), 118f);
            DrawActionBar(height);
            DrawMinimap(hudWidth - 452f, height - 452f, 412f);
            DrawKillFeed(hudWidth - 40f, height - 500f);
            DrawAlerts();
            if (!overlay)
            {
                DrawShiftDashWidget(height);
                if (chain >= 2)
                {
                    if (comboLabel.Changed(chain)) comboLabel.Text = (TankGui.Ko ? "연속 격파 ×" : "COMBO ×") + TankHudText.Num(chain);
                    Text(hudWidth / 2 - 165, 181, 330, 26, comboLabel.Text, 20, WtGreen, TextAnchor.MiddleCenter, true);
                    Box(hudWidth/2-65,210,130*Mathf.Clamp01((chainEnd-elapsed)/5),3,WtGreen);
                }
                if (veteran != null && BannerBoss != veteran)
                {
                    Text(hudWidth/2-250,222,500,28,veteran.DisplayName,19,WtOrange,TextAnchor.MiddleCenter,true);
                    DrawVanguardHealth(252f);
                }
            }
            if (!overlay && Time.time < helpHintUntil)
            {
                float x = hudWidth * .5f + 156f;
                Box(x, height - 64f, 220f, 34f, WtShade);
                Text(x, height - 64f, 220f, 34f, L("[H] 조작법 · 일시정지", "[H] Controls & pause"),
                    17, WtWhite, TextAnchor.MiddleCenter, true);
            }
            if (!overlay) DrawIncomingShells();
            if (!overlay) DrawArchiveArrow(height);
            if (!overlay) DrawWtReticle();
            if (!overlay) { DrawOperationBanner(); DrawFieldStatus(); DrawRepairCue(); }
            if (!overlay && elapsed < recordNoticeUntil)
            {
                bool withBanner = BannerBoss != null || (stageIntro != null && elapsed < 5f);
                float noticeY = withBanner ? (veteran == null ? 228f : 367f) : 335f;
                if (archiveLabel.Changed(missionProgress))
                    archiveLabel.Text = L("기록 확보  ", "Archive recovered  ") + TankHudText.Num(missionProgress) + "/3";
                Text(hudWidth / 2f - 240f, noticeY, 480f, withBanner ? 27f : 42f, archiveLabel.Text,
                    withBanner ? 20 : 31, WtCyan, TextAnchor.MiddleCenter, true);
            }
            if (Time.time < destroyedBannerUntil && !overlay)
            {
                Text(hudWidth / 2f - 300f, 395f, 600f, 30f, L("목표 격파", "TARGET DESTROYED"), 22, WtWhite, TextAnchor.MiddleCenter, true);
                Text(hudWidth / 2f - 300f, 425f, 600f, 24f, destroyedBanner, 16, WtRed, TextAnchor.MiddleCenter);
            }
        }

        private void DrawVanguardHealth(float y)
        {
            float x = hudWidth * .5f - 125f;
            Box(x, y, 250f, 6f, Color.black);
            Box(x, y, 250f * veteran.Health / veteran.MaxHealth, 6f, WtOrange);
        }

        private void DrawRepairCue()
        {
            float age = elapsed - repairCueAt;
            if (repairAmount <= 0 || age >= 1.2f) return;
            float x = hudWidth * .5f - 310f;
            float y = 74f - (reducedMotion ? 0f : age * 10f);
            float alpha = Mathf.Clamp01((1.2f - age) * 2.4f);
            Color green = new Color(.46f, 1f, .58f, alpha);
            Box(x, y - 15f, 103f, 30f, new Color(.02f, .12f, .09f, .85f * alpha));
            float arm = reducedMotion ? 8f : Mathf.Lerp(11f, 8f, Mathf.SmoothStep(0f, 1f, age / .25f));
            Box(x + 16f - arm, y - 2f, arm * 2f, 4f, green);
            Box(x + 14f, y - arm, 4f, arm * 2f, green);
            Text(x + 27f, y - 15f, 70f, 30f, repairText, 16, green, TextAnchor.MiddleCenter, true);
        }

        private Rect ShiftAutoAimButtonRect(float height)
        {
            float gaugeHeight = 260f;
            float gaugeY = (height - gaugeHeight) * .5f;
            return R(hudWidth - 122f, gaugeY - 50f, 94f, 38f);
        }

        // Sample a portion of the same 48 colour steps at any charge level.
        private static Texture2D CreateDashColors()
        {
            const int steps = 48;
            var colors = new Texture2D(1, steps, TextureFormat.RGBA32, false)
            {
                name = "Dash gauge", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
            };
            for (int i = 0; i < steps; ++i)
                colors.SetPixel(0, i, Color.HSVToRGB(.84f * i / (steps - 1f), 1f, 1f));
            colors.Apply(false, true);
            return colors;
        }

        private void DrawShiftDashWidget(float height)
        {
            float gaugeWidth = 16f;
            float gaugeHeight = 260f;
            float gaugeX = hudWidth - 42f;
            float gaugeY = (height - gaugeHeight) * .5f;
            float recharge = shiftDashing ? 0f
                : Mathf.Clamp01(1f - (shiftReadyAt - elapsed) / Mathf.Max(.01f, shiftRechargeDuration));
            float buttonX = hudWidth - 122f;
            float buttonY = gaugeY - 50f;
            var buttonColor = shiftAutoAimEnabled ? WtOrange : WtGrey;

            Box(buttonX - 5f, buttonY - 4f, 104f, 46f, WtShade);
            Frame(buttonX, buttonY, 94f, 38f, shiftAutoAimEnabled ? WtOrange : WtWhite);
            Text(buttonX, buttonY + 2f, 94f, 16f, L("R  자동 조준", "R  AUTO AIM"), 11, buttonColor, TextAnchor.MiddleCenter, true);
            Text(buttonX, buttonY + 17f, 94f, 16f, shiftAutoAimEnabled ? L("켜짐", "ON") : L("꺼짐", "OFF"), 11, buttonColor, TextAnchor.MiddleCenter, true);

            Box(gaugeX - 5f, gaugeY - 5f, gaugeWidth + 10f, gaugeHeight + 10f, WtShade);
            Box(gaugeX + 2f, gaugeY + 2f, gaugeWidth - 4f, gaugeHeight - 4f, new Color(0f, 0f, 0f, .7f));
            float innerHeight = gaugeHeight - 4f;
            float filledHeight = innerHeight * recharge;
            if (recharge > 0f)
            {
                if (dashColors == null) dashColors = CreateDashColors();
                var saved = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, displayAlpha);
                GUI.DrawTextureWithTexCoords(R(gaugeX + 2f, gaugeY + gaugeHeight - 2f - filledHeight,
                    gaugeWidth - 4f, filledHeight), dashColors, new Rect(0f, 0f, 1f, recharge));
                GUI.color = saved;
            }
            Frame(gaugeX, gaugeY, gaugeWidth, gaugeHeight, Color.white);
            float remaining = Mathf.Max(0f, shiftReadyAt - elapsed);
            if (remaining > 0f && dashSeconds.Changed(Mathf.RoundToInt(remaining * 10f)))
                dashSeconds.Text = $"{remaining:0.0}s";
            Text(hudWidth - 112f, gaugeY + gaugeHeight + 8f, 88f, 20f,
                shiftDashing ? L("돌진", "DASH") : remaining <= 0f ? L("준비", "READY") : dashSeconds.Text,
                12, WtWhite, TextAnchor.MiddleCenter, true);
        }

        // ---------------------------------------------------------------- top status bar + objective markers
        private void DrawStatusBar()
        {
            float cx = hudWidth / 2f, w = 420f, y = 34f;
            Box(cx - w / 2f - 8f, y - 4f, w + 16f, 16f, WtShade);
            float hp = Mathf.Clamp01(health / (float)MaxHealth);
            float threat = activeBoss != null ? Mathf.Clamp01(activeBoss.Health / Mathf.Max(1f, activeBoss.MaxHealth))
                : Mathf.Clamp01(enemies.Count / 12f);
            Box(cx - 4f - (w / 2f - 4f) * hp, y, (w / 2f - 4f) * hp, 8f, hp < .3f ? WtOrange : WtCyan);
            Box(cx + 4f, y, (w / 2f - 4f) * threat, 8f, WtRed);
            Text(cx - w / 2f - 70f, y - 6f, 60f, 20f, TankHudText.Num(health), 15, hp < .3f ? WtOrange : WtCyan, TextAnchor.MiddleRight, true);
            Text(cx + w / 2f + 10f, y - 6f, 90f, 20f, activeBoss != null ? L("보스", "BOSS") : TankHudText.Num(enemies.Count), 15, WtRed, TextAnchor.MiddleLeft, true);

            // Objective markers under the bar, like capture points.
            int markerCount = 0;
            if (relayObjective != null) objectiveMarkers[markerCount++] = ("A", relayObjective.Secured ? WtCyan : relayObjective.Contested ? WtOrange : WtGrey);
            if (SupplyStatus != null) objectiveMarkers[markerCount++] = ("S", WtGreen);
            OperationStatusMarkers(ref markerCount);
            if (activeBoss != null || BossCountdown >= 0f) objectiveMarkers[markerCount++] = ("B", activeBoss != null ? WtRed : WtGrey);
            float mx = cx - (markerCount - 1) * 14f;
            for (int i = 0; i < markerCount; i++)
            {
                Diamond(new Vector2(mx, y + 26f), 9f, objectiveMarkers[i].color, objectiveMarkers[i].label);
                mx += 28f;
            }
            Text(cx - 300f, y + 40f, 600f, 22f, Objective(), 14, WtWhite, TextAnchor.MiddleCenter);
        }

        private readonly (string label, Color color)[] objectiveMarkers = new (string, Color)[4];
        private readonly HudLabel objectiveLabel = new();
        private int objectiveFrame = -1;

        /// <summary>Everything the objective line depends on, so it is only re-formatted when one of them changes.</summary>
        private long ObjectiveKey()
        {
            if (CanCallRelayBoss)
                return HudLabel.Key(41, relayObjective.Contains(tank.position) ? 1 : 0, TankBindings.Version, TankGui.Ko ? 1 : 0);
            long operationKey = OperationObjectiveKey();
            if (operationKey != 0) return operationKey;
            if (relayObjective != null && !relayObjective.Secured)
                return HudLabel.Key(1, relayObjective.Contested ? 1 : 0,
                    relayObjective.Contains(tank.position) ? 1 + Mathf.RoundToInt(relayObjective.Progress * 100f) : 0,
                    Mathf.CeilToInt(relayObjective.DistanceTo(tank.position)));
            if (activeBoss != null) return HudLabel.Key(2, (int)bossPhase, (int)navalPhase, broadside ? 1 : 0);
            float countdown = BossCountdown;
            return countdown >= 0f ? HudLabel.Key(3, Mathf.CeilToInt(countdown)) : HudLabel.Key(4);
        }

        /// <summary>Objective line, formatted once per frame (it is shown in two places).</summary>
        private int objectiveSeconds = -2;
        private string Objective()
        {
            if (objectiveFrame != Time.frameCount)
            {
                objectiveFrame = Time.frameCount;
                bool locked = OperationBlocksBoss || (relayObjective != null && !relayObjective.Secured);
                int seconds = Mathf.CeilToInt(BossCountdown);
                bool changed = objectiveLabel.Changed(ObjectiveKey());
                if (changed || seconds != objectiveSeconds)
                {
                    objectiveSeconds = seconds;
                    string line = BuildObjective();
                    if (locked && !MissionPending) line += TankGui.Ko ? "  ·  점령 후 보스 해금" : "  /  Capture to unlock boss";
                    else if (seconds >= 0 && (operation == Operation.Defense || operation == Operation.AceHunt))
                        line += L("  ·  보스 ", "  /  Boss ") + TankHudText.Clock(seconds);
                    objectiveLabel.Text = line;
                }
            }
            return objectiveLabel.Text;
        }

        private string BuildObjective()
        {
            if (CanCallRelayBoss)
            {
                string action = relayObjective.Contains(tank.position)
                    ? $"[{TankBindings.KeyName(TankAction.MissionCommand)}] " + L("지금 보스 호출", "Call boss now")
                    : L("안테나에서 보스 조기 호출 가능", "Return to the antenna to call the boss");
                return action + L("  ·  자동 출현 ", "  ·  Auto arrival ") + TankHudText.Clock(Mathf.CeilToInt(BossCountdown));
            }
            var operationLine = OperationObjective();
            if (operationLine != null) return operationLine;
            if (relayObjective != null && !relayObjective.Secured)
                return relayObjective.Contested ? L("중계소 교전 중 · 구역 안의 적 제거", "RELAY CONTESTED - CLEAR THE ZONE")
                    : relayObjective.Contains(tank.position) ? (TankGui.Ko ? $"중계소 점령 중  {Mathf.RoundToInt(relayObjective.Progress * 100f)}%" : $"HOLDING RELAY  {Mathf.RoundToInt(relayObjective.Progress * 100f)}%")
                    : (TankGui.Ko ? $"중계소 점령  {Mathf.CeilToInt(relayObjective.DistanceTo(tank.position))} m" : $"CAPTURE THE RELAY  {Mathf.CeilToInt(relayObjective.DistanceTo(tank.position))} m");
            if (activeBoss != null) return BossStatus ?? L("보스 격파", "DESTROY THE BOSS");
            float countdown = BossCountdown;
            if (countdown >= 0f)
            {
                int s = Mathf.CeilToInt(countdown);
                return s > 0 ? (TankGui.Ko ? $"보스 등장까지 {s / 60}:{s % 60:00}" : $"HOLD OUT  -  BOSS IN {s / 60}:{s % 60:00}") : L("보스 접근 중", "BOSS INBOUND");
            }
            return L("적 전차 격파", "DESTROY ENEMY ARMOR");
        }

        // ---------------------------------------------------------------- compass tape
        private void DrawCompass()
        {
            float cx = hudWidth / 2f, y = 122f;
            float heading = arenaCamera.transform.eulerAngles.y;
            const float span = 36f, perDegree = 13f;
            int first = Mathf.FloorToInt((heading - span) / 5f) * 5;
            for (int deg = first; deg <= heading + span; deg += 5)
            {
                float offset = Mathf.DeltaAngle(heading, deg);
                float x = cx + offset * perDegree;
                float fade = Mathf.Clamp01(1.2f - Mathf.Abs(offset) / span);
                var color = new Color(WtGreen.r, WtGreen.g, WtGreen.b, WtGreen.a * fade);
                int label = ((deg % 360) + 360) % 360;
                if (label % 10 == 0)
                {
                    Text(x - 30f, y, 60f, 22f, label == 0 ? "N" : label == 90 ? "E" : label == 180 ? "S" : label == 270 ? "W" : TankHudText.Num(label),
                        16, color, TextAnchor.MiddleCenter, true);
                    Box(x - 1f, y + 24f, 2f, 12f, color);
                }
                else Box(x - 1f, y + 28f, 2f, 7f, color);
            }
            Chevron(new Vector2(cx, y + 44f), 6f, WtGreen, false);
            // Gun (filled) and hull (outline) bearings, as on a tank's sight.
            float gunYawWorld = Yaw(muzzle.forward), hullYaw = Yaw(tank.forward);
            float gunOffset = Mathf.Clamp(Mathf.DeltaAngle(heading, gunYawWorld), -span, span);
            float hullOffset = Mathf.Clamp(Mathf.DeltaAngle(heading, hullYaw), -span, span);
            Chevron(new Vector2(cx + gunOffset * perDegree, y + 70f), 13f, WtGreen, true);
            Chevron(new Vector2(cx + hullOffset * perDegree, y + 70f), 13f, WtGreenDim, false);
            // Objective bearings on the tape.
            if (relayObjective != null && (!relayObjective.Secured || CanCallRelayBoss)) TapeMarker(relayObjective.transform.position, heading, perDegree, span, "A", WtCyan);
            foreach (var drop in supplyDrops) TapeMarker(drop.Root.position, heading, perDegree, span, "S", WtGreen);
            OperationTapeMarkers(heading, perDegree, span);
            if (MissionMarked) TapeMarker(missionPoint,heading,perDegree,span,"M",MissionColor);
            if (eventObject != null) TapeMarker(eventObject.position,heading,perDegree,span,"E",WtOrange);
            if (shopOpen) TapeMarker(shopPoint,heading,perDegree,span,"$",WtGreen);
            if (activeBoss != null) TapeMarker(activeBoss.Body.position, heading, perDegree, span, "B", WtRed);
        }

        private void TapeMarker(Vector3 world, float heading, float perDegree, float span, string label, Color color)
        {
            float offset = Mathf.Clamp(Mathf.DeltaAngle(heading, Yaw(world - tank.position)), -span, span);
            Diamond(new Vector2(hudWidth / 2f + offset * perDegree, 108f), 7f, color, label);
        }

        private static float Yaw(Vector3 direction) => Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;

        // ---------------------------------------------------------------- radar
        private void DrawRadar(Vector2 c, float r)
        {
            Disc(c, r, new Color(0f, .08f, 0f, .25f));
            Ring(c, r, WtGreen);
            Ring(c, r * .66f, WtGreenDim);
            Ring(c, r * .33f, WtGreenDim);
            for (int i = 0; i < 12; i++)
            {
                float a = i * 30f * Mathf.Deg2Rad;
                Line(c, c + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * r, 1f, WtGreenDim);
            }
            float sweep = Time.time * 120f;
            for (int i = 0; i < 6; i++)
            {
                float a = (sweep - i * 4f) * Mathf.Deg2Rad;
                Line(c, c + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * r, 2f, new Color(WtGreen.r, WtGreen.g, WtGreen.b, .7f - i * .11f));
            }
            Text(c.x + r + 4f, c.y - 10f, 60f, 20f, "90°", 14, WtGreen);
            Text(c.x - r - 64f, c.y - 10f, 60f, 20f, "270°", 14, WtGreen, TextAnchor.UpperRight);
            Text(c.x - 40f, c.y - r - 24f, 80f, 20f, TankHudText.Meters((int)RadarRange), 13, WtGreen, TextAnchor.MiddleCenter);

            var view = Quaternion.Euler(0f, -arenaCamera.transform.eulerAngles.y, 0f);
            float radarScale = r / RadarRange;
            Vector3 origin = tank.position;
            foreach (var contact in hudContacts)
            {
                var rel = view * (contact.position - origin);
                var p = new Vector2(rel.x, -rel.z) * radarScale;
                if (p.sqrMagnitude > r * r) continue;
                if (contact.airborne) Box(c.x + p.x - 4f, c.y + p.y - 4f, 8f, 8f, WtRed);
                else Disc(c + p, contact.boss ? 6f : 3.5f, contact.color);
            }
            Chevron(c + new Vector2(0f, 6f), 8f, WtGreen, true);
        }

        // ---------------------------------------------------------------- mission text + event log
        private readonly HudLabel stageLabel = new(), tankLabel = new(), timeLabel = new(), killsLabel = new(),
            levelLabel = new(), goldLabel = new(), hpLabel = new(), gearLabel = new(), rpmLabel = new(), speedLabel = new(),
            skillLabel = new(), xpLabel = new(), spreadLabel = new(), splashLabel = new(), armorLabel = new(),
            magnetLabel = new(), ramLabel = new(), regenLabel = new();
        private void DrawMission(float x, float y)
        {
            Diamond(new Vector2(x + 7f, y + 10f), 6f, WtOrange, "");
            if (stageLabel.Changed(HudLabel.Key(campaignStage + 1, (int)route, (int)operation)))
                stageLabel.Text = (TankGui.Ko ? $"단계 {TankCampaign.StageNumber(campaignStage, gameObject.scene.name)}  {TankCampaign.Label(campaignStage, gameObject.scene.name)}{RouteTag}" : $"STAGE {TankCampaign.StageNumber(campaignStage, gameObject.scene.name)}  {TankCampaign.Label(campaignStage, gameObject.scene.name)}{RouteTag}")
                    + (campaignStage >= 1 ? "  /  " + OperationName(operation) : "");
            if (tankLabel.Changed(TankLoadout.Selection)) tankLabel.Text = $"1. {TankLoadout.Selected.Name}";
            int t = Mathf.FloorToInt(elapsed);
            if (timeLabel.Changed(t)) timeLabel.Text = $"{t / 60}m {t % 60:00}s";
            if (killsLabel.Changed(kills)) killsLabel.Text = (TankGui.Ko ? $"격파 {kills}" : $"{kills} kills");
            if (levelLabel.Changed(HudLabel.Key(level, xp, goal))) levelLabel.Text = (TankGui.Ko ? $"레벨 {level}   XP {xp}/{goal}" : $"Level {level}   XP {xp}/{goal}");
            if (goldLabel.Changed(gold)) goldLabel.Text = $"{gold} G";
            Text(x + 20f, y, 460f, 22f, stageLabel.Text, 16, WtWhite, TextAnchor.MiddleLeft, true);
            Text(x + 20f, y + 22f, 460f, 20f, Objective(), 14, WtGrey, TextAnchor.MiddleLeft);
            Text(x + 20f, y + 42f, 460f, 20f, timeLabel.Text, 14, WtGrey, TextAnchor.MiddleLeft);
            Text(x + 20f, y + 66f, 300f, 20f, tankLabel.Text, 14, WtCyan, TextAnchor.MiddleLeft);
            Text(x + 300f, y + 66f, 160f, 20f, killsLabel.Text, 14, WtWhite, TextAnchor.MiddleRight);
            Text(x + 20f, y + 86f, 300f, 20f, levelLabel.Text, 14, WtGrey, TextAnchor.MiddleLeft);
            Text(x + 300f, y + 86f, 160f, 20f, goldLabel.Text, 14, new Color(1f, .82f, .38f), TextAnchor.MiddleRight);

            float ly = y + 118f;
            Box(x, ly - 4f, 470f, eventLog.Count * 19f + 8f, eventLog.Count > 0 ? new Color(0f, 0f, 0f, .25f) : Color.clear);
            foreach (var entry in eventLog)
            {
                Text(x + 6f, ly, 460f, 19f, entry.Line, 13, WtGreen, TextAnchor.MiddleLeft);
                ly += 19f;
            }
        }

        // ---------------------------------------------------------------- damage model + drive readout
        private void DrawDamageModel(Vector2 c, float r)
        {
            Disc(c, r, new Color(0f, 0f, 0f, .35f));
            Ring(c, r, new Color(1f, 1f, 1f, .18f));
            Text(c.x - 50f, c.y - r + 10f, 100f, 20f, "STAB", 15, WtWhite, TextAnchor.MiddleCenter);
            float hp = Mathf.Clamp01(health / (float)MaxHealth);
            var tint = hp > .6f ? new Color(.85f, .88f, .86f, .9f) : hp > .3f ? WtOrange : WtRed;
            float camYaw = arenaCamera.transform.eulerAngles.y;
            float hullRel = Mathf.DeltaAngle(camYaw, Yaw(tank.forward));
            float gunRel = Mathf.DeltaAngle(camYaw, Yaw(muzzle.forward));
            RotatedBox(c, 66f, 118f, hullRel, new Color(tint.r, tint.g, tint.b, .35f));
            RotatedBox(c + Rotate(new Vector2(-38f, 0f), hullRel), 14f, 124f, hullRel, tint);
            RotatedBox(c + Rotate(new Vector2(38f, 0f), hullRel), 14f, 124f, hullRel, tint);
            RotatedBox(c, 44f, 44f, gunRel, tint);
            Line(c, c + Rotate(new Vector2(0f, -78f), gunRel), 5f, tint);
            if (hpLabel.Changed(health)) hpLabel.Text = (TankGui.Ko ? $"체력 {health}" : $"HP {health}");
            Text(c.x - r + 4f, c.y + r - 54f, 80f, 22f, hpLabel.Text, 15, tint, TextAnchor.MiddleLeft, true);

            float fraction = Mathf.Clamp01(Mathf.Abs(driveSpeed) / Mathf.Max(1f, speed));
            int gear = driveSpeed > .3f ? 1 + Mathf.Min(2, Mathf.FloorToInt(fraction * 3f)) : driveSpeed < -.3f ? -1 : 0;
            int rpm = Mathf.RoundToInt(Mathf.Lerp(600f, 2600f, fraction) / 10f) * 10;
            int kmh = Mathf.RoundToInt(Mathf.Abs(driveSpeed) * 3.6f);
            if (gearLabel.Changed(gear + 1)) gearLabel.Text = gear > 0 ? (TankGui.Ko ? $"기어 {gear}" : $"GEAR {gear}") : gear < 0 ? L("기어 R1", "GEAR R1") : L("기어 N", "GEAR N");
            if (rpmLabel.Changed(rpm)) rpmLabel.Text = $"RPM {rpm}";
            if (speedLabel.Changed(kmh)) speedLabel.Text = (TankGui.Ko ? $"속도 {kmh} km/h" : $"SPD {kmh} km/h");
            float ty = c.y + r + 2f;
            Text(38f, ty, 260f, 21f, gearLabel.Text, 16, WtWhite, TextAnchor.MiddleLeft);
            Text(38f, ty + 21f, 260f, 21f, rpmLabel.Text, 16, WtWhite, TextAnchor.MiddleLeft);
            Text(38f, ty + 42f, 260f, 21f, speedLabel.Text, 16, WtWhite, TextAnchor.MiddleLeft);
        }

        private static Vector2 Rotate(Vector2 v, float degrees)
        {
            float a = degrees * Mathf.Deg2Rad, cos = Mathf.Cos(a), sin = Mathf.Sin(a);
            return new Vector2(v.x * cos - v.y * sin, v.x * sin + v.y * cos);
        }

        // ---------------------------------------------------------------- action bar
        private readonly List<(string key, string label, string sub, float fill, bool active)> actionSlots = new();
        private void DrawActionBar(float height)
        {
            var slots = actionSlots;
            slots.Clear();
            float charge = SkillCharge;
            int skillSeconds = charge >= 1f ? -1 : Mathf.CeilToInt(skillReadyAt - elapsed);
            if (skillLabel.Changed(skillSeconds)) skillLabel.Text = skillSeconds < 0 ? L("준비", "READY") : skillSeconds + "s";
            if (xpLabel.Changed(HudLabel.Key(xp, goal))) xpLabel.Text = $"{xp}/{goal}";
            slots.Add((TankBindings.KeyName(TankAction.Fire), Has(Evolution.Railgun) ? "RAIL" : Has(Evolution.Autocannon) ? "AUTO" : "AP",
                TankHudText.Num(damage), Mathf.Clamp01(1f - shotTimer / fireInterval), true));
            slots.Add((TankBindings.KeyName(TankAction.Skill), SkillName, skillLabel.Text, charge, charge >= 1f));
            slots.Add(("LV", TankHudText.Num(level), xpLabel.Text, goal > 0 ? xp / (float)goal : 0f, false));
            if (multishot > 0)
            {
                if (spreadLabel.Changed(multishot)) spreadLabel.Text = $"x{1 + 2 * multishot}";
                slots.Add(("", "SPRD", spreadLabel.Text, 1f, false));
            }
            if (pierce > 0) slots.Add(("", "PEN", pierce >= 99 ? "ALL" : TankHudText.Num(pierce), 1f, false));
            if (splashRadius > 0f)
            {
                if (splashLabel.Changed(Mathf.RoundToInt(splashRadius * 10f))) splashLabel.Text = $"{splashRadius:0.#}m";
                slots.Add(("", "HE", splashLabel.Text, 1f, false));
            }
            if (maxHealthBonus > 0)
            {
                if (armorLabel.Changed(maxHealthBonus)) armorLabel.Text = $"+{maxHealthBonus}";
                slots.Add(("", "ARM", armorLabel.Text, 1f, false));
            }
            if (magnetBonus > 0f)
            {
                if (magnetLabel.Changed(Mathf.RoundToInt(magnetBonus * 100f))) magnetLabel.Text = $"+{Mathf.RoundToInt(magnetBonus * 100f)}%";
                slots.Add(("", "MAG", magnetLabel.Text, 1f, false));
            }
            if (ramArmor > 0f)
            {
                if (ramLabel.Changed(Mathf.RoundToInt(ramArmor * 100f))) ramLabel.Text = $"{Mathf.RoundToInt(ramArmor * 100f)}%";
                slots.Add(("", "RAM", ramLabel.Text, 1f, false));
            }
            if (volatileLevel > 0) slots.Add(("", "VOL", TankHudText.Num(volatileLevel), 1f, false));
            if (regenLevel > 0)
            {
                if (regenLabel.Changed(regenLevel)) regenLabel.Text = $"{3f / regenLevel:0.#}s";
                slots.Add(("", "REP", regenLabel.Text, 1f, false));
            }
            if (ricochetLevel > 0) slots.Add(("", "RICO", TankHudText.Num(ricochetLevel), 1f, false));
            if (Has(Evolution.Cluster)) slots.Add(("EVO", "CLSTR", "100%", 1f, false));
            if (Has(Evolution.Juggernaut)) slots.Add(("EVO", "JUGG", "+50", 1f, false));
            slots.Add(("G", L("골드", "GOLD"), TankHudText.Num(gold), 1f, false));

            const float size = 62f, gap = 6f;
            float total = slots.Count * size + (slots.Count - 1) * gap;
            float x = hudWidth / 2f - total / 2f, y = height - size - 22f;
            for (int i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                if (slot.key.Length > 0)
                {
                    Box(x, y - 22f, size, 19f, new Color(0f, 0f, 0f, .55f));
                    Text(x, y - 22f, size, 19f, slot.key, 14, WtWhite, TextAnchor.MiddleCenter, true);
                }
                Box(x, y, size, size, new Color(0f, 0f, 0f, .5f));
                Frame(x, y, size, size, slot.active ? WtWhite : new Color(1f, 1f, 1f, .25f));
                Text(x, y + 6f, size, 28f, slot.label, 17, WtWhite, TextAnchor.MiddleCenter, true);
                Text(x + 2f, y + size - 22f, size - 6f, 20f, slot.sub, 13, WtGrey, TextAnchor.MiddleRight);
                if (i == slots.Count - 1 && goldGain > 0 && elapsed - goldCueAt < .95f && !FieldOpen && upgrades == 0 && !stageCleared)
                {
                    float age = (elapsed - goldCueAt) / .95f;
                    float rise = reducedMotion ? 0f : age * (2f - age) * 34f;
                    Text(x - 32f, y - 52f - rise, size + 64f, 24f, goldGainText, 18,
                        new Color(1f, .83f, .34f, Mathf.Clamp01((1f - age) * 3f)), TextAnchor.MiddleCenter, true);
                }
                if (slot.fill < 1f)
                {
                    if (slot.active || slot.label == SkillName) Box(x + 1f, y + 1f, size - 2f, (size - 2f) * (1f - slot.fill), new Color(0f, 0f, 0f, .55f));
                    else Box(x + 3f, y + size - 4f, (size - 6f) * slot.fill, 2f, WtCyan);
                }
                if (i == 1 && SkillFlash > 0f)
                {
                    float glow = SkillFlash;
                    Color edge = new Color(.49f, 1f, .87f, glow);
                    Box(x, y, size, size, new Color(.18f, .95f, .74f, .32f * glow));
                    Frame(x - 2f, y - 2f, size + 4f, size + 4f, edge);
                    if (!reducedMotion)
                    {
                        float sweep = (1f - glow) * (size - 5f);
                        Box(x + sweep, y + 1f, 5f, size - 2f, new Color(.9f, 1f, .98f, .46f * glow));
                    }
                }
                x += size + gap;
            }
        }

        // ---------------------------------------------------------------- minimap
        private float MapHalf => Mathf.Max(arenaLimit, (NorthTravelLimit(arenaLimit) + arenaLimit) * .5f);
        private float MapCenterZ => (NorthTravelLimit(arenaLimit) - arenaLimit) * .5f;

        /// <summary>Renders the static battlefield from above once, into the minimap texture.</summary>
        private void EnsureMinimap()
        {
            if (mapTexture != null || arenaCamera == null) return;
            mapTexture = new RenderTexture(512, 512, 16) { name = "Battle minimap" };
            var go = new GameObject("Minimap Camera");
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(new Vector3(0f, 150f, MapCenterZ), Quaternion.Euler(90f, 0f, 0f));
            mapCamera = go.AddComponent<Camera>();
            mapCamera.enabled = false;
            mapCamera.orthographic = true;
            mapCamera.orthographicSize = MapHalf;
            mapCamera.nearClipPlane = 1f;
            mapCamera.farClipPlane = 400f;
            mapCamera.clearFlags = CameraClearFlags.SolidColor;
            mapCamera.backgroundColor = new Color(.18f, .2f, .18f);
            mapCamera.targetTexture = mapTexture;
            // Distance fog would wash the overhead view out completely; switch it off for this one render.
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            mapCamera.Render();
            RenderSettings.fog = fog;
            mapCamera.targetTexture = null;
            Destroy(go);
            mapCamera = null;
        }

        private const float MapWindow = 75f; // half-width in metres of the area shown around the tank
        private Vector2 mapFocus;

        /// <summary>World point to minimap pixels; the map follows the tank and shows 150 m around it.</summary>
        private Vector2 MapPoint(Vector3 world, float x, float y, float size, out bool inside)
        {
            float u = (world.x - mapFocus.x) / (2f * MapWindow) + .5f;
            float v = (world.z - mapFocus.y) / (2f * MapWindow) + .5f;
            inside = u >= 0f && u <= 1f && v >= 0f && v <= 1f;
            return new Vector2(x + Mathf.Clamp01(u) * size, y + (1f - Mathf.Clamp01(v)) * size);
        }

        private void DrawMinimap(float x, float y, float size)
        {
            // Keep the window inside the rendered battlefield so the texture never runs out.
            float half = MapHalf;
            mapFocus = new Vector2(Mathf.Clamp(tank.position.x, -half + MapWindow, half - MapWindow),
                Mathf.Clamp(tank.position.z, MapCenterZ - half + MapWindow, MapCenterZ + half - MapWindow));
            Box(x - 4f, y - 4f, size + 8f, size + 8f, WtShade);
            if (mapTexture != null)
            {
                float span = MapWindow / half;
                float u0 = (mapFocus.x - MapWindow + half) / (2f * half);
                float v0 = (mapFocus.y - MapWindow - (MapCenterZ - half)) / (2f * half);
                var previous = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, .88f);
                GUI.DrawTextureWithTexCoords(R(x, y, size, size), mapTexture, new Rect(u0, v0, span, span), false);
                GUI.color = previous;
            }
            // 25 m grid that scrolls with the map.
            for (float gx = Mathf.Ceil((mapFocus.x - MapWindow) / 25f) * 25f; gx <= mapFocus.x + MapWindow; gx += 25f)
            {
                float px = x + ((gx - mapFocus.x) / (2f * MapWindow) + .5f) * size;
                Box(px - .5f, y, 1f, size, new Color(1f, 1f, 1f, .16f));
            }
            for (float gz = Mathf.Ceil((mapFocus.y - MapWindow) / 25f) * 25f; gz <= mapFocus.y + MapWindow; gz += 25f)
            {
                float py = y + (1f - ((gz - mapFocus.y) / (2f * MapWindow) + .5f)) * size;
                Box(x, py - .5f, size, 1f, new Color(1f, 1f, 1f, .16f));
            }
            Text(x + 6f, y + size - 22f, 120f, 20f, "150 m", 13, WtWhite);
            Text(x + size - 26f, y + 4f, 20f, 20f, "N", 14, WtWhite, TextAnchor.MiddleCenter, true);

            if (relayObjective != null)
            {
                var p = MapPoint(relayObjective.transform.position, x, y, size, out _);
                Diamond(p, 8f, relayObjective.Secured ? WtCyan : WtOrange, "A");
            }
            foreach (var drop in supplyDrops) Diamond(MapPoint(drop.Root.position, x, y, size, out _), 7f, WtGreen, "S");
            if (railCrossing != null && railCrossing.WarningActive)
            {
                float z = railCrossing.TrackZ;
                if (Mathf.Abs(z - mapFocus.y) <= MapWindow && railCrossing.TrackMaxX > mapFocus.x - MapWindow
                    && railCrossing.TrackMinX < mapFocus.x + MapWindow)
                {
                    var left = MapPoint(new Vector3(railCrossing.TrackMinX, 0f, z), x, y, size, out _);
                    var right = MapPoint(new Vector3(railCrossing.TrackMaxX, 0f, z), x, y, size, out _);
                    var color = Mathf.Repeat(Time.unscaledTime, .65f) < .38f ? WtOrange : WtRed;
                    Line(left, right, 4f, color);
                    float sign = railCrossing.TravelDirection;
                    var tip = Vector2.Lerp(left, right, sign > 0f ? .72f : .28f);
                    Line(tip - new Vector2(sign * 9f, 6f), tip, 3f, color);
                    Line(tip - new Vector2(sign * 9f, -6f), tip, 3f, color);
                }
            }
            OperationMinimap(x, y, size);
            FieldMap(x,y,size);
            foreach (var contact in hudContacts)
            {
                var p = MapPoint(contact.position, x, y, size, out bool inside);
                if (inside || contact.boss) Disc(p, contact.boss ? 6f : 3.5f, contact.color);
            }
            var me = MapPoint(tank.position, x, y, size, out _);
            float gunYaw = Yaw(muzzle.forward) * Mathf.Deg2Rad;
            Line(me, me + new Vector2(Mathf.Sin(gunYaw), -Mathf.Cos(gunYaw)) * 30f, 1.5f, new Color(1f, 1f, 1f, .7f));
            ChevronAt(me, 9f, Yaw(tank.forward), WtCyan);
        }

        // ---------------------------------------------------------------- kill feed
        private void DrawKillFeed(float right, float bottom)
        {
            float y = bottom;
            for (int i = killFeed.Count - 1; i >= 0; i--)
            {
                var entry = killFeed[i];
                float age = Time.time - entry.Time;
                if (age > 10f) continue;
                float alpha = Mathf.Clamp01((10f - age) / 1.5f);
                Text(right - 640f, y - 22f, 640f, 22f, entry.Line, 15, new Color(WtCyan.r, WtCyan.g, WtCyan.b, alpha), TextAnchor.MiddleRight);
                Text(right - 640f, y - 22f, 640f, 22f, entry.Victim, 15, new Color(WtRed.r, WtRed.g, WtRed.b, alpha), TextAnchor.MiddleRight);
                y -= 22f;
            }
        }

        // ---------------------------------------------------------------- alerts / world markers / reticle
        private void DrawAlerts()
        {
            string alert = null;
            var color = WtOrange;
            string rail = railCrossing != null ? railCrossing.NoticeFrom(arenaCamera.transform) : null;
            if (rail != null) alert = rail;
            else if (Time.time < enragedAlertUntil) { alert = L("보스 격노 · 새 공격 패턴", "BOSS ENRAGED - NEW ATTACKS"); color = WtRed; }
            else if (activeBoss != null && bossPhase == BossPhase.Warning) { alert = BossStatus; color = WtRed; }
            else if (SupplyArrival) { alert = L("보급 헬기 도착", "SUPPLY HELICOPTER ARRIVED"); color = WtGreen; }
            else if (relayObjective != null && relayObjective.Contested) alert = L("중계소 교전 중", "RELAY CONTESTED");
            else if (PlayerConcealed) { alert = L("연막에 은폐 중", "CONCEALED IN SMOKE"); color = WtGreen; }
            if (alert == null) return;
            bool blink = Mathf.FloorToInt(Time.unscaledTime * 3f) % 2 == 0 || color == WtGreen;
            if (blink) Text(hudWidth / 2f - 400f, 230f, 800f, 30f, alert, 20, color, TextAnchor.MiddleCenter, true);
        }

        // World labels, minimap and radar read the same positions during this repaint.
        private readonly List<(Vector3 position, bool boss, bool airborne, Color color)> hudContacts = new(64);

        private void DrawWorldMarkers()
        {
            if (relayObjective != null && (!relayObjective.Secured || CanCallRelayBoss))
                WorldMarker(relayObjective.Marker + Vector3.up * 2f, "A", relayObjective.Contested ? WtOrange : WtCyan, true);
            foreach (var drop in supplyDrops) WorldMarker(drop.Root.position + Vector3.up * 2.5f, "S", WtGreen, true);
            OperationWorldMarkers();
            FieldMarkers();
            hudContacts.Clear();
            Vector3 player = tank.position;
            float range = EnemyDetectRange;
            float rangeSquared = range * range;
            bool reveal = elapsed < scanUntil;
            foreach (var enemy in enemies)
            {
                Vector3 position = enemy.Body.position;
                float squared = (position - player).sqrMagnitude;
                bool boss = enemy.Boss != BossKind.None;
                if (!reveal && !boss && squared > rangeSquared) continue;
                hudContacts.Add((position, boss, enemy.Airborne, boss ? WtRed : enemy.Profile.Color));
                if (!boss && squared >= 90f * 90f) continue;
                float distance = Mathf.Sqrt(squared);
                if (enemy.Boss != BossKind.None)
                    WorldMarker(position + Vector3.up * 4.5f, UnitName(enemy), WtRed, true, bannerTarget: enemy == BannerBoss);
                else if ((enemy.Ace || enemy == veteran || enemy.Trait != Trait.None) && distance < 90f)
                    WorldMarker(position + Vector3.up * 5.2f, UnitName(enemy), new Color(1f, .82f, .25f), true,
                        bannerTarget: enemy == veteran && enemy == BannerBoss);
                if (enemy.Boss == BossKind.None && distance < 70f)
                {
                    var p = arenaCamera.WorldToScreenPoint(position + Vector3.up * 3.2f);
                    if (p.z <= 0f) continue;
                    var d = new Vector2(p.x, Screen.height - p.y) / hudScale;
                    float alpha = Mathf.Clamp01((70f - distance) / 20f);
                    var roleColor = enemy.Profile.Color;
                    ChevronAt(d, enemy.Role == EnemyRole.Elite ? 9f : 7f, 180f, new Color(roleColor.r, roleColor.g, roleColor.b, alpha));
                    if (enemy.Role == EnemyRole.Raider)
                        ChevronAt(d + new Vector2(0f, -9f), 6f, 180f, new Color(roleColor.r, roleColor.g, roleColor.b, alpha * .7f));
                    // Fire telegraph: a flashing "!" just before this tank shoots, so there is time to move.
                    bool aboutToFire = enemy.Reload < .7f && distance <= enemy.Profile.Range + 2f;
                    if (aboutToFire && Mathf.FloorToInt(Time.time * 10f) % 2 == 0)
                        Text(d.x - 20f, d.y - 46f, 40f, 26f, "!", 24, new Color(1f, .63f, .15f, alpha), TextAnchor.MiddleCenter, true);
                    // Artillery shows its aim line while it lines up a shot.
                    if (enemy.Role == EnemyRole.Artillery && enemy.Reload < 1.4f && distance <= enemy.Profile.Range)
                    {
                        var me = arenaCamera.WorldToScreenPoint(player + Vector3.up * PlayerTargetHeight);
                        if (me.z > 0f)
                            Line(d + new Vector2(0f, 12f), new Vector2(me.x, Screen.height - me.y) / hudScale, 1.5f,
                                new Color(roleColor.r, roleColor.g, roleColor.b, .55f * alpha));
                    }
                    // Health bar for tanks that survived a hit (and elites), so hits read even when they don't kill.
                    bool damaged = enemy.MaxHealth > 1.01f && enemy.Health < enemy.MaxHealth && Time.time - enemy.LastHit < 4f;
                    if (damaged || enemy.Role == EnemyRole.Elite)
                    {
                        Box(d.x - 21f, d.y - 20f, 42f, 6f, new Color(0f, 0f, 0f, .6f * alpha));
                        Box(d.x - 20f, d.y - 19f, 40f * Mathf.Clamp01(enemy.Health / Mathf.Max(1f, enemy.MaxHealth)), 4f,
                            new Color(roleColor.r, roleColor.g, roleColor.b, alpha));
                    }
                }
            }
        }

        private void WorldMarker(Vector3 world, string label, Color color, bool distance, int groundMeters = -1,
            bool bannerTarget = false)
        {
            var p = arenaCamera.WorldToScreenPoint(world);
            if (p.z <= 0f) return;
            var d = new Vector2(p.x, Screen.height - p.y) / hudScale;
            if (d.x < 0f || d.x > hudWidth || d.y < 0f || d.y > Screen.height / hudScale) return;
            // Keep the tracked distance legible when the boss passes behind its own arrival card.
            if (bannerTarget && Mathf.Abs(d.x - hudWidth * .5f) < 366f)
            {
                float top = BannerBoss == veteran ? 223f : 281f;
                if (d.y > top - 32f && d.y < top + 104f)
                {
                    float markerY = d.y < top + 41f ? top - 25f : top + 92f;
                    Text(d.x - 60f, markerY, 120f, 18f, TankHudText.Meters(Mathf.RoundToInt(Vector3.Distance(world, tank.position))),
                        13, color, TextAnchor.MiddleCenter, true);
                    return;
                }
            }
            if (label.Length == 1) Diamond(d, 11f, color, label);
            else Text(d.x - 200f, d.y - 12f, 400f, 22f, label, 14, color, TextAnchor.MiddleCenter, true);
            if (distance) Text(d.x - 60f, d.y + 12f, 120f, 18f, TankHudText.Meters(groundMeters >= 0 ? groundMeters : Mathf.RoundToInt(Vector3.Distance(world, tank.position))), 13, color, TextAnchor.MiddleCenter);
        }

        /// <summary>
        /// Incoming-fire warning: red arrows around the screen centre for hostile shells on a collision course,
        /// pointing the way they come from (relative to the camera), brighter as they close in.
        /// </summary>
        private void DrawIncomingShells()
        {
            var center = new Vector2(hudWidth / 2f, Screen.height / hudScale / 2f);
            float camYaw = arenaCamera.transform.eulerAngles.y;
            var target = tank.position + Vector3.up * PlayerTargetHeight;
            foreach (var shot in shots)
            {
                if (!shot.Hostile || shot.Visual == null) continue;
                var from = shot.Visual.transform.position;
                var toTank = target - from;
                float distance = toTank.magnitude;
                if (distance > 28f || distance < .5f) continue;
                // Closest approach of the shell's line to the tank.
                float along = Vector3.Dot(toTank, shot.Direction);
                if (along <= 0f) continue;
                float miss = (toTank - shot.Direction * along).magnitude;
                if (miss > 3.2f) continue;
                float bearing = Mathf.DeltaAngle(camYaw, Yaw(from - tank.position));
                float alpha = Mathf.Clamp01(1.5f - distance / 28f);
                var position = center + Rotate(new Vector2(0f, -210f), bearing);
                var warn = new Color(1f, .22f, .18f, alpha);
                ChevronAt(position, 24f, bearing, warn);
                ChevronAt(position + Rotate(new Vector2(0f, 16f), bearing), 18f, bearing, new Color(warn.r, warn.g, warn.b, alpha * .7f));
                ChevronAt(position + Rotate(new Vector2(0f, 30f), bearing), 12f, bearing, new Color(warn.r, warn.g, warn.b, alpha * .45f));
            }
        }

        private static readonly Vector2[] Diagonals = { new(1f, 1f), new(-1f, 1f), new(1f, -1f), new(-1f, -1f) };

        private void DrawWtReticle()
        {
            if (gunReticle.z <= 0f) return;
            var c = new Vector2(gunReticle.x * hudWidth, (1f - gunReticle.y) * (Screen.height / hudScale));
            float reload = Mathf.Clamp01(1f - shotTimer / fireInterval);
            var color = snowMap
                ? new Color(1f, .42f, .08f, reload >= 1f ? 1f : .55f)
                : reload >= 1f ? WtWhite : new Color(.8f, .8f, .8f, .55f);
            float pulse = ReloadFlash;
            if (pulse > 0f)
            {
                color = Color.Lerp(color, Color.white, pulse);
                float radius = reducedMotion ? 25f : 32f - pulse * 8f;
                Ring(c, radius, new Color(.53f, 1f, .87f, pulse));
                Ring(c, radius + 1.4f, new Color(.95f, 1f, 1f, pulse * .85f));
            }
            Ring(c, 22f, color);
            Ring(c, 7f, color);
            const float shieldCueDuration = .42f;
            float shieldAge = Time.time - lastShieldBreak;
            if (shieldAge < shieldCueDuration)
            {
                Color shield = WtCyan;
                shield.a = Mathf.Clamp01((shieldCueDuration - shieldAge) / .14f);
                for (int side = -1; side <= 1; side += 2)
                {
                    var rim = c + new Vector2(side * 19f, -5f);
                    Line(rim, rim + new Vector2(0f, 10f), 3f, shield);
                    Line(rim + new Vector2(0f, 10f), c + new Vector2(side * 8f, 15f), 3f, shield);
                }
                Text(c.x - 100f, c.y + 35f, 200f, 24f, L("방벽 파괴", "SHIELD BREAK"), 15, shield, TextAnchor.MiddleCenter, true);
            }
            float hitAge = Time.time - lastHitTime;
            if (hitAge < .22f)
            {
                var hit = new Color(1f, 1f, 1f, 1f - hitAge / .22f);
                foreach (var diagonal in Diagonals)
                    Line(c + diagonal * 9f, c + diagonal * 16f, 2.5f, hit);
            }
            if (reload < 1f)
            {
                // Reload arc: dots fill clockwise around the ring.
                int dots = Mathf.RoundToInt(reload * 24f);
                for (int i = 0; i < dots; i++)
                {
                    float a = i / 24f * Mathf.PI * 2f;
                    Disc(c + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * 29f, 2.2f, WtOrange);
                }
            }
        }

        private void DrawControlsHelp()
        {
            // Keep the guide legible regardless of the player's in-battle HUD opacity.
            PrepareHudLayout();
            float height = Screen.height / hudScale;
            const float width = 1020f, panelHeight = 648f;
            float x = (hudWidth - width) * .5f, y = (height - panelHeight) * .5f;
            var amber = new Color(1f, .77f, .34f);
            var cyan = new Color(.42f, .91f, .88f);
            var muted = new Color(.73f, .81f, .83f);
            bool training = trainingRange != null;
            if (Event.current.type == EventType.Repaint)
            {
                Box(0f, 0f, hudWidth, height, new Color(.01f, .025f, .043f, .55f));
                Box(x, y, width, panelHeight, new Color(.038f, .078f, .098f, .97f));
                Box(x, y, width, 4f, amber);
                Text(x + 42f, y + 25f, 660f, 55f, firstControls ? L("첫 출격 안내", "First deployment")
                    : L("조작 도움말", "Controls"), 36, WtWhite, TextAnchor.MiddleLeft, true);
                Box(x + 836f, y + 42f, 5f, 19f, amber);
                Box(x + 846f, y + 42f, 5f, 19f, amber);
                Text(x + 862f, y + 34f, 116f, 34f, L("일시정지", "PAUSED"), 20, amber, TextAnchor.MiddleLeft, true);
                Text(x + 42f, y + 86f, 935f, 32f, training
                    ? L("게이트를 통과하고 화면의 순서대로 연습하세요.", "Drive through the gate and follow the training prompts.")
                    : !firstControls
                        ? L("자동 조준을 켜고 돌진하면 일반 적 한 대에 1발, 보스 한 대에 최대 3발을 발사합니다.",
                            "With dash auto-aim on, each enemy can be targeted once and each boss up to three times.")
                        : L("전차 이동과 포탑 회전은 따로 조작합니다. 적을 격파해 전차를 강화하세요.",
                            "Drive and turn the turret independently. Defeat enemies to upgrade your tank."),
                    21, muted, TextAnchor.MiddleLeft);
                Text(x + 42f, y + 148f, 430f, 31f, L("이동과 조준", "MOVEMENT & AIM"), 19, cyan, TextAnchor.MiddleLeft, true);
                Text(x + 536f, y + 148f, 440f, 31f, L("전투와 스킬", "COMBAT & SKILLS"), 19, cyan, TextAnchor.MiddleLeft, true);
                Box(x + width * .5f, y + 152f, 1f, 311f, new Color(.44f, .64f, .69f, .26f));
                void Row(int row, bool right, string label, string key, string other = null)
                {
                    float left = x + (right ? 536f : 42f), top = y + 192f + row * 69f;
                    Text(left, top, 193f, 46f, label, 21, WtWhite, TextAnchor.MiddleLeft);
                    Key(left + 199f, top, key, other == null ? 243f : 117f);
                    if (other != null) Key(left + 325f, top, other, 117f);
                }
                void Key(float left, float top, string name, float w)
                {
                    Box(left, top, w, 46f, new Color(.10f, .20f, .23f));
                    Box(left, top + 44f, w, 2f, new Color(.24f, .50f, .53f));
                    int size = Mathf.Clamp(Mathf.FloorToInt((w - 10f) / Mathf.Max(1, name.Length) * 1.24f), 11, 20);
                    Text(left, top, w, 46f, name, size, cyan, TextAnchor.MiddleCenter, true);
                }
                static string Bound(TankAction action) => TankBindings.KeyName(action);
                Row(0, false, L("전진 / 후진", "Forward / Back"), Bound(TankAction.DriveForward), Bound(TankAction.DriveBack));
                Row(1, false, L("좌회전 / 우회전", "Turn left / right"), Bound(TankAction.SteerLeft), Bound(TankAction.SteerRight));
                Row(2, false, L("포탑 좌 / 우", "Turret left / right"), Bound(TankAction.TurretLeft), Bound(TankAction.TurretRight));
                Row(3, false, L("각도 올림 / 내림", "Aim up / down"), Bound(TankAction.GunUp), Bound(TankAction.GunDown));
                Row(0, true, L("발사 · 길게 누르기", "Fire (hold)"), Bound(TankAction.Fire));
                Row(1, true, L("전차 스킬", "Tank skill"), Bound(TankAction.Skill));
                Row(2, true, L("돌진", "Dash"), "SHIFT");
                Row(3, true, training ? L("훈련 초기화", "Restart drill") : L("돌진 자동 조준", "Dash auto-aim"), "R");
                Text(x + 42f, y + 473f, 945f, 38f, training
                    ? L("ENTER   자유 연습     ·     ESC   일시정지 및 키 설정", "ENTER   Free practice     /     ESC   Pause & settings")
                    : L("1  2  3   강화 선택 / 구매    ·    R   강화 다시 뽑기    ·    !   적 공격 예고    ·    ESC   일시정지 및 키 설정",
                        "1  2  3   Upgrade or buy    /    R   Reroll upgrades    /    !   Incoming attack    /    ESC   Pause & settings"),
                    18, muted, TextAnchor.MiddleLeft);
                Box(x + 42f, y + 529f, width - 84f, 1f, new Color(.44f, .64f, .69f, .32f));
                Text(x + 42f, y + 555f, 615f, 58f, firstControls
                    ? L("전투 중 H를 누르면 멈추고 조작법을 다시 볼 수 있습니다.", "Press H during play to pause and review controls.")
                    : L("H 또는 ESC를 누르면 게임으로 돌아갑니다.", "Press H or ESC to return to the game."),
                    19, WtWhite, TextAnchor.MiddleLeft);
                Box(x + 670f, y + 553f, 308f, 64f, amber);
            }
            wtButton.fontSize = Mathf.Max(10, Mathf.RoundToInt(21f * hudScale));
            if (GUI.Button(R(x + 672f, y + 555f, 304f, 60f), firstControls
                ? L("출격하기   [ENTER]", "Deploy   [ENTER]") : L("계속하기   [ENTER]", "Resume   [ENTER]"), wtButton))
                CloseControlsHelp();
        }

        // ---------------------------------------------------------------- destroyed screen
        private void DrawDestroyedScreen(float height)
        {
            Box(0f, 0f, hudWidth, height, new Color(0f, 0f, 0f, .35f));
            float cx = hudWidth / 2f, y = height / 2f - 120f;
            Text(cx - 400f, y, 800f, 50f, depotLost ? L("보급 기지가 파괴되었습니다", "THE DEPOT HAS FALLEN") : L("전차가 파괴되었습니다", "YOUR TANK HAS BEEN DESTROYED"), 34, WtRed, TextAnchor.MiddleCenter, true);
            int t = Mathf.FloorToInt(elapsed);
            Text(cx - 400f, y + 58f, 800f, 26f, (TankGui.Ko ? $"격파 {kills}   |   레벨 {level}   |   {t / 60}:{t % 60:00}" : $"{kills} kills   |   Level {level}   |   {t / 60}:{t % 60:00}"), 18, WtWhite, TextAnchor.MiddleCenter);
            Text(cx-520,y+240,1040,26,StageReport(),18,WtWhite,TextAnchor.MiddleCenter);
            Text(cx-520,y+273,1040,28,L("패배 원인 · ", "Defeat · ") + (depotLost ? L("보급 기지 파괴", "Supply depot destroyed") : DamageSourceLabel(lastDamageSource))+"   ·   "+L("화력 ","Firepower ")+damage+"   ·   HP "+MaxHealth,16,WtGrey,TextAnchor.MiddleCenter);
            Text(cx-520,y+302,1040,28,RetryTip(),18,WtCyan,TextAnchor.MiddleCenter);
            Text(cx-520,y+334,1040,28,BuildReport(),16,WtGrey,TextAnchor.MiddleCenter);
            if (campaignStage >= 0) Text(cx - 400f, y + 88f, 800f, 22f, L("현재 스테이지의 시작 지점에서 다시 도전합니다.", "Restart returns to the start of this stage."), 15, WtGrey, TextAnchor.MiddleCenter);
            if (lastMedals >= 0)
                Text(cx - 400f, y + 200f, 800f, 24f, (TankGui.Ko ? $"메달 +{lastMedals}  (보유 {TankMeta.Medals})     최고 기록  {TankMeta.BestKills}대 격파" : $"+{lastMedals} medals  (total {TankMeta.Medals})     Best run  {TankMeta.BestKills} kills"), 16, new Color(1f, .82f, .38f), TextAnchor.MiddleCenter);
            wtButton.fontSize = Mathf.RoundToInt(18 * hudScale);
            if (GUI.Button(R(cx - 230f, y + 130f, 220f, 52f), L("다시 도전  [R]", "RESTART  [R]"), wtButton)) restartRun?.Invoke();
            if (GUI.Button(R(cx + 10f, y + 130f, 220f, 52f), L("메인 메뉴  [M]", "MAIN MENU  [M]"), wtButton)) returnToMenu?.Invoke();
        }

        // ---------------------------------------------------------------- primitives (design units)
        private Rect R(float x, float y, float w, float h) => new(x * hudScale, y * hudScale, w * hudScale, h * hudScale);

        private void Box(float x, float y, float w, float h, Color color)
        {
            if (health > 0 && !helpOpen) color.a *= displayAlpha;
            TankGui.Fill(R(x, y, w, h), color);
        }

        private void Frame(float x, float y, float w, float h, Color color)
        {
            Box(x, y, w, 1f, color);
            Box(x, y + h - 1f, w, 1f, color);
            Box(x, y, 1f, h, color);
            Box(x + w - 1f, y, 1f, h, color);
        }

        private void Text(float x, float y, float w, float h, string text, int size, Color color,
            TextAnchor anchor = TextAnchor.UpperLeft, bool bold = false)
        {
            if (health > 0 && !helpOpen) color.a *= displayAlpha;
            if (string.IsNullOrEmpty(text) || color.a <= .01f || Event.current.type != EventType.Repaint) return;
            // Reuse one content object for the shadow and foreground, bounded by peak visible labels.
            if (nextLabel == labelSlots.Count) labelSlots.Add(new GUIContent());
            var content = labelSlots[nextLabel++];
            if (content.text != text) content.text = text;
            var key = (size, anchor, bold);
            if (!textStyles.TryGetValue(key, out var style))
            {
                style = new GUIStyle(wtLabel)
                {
                    fontSize = Mathf.Max(8, Mathf.RoundToInt(size * hudScale)),
                    alignment = anchor,
                    fontStyle = bold ? FontStyle.Bold : FontStyle.Normal
                };
                textStyles.Add(key, style);
            }
            var rect = R(x, y, w, h);
            float shadow = Mathf.Max(1f, 1.4f * hudScale);
            style.normal.textColor = new Color(0f, 0f, 0f, color.a * .8f);
            style.Draw(new Rect(rect.x + shadow, rect.y + shadow, rect.width, rect.height), content, false, false, false, false);
            style.normal.textColor = color;
            style.Draw(rect, content, false, false, false, false);
        }

        private void Line(Vector2 a, Vector2 b, float width, Color color)
        {
            var pivot = a * hudScale;
            var delta = (b - a) * hudScale;
            float length = delta.magnitude;
            if (length < .01f) return;
            var rect = new Rect(pivot.x, pivot.y - width * hudScale * .5f, length, Mathf.Max(1f, width * hudScale));
            DrawRotated(rect, pivot, delta.x / length, delta.y / length, color);
        }

        private void DrawRotated(Rect rect, Vector2 pivot, float cos, float sin, Color color)
        {
            // Rotate in the HUD's root coordinate space without re-reading GUI.matrix for each line.
            var turn = Matrix4x4.identity;
            turn.m00 = turn.m11 = cos;
            turn.m01 = -sin;
            turn.m10 = sin;
            turn.m03 = pivot.x * (1f - cos) + pivot.y * sin;
            turn.m13 = pivot.y * (1f - cos) - pivot.x * sin;
            GUI.matrix = hudMatrix * turn;
            TankGui.Fill(rect, color);
            GUI.matrix = hudMatrix;
        }

        private void RotatedBox(Vector2 center, float w, float h, float degrees, Color color)
        {
            float radians = degrees * Mathf.Deg2Rad;
            DrawRotated(R(center.x - w / 2f, center.y - h / 2f, w, h), center * hudScale,
                Mathf.Cos(radians), Mathf.Sin(radians), color);
        }

        private void Ring(Vector2 c, float r, Color color) =>
            TankGui.DrawTinted(R(c.x - r, c.y - r, 2f * r, 2f * r), ringTexture, color);

        private void Disc(Vector2 c, float r, Color color) =>
            TankGui.DrawTinted(R(c.x - r, c.y - r, 2f * r, 2f * r), discTexture, color);

        private void Diamond(Vector2 c, float size, Color color, string label)
        {
            RotatedBox(c, size * 1.5f, size * 1.5f, 45f, new Color(0f, 0f, 0f, .55f));
            RotatedBox(c, size * 1.25f, size * 1.25f, 45f, color);
            if (label.Length > 0) Text(c.x - 15f, c.y - 10f, 30f, 20f, label, Mathf.RoundToInt(size * 1.15f), Color.black, TextAnchor.MiddleCenter, true);
        }

        /// <summary>Upward chevron (filled = two thick strokes) centred at c.</summary>
        private void Chevron(Vector2 c, float size, Color color, bool filled)
        {
            float w = filled ? 3f : 2f;
            Line(c + new Vector2(-size * .7f, size * .5f), c + new Vector2(0f, -size * .6f), w, color);
            Line(c + new Vector2(size * .7f, size * .5f), c + new Vector2(0f, -size * .6f), w, color);
            if (filled) Line(c + new Vector2(-size * .7f, size * .5f), c + new Vector2(size * .7f, size * .5f), w, color);
        }

        private void ChevronAt(Vector2 c, float size, float degrees, Color color)
        {
            var tip = c + Rotate(new Vector2(0f, -size), degrees);
            var left = c + Rotate(new Vector2(-size * .75f, size * .7f), degrees);
            var right = c + Rotate(new Vector2(size * .75f, size * .7f), degrees);
            Line(left, tip, 2.5f, color);
            Line(right, tip, 2.5f, color);
            Line(left, right, 2.5f, color);
        }

        private static void EnsureHudResources()
        {
            if (wtLabel == null)
            {
                wtLabel = new GUIStyle(GUI.skin.label) { font = TankGui.UiFont,  wordWrap = false, clipping = TextClipping.Overflow, padding = new RectOffset(0, 0, 0, 0) };
                wtButton = TankGui.FlatButton(18);
            }
            if (ringTexture == null) ringTexture = CircleTexture(256, 5f);
            if (discTexture == null) discTexture = CircleTexture(64, 0f);
        }

        /// <summary>White anti-aliased circle; thickness 0 makes a filled disc.</summary>
        private static Texture2D CircleTexture(int size, float thickness)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color32[size * size];
            float radius = size * .5f - 1f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(size * .5f, size * .5f));
                float alpha = thickness <= 0f ? Mathf.Clamp01(radius - d + .5f)
                    : Mathf.Clamp01(thickness * .5f - Mathf.Abs(d - (radius - thickness * .5f)) + .5f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private void OnDestroy()
        {
            if (dashColors != null) Destroy(dashColors);
            foreach (var boundary in captureBoundaryMeshes) Destroy(boundary);
            if (mapCamera != null) Destroy(mapCamera.gameObject);
            if (mapTexture != null)
            {
                mapTexture.Release();
                Destroy(mapTexture);
            }
        }
    }
}
