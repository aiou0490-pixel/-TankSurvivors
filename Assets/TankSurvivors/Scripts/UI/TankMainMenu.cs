using UnityEngine;
using static TankSurvivors.TankGui;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace TankSurvivors
{
    public sealed partial class TankMainMenu : MonoBehaviour
    {
        [SerializeField] private PlayerTankRig previewPrefab;
        [SerializeField] private GameObject hifumiPreviewPrefab, cherinoPreviewPrefab;
        [SerializeField] private Transform previewTurntable;
        [SerializeField] private Camera previewCamera;
        [SerializeField] private string battleScene = "DesertOutpost";
        [SerializeField] private string cityScene = "UrbanCrossroads";
        private int stageOption;
        [SerializeField] private string freightScene = "FreightTerminal";
        private bool stageTools;
        private bool UsingStageTools => Debug.isDebugBuild && stageTools;

        // Palette matched to the in-battle War Thunder-style HUD.
        private static readonly Color Background = new Color32(14, 17, 17, 255);
        private static readonly Color Panel = new Color32(30, 35, 35, 240);
        private static readonly Color Edge = new Color32(67, 72, 67, 255);
        private static readonly Color Ink = new Color32(245, 238, 222, 255);
        private static readonly Color Muted = new Color32(182, 184, 170, 255);
        private static readonly Color Amber = new Color32(255, 189, 71, 255);
        private static readonly Color WtGreenText = new Color32(115, 242, 115, 255);

        private RenderTexture preview;
        private AudioSource menuMusic;
        private GameObject toramaruModel, hifumiModel, cherinoModel;
        private bool choosing;
        private bool armory, animatePreview;
        private bool loading;
        private int selection;
        private Vector3 cameraRest;
        private Quaternion cameraFacing;
        private float previewSkillUntil;
        private GUIStyle title, subtitle, caption, copy, button, darkButton, card, centerButton;

        private bool hasCheckpoint, confirmingNewCampaign;
        private string savedScene;
        private TankCampaign.Stats savedStats;

        private void Start()
        {
            useGUILayout = false;
            TankCrewLink.Close();TankEndgame.Reset();
            TankCampaign.Configure(battleScene, cityScene, freightScene);
            TankCampaign.ClearProgress();
            var menuTrack = Resources.Load<AudioClip>("TankAudio/Decisions");
            if (menuTrack != null)
            {
                menuMusic = gameObject.AddComponent<AudioSource>();
                menuMusic.clip = menuTrack;
                menuMusic.loop = true;
                menuMusic.playOnAwake = false;
                menuMusic.spatialBlend = 0f;
                menuMusic.volume = .6f * TankAudio.MusicVolume;
                menuMusic.Play();
            }
            endlessAvailable = TankMeta.EndlessUnlocked;
            mode = endlessAvailable ? (int)TankEndgame.Mode.Endless : (int)TankEndgame.Mode.Campaign;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            selection = Mathf.Clamp(TankLoadout.Selection, 0, TankLoadout.Options.Length - 1);
            hasCheckpoint = TankSave.TryRead(out savedScene, out _, out savedStats);
            preview = new RenderTexture(960, 720, 24, RenderTextureFormat.ARGB32) { name = "Tank Preview" };
            preview.Create();
            previewCamera.targetTexture = preview;
            animatePreview = PlayerPrefs.GetInt("TankHUD.Motion") == 0;
            cameraRest = previewCamera.transform.position;
            cameraFacing = previewCamera.transform.rotation;
            toramaruModel = Instantiate(previewPrefab.gameObject, previewTurntable, false);
            if (hifumiPreviewPrefab != null)
                hifumiModel = Instantiate(hifumiPreviewPrefab, previewTurntable, false);
            if (cherinoPreviewPrefab != null)
                cherinoModel = Instantiate(cherinoPreviewPrefab, previewTurntable, false);
            if(toramaruModel)TankEndgame.Style(toramaruModel.transform,0);
            if(hifumiModel)TankEndgame.Style(hifumiModel.transform,1);
            if(cherinoModel)TankEndgame.Style(cherinoModel.transform,2);
            Select(selection);
        }

        private void OnDestroy()
        {
            if (menuMusic != null) menuMusic.Stop();
            if (preview == null) return;
            if (previewCamera != null) previewCamera.targetTexture = null;
            preview.Release();
            Destroy(preview);
        }

        private void Update()
        {
            if (loading || preview == null) return;
            bool showPreview = !confirmingNewCampaign && longPage == 0 && !armory;
            if (previewCamera.enabled != showPreview) previewCamera.enabled = showPreview;
            if (!armory) refundConfirm = false;
            if (confirmingNewCampaign)
            {
#if ENABLE_INPUT_SYSTEM
                var keys = Keyboard.current;
                if (keys == null) return;
                if (keys.escapeKey.wasPressedThisFrame || keys.nKey.wasPressedThisFrame) confirmingNewCampaign = false;
                else if (keys.yKey.wasPressedThisFrame) StartNewCampaign();
#elif ENABLE_LEGACY_INPUT_MANAGER
                if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.N)) confirmingNewCampaign = false;
                else if (Input.GetKeyDown(KeyCode.Y)) StartNewCampaign();
#endif
                return;
            }
            if (longPage != 0)
            {
                if (longPage == 4) TankCrewLink.Poll();
                return;
            }
            if (showPreview && animatePreview)
            {
                float pan = Mathf.Sin(Time.unscaledTime * .28f) * .26f;
                previewCamera.transform.SetPositionAndRotation(cameraRest + previewCamera.transform.right * pan,
                    cameraFacing * Quaternion.Euler(0f, -pan * 6f, 0f));
                previewTurntable.Rotate(0f, 19f * Time.unscaledDeltaTime, 0f, Space.Self);
            }
#if ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (armory)
            {
                if (keyboard.escapeKey.wasPressedThisFrame) armory = false;
                return;
            }
            if (keyboard.escapeKey.wasPressedThisFrame && choosing) choosing = false;
            else if (keyboard.enterKey.wasPressedThisFrame) Confirm();
            else if (choosing && (keyboard.upArrowKey.wasPressedThisFrame || keyboard.leftArrowKey.wasPressedThisFrame)) Select(selection - 1);
            else if (choosing && (keyboard.downArrowKey.wasPressedThisFrame || keyboard.rightArrowKey.wasPressedThisFrame)) Select(selection + 1);
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Escape) && choosing) choosing = false;
            else if (Input.GetKeyDown(KeyCode.Return)) Confirm();
            else if (choosing && (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.LeftArrow))) Select(selection - 1);
            else if (choosing && (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.RightArrow))) Select(selection + 1);
#endif
        }

        private void Select(int index)
        {
            int count = TankLoadout.Options.Length;
            selection = (index % count + count) % count;
            var model = TankLoadout.Options[selection].Model;
            bool showHifumi = model == TankModel.Hifumi && hifumiModel != null;
            bool showCherino = model == TankModel.Cherino && cherinoModel != null;
            toramaruModel.SetActive(!showHifumi && !showCherino);
            if (hifumiModel != null) hifumiModel.SetActive(showHifumi);
            if (cherinoModel != null) cherinoModel.SetActive(showCherino);
        }

        private void Confirm()
        {
            if (loading) return;
            if (!choosing)
            {
                choosing = true;
                return;
            }

            RequestNewCampaign();
        }

        private void RequestNewCampaign()
        {
            if (loading || confirmingNewCampaign) return;
            hasCheckpoint = TankSave.TryRead(out savedScene, out _, out savedStats);
            if (hasCheckpoint) confirmingNewCampaign = true;
            else StartNewCampaign();
        }

        private void StartNewCampaign()
        {
            if (loading) return;
            confirmingNewCampaign = false;
            bool fromOperations = longPage == 1;
            bool testStage = !fromOperations && UsingStageTools;
            TankEndgame.Current = TankEndgame.Mode.Campaign;
            TankEndgame.Difficulty = fromOperations ? difficulty : 0;
            TankEndgame.Seed = 0;
            TankLoadout.Selection = selection;
            loading = true;
            if (testStage && stageOption == 5)
            {
                TankCampaign.ClearProgress();
                UnityEngine.SceneManagement.SceneManager.LoadScene(TankCampaign.PlainsScene);
            }
            else if (testStage) TankCampaign.Start(stageOption < 2 ? 0 : stageOption < 4 ? 1 : 2,
                stageOption == 1 || stageOption == 3);
            else TankCampaign.Start(0);
        }

        private void ContinueCampaign()
        {
            if (loading || !TankSave.TryRead(out var scene, out int loadout, out var stats)) return;
            loading = true;
            TankLoadout.Selection = loadout;
            TankEndgame.Difficulty=TankEndgame.Get("checkpointDifficulty");
            TankCampaign.Resume(scene, stats);
        }

        private void StartTraining()
        {
            if (loading) return;
            TankLoadout.Selection = selection;
            loading = true;
            TankCampaign.ClearProgress();
            UnityEngine.SceneManagement.SceneManager.LoadScene(TankTrainingRange.SceneName);
        }

        private void OnGUI()
        {
            if (preview == null) return;
            InitializeStyles();
            Matrix4x4 previous = GUI.matrix;
            float scale = Mathf.Min(Screen.width / 1000f, Screen.height / 650f);
            float x = (Screen.width - 1000f * scale) * .5f;
            float y = (Screen.height - 650f * scale) * .5f;
            Fill(new Rect(0, 0, Screen.width, Screen.height), Background);
            GUI.matrix = Matrix4x4.TRS(new Vector3(x, y, 0), Quaternion.identity, new Vector3(scale, scale, 1));
            var option = TankLoadout.Options[selection];
            Color accent = choosing ? option.Accent : Amber;
            Fill(new Rect(46, 70, 908, 1), Edge);
            Label(new Rect(46, 27, 340, 26), "TANK SURVIVORS", caption, accent);
            Label(new Rect(250, 27, 300, 26), Loc("전차 생존전", "ARMORED SURVIVAL"), caption, WtGreenText);
            Fill(new Rect(46, 69, 120, 2), accent);
            Label(new Rect(744, 27, 210, 26), choosing && UsingStageTools ? StageOptionLabel : Loc("캠페인", "CAMPAIGN"), caption, Muted);
            if (confirmingNewCampaign)
            {
                DrawCheckpointPrompt();
                GUI.matrix = previous;
                return;
            }
            if (ActionButton(new Rect(535, 21, 168, 36), TankGui.Ko ? "한국어  /  EN" : "EN  /  한국어", Panel, centerButton)) TankGui.ToggleLanguage();
            if(longPage!=0)DrawLongMenu(accent);
            else if (armory) DrawArmory(accent);
            else if (choosing) DrawSelection(option, accent);
            else DrawHome(accent);
            GUI.matrix = previous;
        }

        private void DrawCheckpointPrompt()
        {
            Fill(new Rect(156, 175, 688, 274), Panel);
            Fill(new Rect(156, 175, 688, 3), Amber);
            Label(new Rect(186, 197, 628, 48), Loc("새 캠페인을 시작할까요?", "Start a new campaign?"), subtitle, Ink);
            string stage = TankCampaign.Label(TankCampaign.IndexOf(savedScene), savedScene);
            Label(new Rect(186, 269, 628, 32), Loc("현재 체크포인트", "Current checkpoint") + $"   {stage}  /  Lv {savedStats.Level}", copy, WtGreenText);
            Label(new Rect(186, 310, 628, 30), Loc("시작하면 이 체크포인트를 새 진행으로 덮어씁니다.", "Starting will replace this checkpoint with your new run."), copy, Ink);
            if (ActionButton(new Rect(186, 370, 248, 48), Loc("취소  [Esc]", "Cancel  [Esc]"), Edge, centerButton))
                confirmingNewCampaign = false;
            if (ActionButton(new Rect(452, 370, 362, 48), Loc("새 캠페인 시작  [Y]", "Start new campaign  [Y]"), Amber, darkButton))
                StartNewCampaign();
        }

        private string StageOptionLabel => stageOption switch
        {
            1 => Loc("설원 전초기지", "WINTER OUTPOST"),
            2 => Loc("도심 교차로", "URBAN CROSSROADS"),
            3 => Loc("철도 지구", "RAIL DISTRICT"),
            4 => Loc("폐쇄 항구", "CLOSED HARBOR"),
            5 => Loc("평원 중계소", "PLAINS RELAY"),
            _ => Loc("사막 전초기지", "DESERT OUTPOST")
        };

        private static void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void DrawHome(Color accent)
        {
            if(ActionButton(new Rect(475,533,479,41),TankGui.Ko?"특수 작전 · 전차 기록":"SPECIAL OPERATIONS / SERVICE RECORD",Panel,centerButton))longPage=1;
            DrawPreview(new Rect(475, 105, 479, 409), accent);
            Label(new Rect(46, 154, 400, 28), Loc("생존 모드", "SURVIVAL"), caption, accent);
            Label(new Rect(42, 193, 425, 94), "TANK", title, Ink);
            Label(new Rect(42, 272, 425, 96), "SURVIVORS", title, Ink);
            Label(new Rect(46, 390, 398, 30), Loc("몰려오는 전차 부대를 상대로 살아남으세요.", "Survive the incoming tank waves."), copy, Muted);
            if (hasCheckpoint)
            {
                string where = TankCampaign.Label(TankCampaign.IndexOf(savedScene), savedScene);
                if (ActionButton(new Rect(46, 424, 412, 34), (TankGui.Ko ? $"이어하기   {where}  /  Lv {savedStats.Level}" : $"CONTINUE   {where}  /  Lv {savedStats.Level}"), WtGreenText, darkButton)) ContinueCampaign();
            }
            if (ActionButton(new Rect(46, 465, 235, 53), Loc("전차 선택", "CHOOSE TANK"), accent, darkButton)) Confirm();
            if (ActionButton(new Rect(293, 465, 165, 53), Loc("훈련장", "TRAINING RANGE"), Muted, centerButton)) StartTraining();
            if (ActionButton(new Rect(46, 533, 168, 38), Loc("게임 종료", "QUIT GAME"), Panel, centerButton)) QuitGame();
            if (ActionButton(new Rect(229, 533, 229, 38), (TankGui.Ko ? $"무기고  ({TankMeta.Medals})" : $"ARMORY  ({TankMeta.Medals})"), Panel, centerButton)) armory = true;
        }

        /// <summary>Spend medals earned in runs on permanent perks; shows the best records.</summary>
        private void DrawArmory(Color accent)
        {
            Label(new Rect(46, 100, 600, 44), Loc("무기고", "Armory"), subtitle, Ink);
            Label(new Rect(46, 148, 908, 26), (TankGui.Ko ? $"메달  {TankMeta.Medals}        최고 기록  {TankMeta.BestKills}대 격파 / {TankMeta.BestStage}단계        캠페인 완료  {TankMeta.Clears}회" : $"MEDALS  {TankMeta.Medals}        BEST  {TankMeta.BestKills} kills  /  stage {TankMeta.BestStage}        CAMPAIGN CLEARS  {TankMeta.Clears}"), caption, accent);
            for (int i = 0; i < (int)TankMeta.Perk.Count; i++)
            {
                var perk = (TankMeta.Perk)i;
                var row = new Rect(46, 180 + i * 55, 908, 51);
                Fill(row, Panel);
                Fill(new Rect(row.x, row.y, 3, row.height), accent);
                Label(new Rect(row.x + 18, row.y + 10, 400, 26), TankMeta.Title(perk), button, Ink);
                Label(new Rect(row.x + 18, row.y + 29, 560, 20), TankMeta.Describe(perk), caption, Muted);
                int rank = TankMeta.Rank(perk), max = TankMeta.MaxRank(perk);
                for (int r = 0; r < max; r++)
                    Fill(new Rect(row.x + 590 + r * 22, row.y + 30, 16, 12), r < rank ? accent : Edge);
                bool maxed = rank >= max;
                bool affordable = TankMeta.Unlocked(perk) && !maxed && TankMeta.Medals >= TankMeta.Cost(perk);
                string label = !TankMeta.Unlocked(perk)?Loc("선행 강화 필요", "LOCKED"):maxed ? Loc("최대 단계", "MAXED") : (TankGui.Ko ? $"강화  {TankMeta.Cost(perk)}" : $"UPGRADE  {TankMeta.Cost(perk)}");
                if (ActionButton(new Rect(row.xMax - 176, row.y + 5, 160, 40), label, affordable ? accent : Edge, affordable ? darkButton : centerButton) && affordable)
                    TankMeta.Buy(perk);
            }
            if(ActionButton(new Rect(500,560,454,44),refundConfirm?Loc("확인 · 투자 메달 전액 반환", "Confirm full refund"):Loc("투자 초기화", "Reset investments"),Panel,centerButton)){if(refundConfirm)TankMeta.Refund();refundConfirm=!refundConfirm;}
            Label(new Rect(46, 528, 908, 22), Loc("8대 격파마다 메달 1개, 단계 첫 완료 시 4개를 받습니다. 난이도와 캠페인 완주 보너스가 적용됩니다.", "Earn 1 medal per 8 kills and 4 per first stage clear. Difficulty and campaign completion award bonuses."), caption, Muted);
            if (ActionButton(new Rect(46, 560, 140, 44), Loc("뒤로", "BACK"), Panel, centerButton)) armory = false;
        }

        private void DrawSelection(TankLoadout option, Color accent)
        {
            Label(new Rect(46, 107, 375, 44), Loc("전차 선택", "Choose your tank"), subtitle, Ink);
            DrawPreview(new Rect(405, 105, 549, 409), accent);
            for (int i = 0; i < TankLoadout.Options.Length; i++)
            {
                TankLoadout candidate = TankLoadout.Options[i];
                var row = new Rect(46, 161 + i * 72, 331, 64);
                Fill(row, i == selection ? new Color32(52, 57, 51, 255) : Panel);
                Fill(new Rect(row.x, row.y, 3, row.height), i == selection ? candidate.Accent : Edge);
                if (GUI.Button(row, GUIContent.none, card)) Select(i);
                Label(new Rect(row.x + 18, row.y + 12, 300, 26), candidate.Name, button, Ink);
                Label(new Rect(row.x + 18, row.y + 37, 300, 20), TankGui.Ko ? (i == 0 ? "균형형" : i == 1 ? "기동형" : "화력형") : candidate.Role, caption, candidate.Accent);
            }

            if (Debug.isDebugBuild)
            {
                string mode = UsingStageTools ? Loc("개발 도구 활성화  /  스테이지 선택", "DEV TOOLS ON  /  SELECT STAGE") : Loc("개발 도구  /  스테이지 선택", "DEV TOOLS  /  SELECT STAGE");
                if (ActionButton(new Rect(46, 388, 331, 27), mode, UsingStageTools ? accent : Panel,
                        UsingStageTools ? darkButton : button))
                    stageTools = !stageTools;
            }

            if (UsingStageTools)
            {
                DrawStageOption(new Rect(46, 421, 158, 36), Loc("1-1  사막", "1-1  Desert"), 0, accent);
                DrawStageOption(new Rect(219, 421, 158, 36), Loc("1-2  설원", "1-2  Winter"), 1, accent);
                DrawStageOption(new Rect(46, 463, 158, 36), Loc("2-1  교차로", "2-1  Crossroads"), 2, accent);
                DrawStageOption(new Rect(219, 463, 158, 36), Loc("2-2  철도 지구", "2-2  Rail District"), 3, accent);
                DrawStageOption(new Rect(46, 505, 158, 36), Loc("1-3  평원 중계소", "1-3  Plains Relay"), 5, accent);
                DrawStageOption(new Rect(219, 505, 158, 36), Loc("3  폐쇄 항구", "3  Closed Harbor"), 4, accent);
            }
            else
            {
                Label(new Rect(46, 429, 331, 30), Loc("1단계 · 사막, 설원 또는 평원", "Stage 1: Desert, Winter or Plains"), copy, Ink);
                Label(new Rect(46, 465, 331, 24), Loc("다음 단계에서도 강화가 유지됩니다.", "Keep your upgrades between stages."), caption, Muted);
            }
            Label(new Rect(407, 523, 547, 29), TankGui.Ko ? selection switch
            {
                0 => "주변 적 1대당 피해 6% 감소 (최대 30%) · 연막",
                1 => "속도에 비례해 충돌 피해 증가 · 돌진",
                _ => "체력 +20, 네 번째 일반 공격 피해 2배 · 일제사격"
            } : selection switch { 0 => "6% less damage per nearby enemy (max 30%) · Smoke", 1 => "Faster movement boosts impact damage · Dash", _ => "+20 HP, double damage every fourth shot · Salvo" }, copy, Ink);
            string stats = (TankGui.Ko ? $"속도  {option.Speed:0.0}     장전  {option.FireInterval:0.00}초     피해  {option.Damage}" : $"Speed  {option.Speed:0.0}     Reload  {option.FireInterval:0.00}s     Damage  {option.Damage}");
            Label(new Rect(407, 555, 547, 25), stats, caption, Muted);
            if(ActionButton(new Rect(597,589,215,34),TankGui.Ko?"스킬 미리보기":"PREVIEW SKILL",Panel,centerButton)) previewSkillUntil=Time.unscaledTime+1.6f;
            if (ActionButton(new Rect(407, 589, 177, 34), Loc("훈련장", "TRAINING RANGE"), Panel, centerButton)) StartTraining();
            if (ActionButton(new Rect(46, 555, 110, 47), Loc("뒤로", "BACK"), Panel, centerButton)) choosing = false;
            if (ActionButton(new Rect(171, 555, 206, 47), UsingStageTools ? Loc("테스트 시작", "TEST STAGE") : Loc("캠페인 시작", "START CAMPAIGN"), accent, darkButton)) Confirm();
        }

        private void DrawStageOption(Rect bounds, string name, int index, Color accent)
        {
            Fill(bounds, stageOption == index ? new Color32(52, 57, 51, 255) : Panel);
            Fill(new Rect(bounds.x, bounds.yMax - 2, bounds.width, 2), stageOption == index ? accent : Edge);
            if (GUI.Button(bounds, GUIContent.none, card)) stageOption = index;
            Label(new Rect(bounds.x + 10, bounds.y + 10, bounds.width - 14, 23), name, caption, Ink);
        }

        private void DrawPreview(Rect bounds, Color accent)
        {
            Fill(bounds, Panel);
            GUI.DrawTexture(new Rect(bounds.x + 1, bounds.y + 1, bounds.width - 2, bounds.height - 2), preview, ScaleMode.ScaleAndCrop, false);
            if (Event.current.type==EventType.MouseDrag && Event.current.button==0 && bounds.Contains(Event.current.mousePosition)) {
                previewTurntable.Rotate(0,-Event.current.delta.x*.9f,0);Event.current.Use();
            }
            float p=1-(previewSkillUntil-Time.unscaledTime)/1.6f;
            if (choosing && p>=0 && p<1) {
                for (int i=-3;i<=3;i++) {
                    float x=bounds.center.x+i*(selection==2?36*p:12);
                    float y=bounds.center.y-(selection==0?Mathf.Sin(i*2+p*3)*18:100*p);
                    float w=selection==0?22+55*p:5;
                    Fill(new Rect(x-w/2,y,w,selection==0?w:15),new Color(accent.r,accent.g,accent.b,(1-p)*.75f));
                }
            }
            Fill(new Rect(bounds.x, bounds.y, bounds.width, 1), Edge);
            Fill(new Rect(bounds.x, bounds.yMax - 2, bounds.width, 2), accent);
        }

        private static bool ActionButton(Rect bounds, string label, Color color, GUIStyle style)
        {
            Fill(bounds, bounds.Contains(Event.current.mousePosition) ? Color.Lerp(color, Color.white, .13f) : color);
            return GUI.Button(bounds, label, style);
        }

        private static void Label(Rect bounds, string value, GUIStyle style, Color color)
        {
            Color previous = GUI.contentColor;
            GUI.contentColor = color;
            GUI.Label(bounds, value, style);
            GUI.contentColor = previous;
        }


        private void InitializeStyles()
        {
            if (title != null) return;
            title = new GUIStyle(GUI.skin.label) { font = TankGui.UiFont, fontSize = 64, fontStyle = FontStyle.Bold};
            subtitle = new GUIStyle(GUI.skin.label) { font = TankGui.UiFont, fontSize = 32, fontStyle = FontStyle.Bold};
            caption = new GUIStyle(GUI.skin.label) { font = TankGui.UiFont, fontSize = 15, fontStyle = FontStyle.Bold};
            copy = new GUIStyle(GUI.skin.label) { font = TankGui.UiFont, fontSize = 19};
            card = new GUIStyle();
            button = new GUIStyle(GUI.skin.label) { font = TankGui.UiFont, fontSize = 19, fontStyle = FontStyle.Bold};
            var inkButton = new GUIStyle(button) {alignment = TextAnchor.MiddleCenter};
            centerButton = inkButton;
            darkButton = new GUIStyle(inkButton) {normal = {textColor = Background}, hover = {textColor = Background}, active = {textColor = Background}};
        }
    }
}
