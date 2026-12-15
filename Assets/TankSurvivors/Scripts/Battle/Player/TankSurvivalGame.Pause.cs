using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        private const string VolumeSetting = "TankSurvivors.MasterVolume";
        private const string FullscreenSetting = "TankSurvivors.Fullscreen";
        private bool paused, pauseSettings, captureBeforePause, pauseMenuConfirm;
        private float timeScaleBeforePause;
        private GUIStyle pauseTitle, pauseLabel, pauseButton, pauseKeyButton, pauseKeyLabel;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplySavedSettings()
        {
            AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeSetting, 1f));
#if !UNITY_EDITOR
            if (PlayerPrefs.HasKey(FullscreenSetting))
                Screen.fullScreen = PlayerPrefs.GetInt(FullscreenSetting) != 0;
#endif
        }

        private bool pauseControls;
        private int rebinding = -1;
        private bool reservedKeyPressed;

        private const string ControlsSeenKey = "TankSurvivors.ControlsSeen.v1";
        private bool helpOpen, firstControls;
        private float helpHintUntil;

        private void OpenControlsHelp(bool first)
        {
            if (paused) return;
            PauseBattle();
            helpOpen = true;
            firstControls = first;
        }

        private void CloseControlsHelp()
        {
            if (!helpOpen) return;
            if (firstControls)
            {
                PlayerPrefs.SetInt(ControlsSeenKey, 1);
                PlayerPrefs.Save();
            }
            else helpHintUntil = 0f;
            ResumeBattle();
        }

        private bool HandlePause()
        {
            if (helpOpen)
            {
                if (Pressed(KeyCode.H) || Pressed(KeyCode.Escape) || Pressed(KeyCode.Return))
                    CloseControlsHelp();
                return true;
            }
            if (!paused && health > 0 && !stageCleared && !FieldOpen && upgrades == 0
                && Pressed(KeyCode.H))
            {
                OpenControlsHelp(false);
                return true;
            }
            if (!Pressed(KeyCode.Escape)) return paused;

            if (rebinding >= 0) rebinding = -1;
            else if (pauseControls) pauseControls = false;
            else if (pauseSettings) ClosePauseSettings();
            else if (paused) ResumeBattle();
            else PauseBattle();
            return true;
        }

        private void PauseBattle()
        {
            if (paused) return;
            paused = true;
            pauseMenuConfirm = false;
            AudioListener.pause = true;
            timeScaleBeforePause = Time.timeScale;
            captureBeforePause = capturePointer;
            Time.timeScale = 0f;
            SetPointerCapture(false);
        }

        private void ResumeBattle()
        {
            RestoreTimeScale();
            SetPointerCapture(captureBeforePause && upgrades == 0 && health > 0 && !stageCleared);
        }

        private void RestoreTimeScale()
        {
            if (!paused) return;
            if (pauseSettings) ClosePauseSettings();
            helpOpen = firstControls = false;
            paused = false;
            AudioListener.pause = false;
            Time.timeScale = timeScaleBeforePause;
        }

        private void ClosePauseSettings()
        {
            pauseSettings = false;
            pauseControls = false;
            rebinding = -1;
            PlayerPrefs.Save();
        }

        private void DrawPauseMenu()
        {
            if (pauseTitle == null)
            {
                pauseTitle = new GUIStyle(GUI.skin.label)
                { font = TankGui.UiFont, 
                    fontSize = 27, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color(.95f, .96f, .95f) }
                };
                pauseLabel = new GUIStyle(GUI.skin.label) { font = TankGui.UiFont,  fontSize = 17, normal = { textColor = Color.white } };
                pauseButton = TankGui.FlatButton(17);
                pauseKeyButton = TankGui.FlatButton(13);
                pauseKeyLabel = new GUIStyle(pauseLabel) { fontSize = 14 };
            }
            var previous = GUI.matrix;
            var color = GUI.color;
            GUI.color = new Color(.018f, .032f, .045f, .72f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            float panelWidth = pauseControls ? 460f : 354f;
            float panelHeight = pauseControls ? 407f : pauseSettings ? 490f : 260f;
            float scale = Mathf.Min(Screen.width / 640f, Screen.height / (pauseSettings ? 515f : 420f));
            GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - panelWidth * scale) * .5f,
                (Screen.height - panelHeight * scale) * .5f, 0f), Quaternion.identity, new Vector3(scale, scale, 1f));
            GUI.color = new Color(.04f, .05f, .05f, .94f);
            GUI.DrawTexture(new Rect(0f, 0f, panelWidth, panelHeight), Texture2D.whiteTexture);
            GUI.color = new Color(1f, .74f, .28f);
            GUI.DrawTexture(new Rect(0f, 0f, panelWidth, 2f), Texture2D.whiteTexture);
            GUI.color = color;
            GUI.Label(new Rect(20f, 10f, panelWidth - 40f, 44f), pauseControls ? L("조작 설정", "CONTROLS") : pauseSettings ? L("설정", "SETTINGS") : L("일시정지", "PAUSED"), pauseTitle);

            if (pauseControls) DrawControlsSettings(panelWidth);
            else if (pauseSettings) DrawPauseSettings();
            else
            {
                if (GUI.Button(new Rect(35f, 68f, 284f, 44f), L("계속하기", "RESUME"), pauseButton)) ResumeBattle();
                if (GUI.Button(new Rect(35f, 123f, 284f, 44f), L("설정", "SETTINGS"), pauseButton)) pauseSettings = true;
                if (GUI.Button(new Rect(35f, 178f, 284f, 44f), pauseMenuConfirm ? L("메뉴로 돌아갈까요?", "CONFIRM: QUIT RUN") : L("메인 메뉴", "MAIN MENU"), pauseButton))
                {
                    if (pauseMenuConfirm) ReturnToMenu();
                    else pauseMenuConfirm = true;
                }
            }
            GUI.matrix = previous;
        }

        private float displayScale=1f, displayAlpha=1f;
        private bool reducedMotion;
        private void DrawDisplayOptions()
        {
            var scale=VolumeSlider(296,L("HUD 크기","HUD scale"),displayScale,.75f);
            var alpha=VolumeSlider(345,L("HUD 불투명도","HUD opacity"),displayAlpha,.4f);
            bool motion=GUI.Toggle(new Rect(35,399,156,30),reducedMotion,L("화면 흔들림 줄이기","Reduce motion"));
            if (!Mathf.Approximately(scale,displayScale) || !Mathf.Approximately(alpha,displayAlpha) || motion!=reducedMotion) {
                displayScale=scale;displayAlpha=alpha;reducedMotion=motion;
                PlayerPrefs.SetFloat("TankHUD.Scale",scale);PlayerPrefs.SetFloat("TankHUD.Alpha",alpha);PlayerPrefs.SetInt("TankHUD.Motion",motion?1:0);
            }
            var names=QualitySettings.names;
            if (names.Length>0 && GUI.Button(new Rect(194,396,125,33),names[QualitySettings.GetQualityLevel()])) {
                int q=(QualitySettings.GetQualityLevel()+1)%names.Length;
                QualitySettings.SetQualityLevel(q);PlayerPrefs.SetInt("TankHUD.Quality",q);
            }
        }
        private float VolumeSlider(float y, string label, float value, float min=0f)
        {
            GUI.Label(new Rect(35f, y, 280f, 24f), $"{label}   {Mathf.RoundToInt(value * 100f)}%", pauseLabel);
            return GUI.HorizontalSlider(new Rect(37f, y + 28f, 280f, 20f), value, min, 1f);
        }

        private void DrawPauseSettings()
        {
            float master = AudioListener.volume;
            float nextMaster = VolumeSlider(56f, L("전체 음량", "MASTER"), master);
            if (!Mathf.Approximately(master, nextMaster))
            {
                AudioListener.volume = nextMaster;
                PlayerPrefs.SetFloat(VolumeSetting, nextMaster);
            }
            float sfx = TankAudio.SfxVolume;
            float nextSfx = VolumeSlider(106f, L("효과음", "EFFECTS"), sfx);
            if (!Mathf.Approximately(sfx, nextSfx)) TankAudio.SfxVolume = nextSfx;
            float musicVolume = TankAudio.MusicVolume;
            float nextMusic = VolumeSlider(156f, L("음악", "MUSIC"), musicVolume);
            if (!Mathf.Approximately(musicVolume, nextMusic)) TankAudio.MusicVolume = nextMusic;

            bool fullscreen = PlayerPrefs.GetInt(FullscreenSetting, Screen.fullScreen ? 1 : 0) != 0;
            if (GUI.Button(new Rect(35f, 212f, 284f, 36f), fullscreen ? L("화면   전체 화면", "DISPLAY   FULLSCREEN") : L("화면   창 모드", "DISPLAY   WINDOWED"), pauseButton))
            {
                PlayerPrefs.SetInt(FullscreenSetting, fullscreen ? 0 : 1);
#if !UNITY_EDITOR
                Screen.fullScreen = !fullscreen;
#endif
            }
            if (GUI.Button(new Rect(35f, 256f, 284f, 36f), L("조작 설정", "CONTROLS"), pauseButton)) pauseControls = true;
            DrawDisplayOptions();
            if (GUI.Button(new Rect(35f, 439f, 284f, 40f), L("뒤로", "BACK"), pauseButton)) ClosePauseSettings();
        }

        /// <summary>Key rebinding: click an action, then press the new key (Esc cancels).</summary>
        private void DrawControlsSettings(float width)
        {
            if (rebinding >= 0)
            {
                var key = TankBindings.PressedThisFrame();
                if (key != UnityEngine.InputSystem.Key.None)
                {
                    reservedKeyPressed = !TankBindings.Set((TankAction)rebinding, key);
                    if (!reservedKeyPressed) rebinding = -1;
                }
            }
            for (int i = 0; i < (int)TankAction.Count; i++)
            {
                float y = 54f + i * 27f;
                var action = (TankAction)i;
                GUI.Label(new Rect(30f, y, 220f, 24f), TankBindings.Label(action), pauseKeyLabel);
                string keyName = TankBindings.KeyName(action);
                if (rebinding == i)
                    keyName = reservedKeyPressed ? L("고정 키 · 다른 키 입력", "Reserved · try another") : L("키를 누르세요", "Press a key...");
                if (GUI.Button(new Rect(width - 200f, y, 170f, 24f), keyName, pauseKeyButton))
                {
                    rebinding = i;
                    reservedKeyPressed = false;
                }
            }
            if (GUI.Button(new Rect(30f, 361f, 190f, 34f), L("기본값 복원", "RESET DEFAULTS"), pauseButton))
            {
                TankBindings.ResetDefaults();
                rebinding = -1;
            }
            if (GUI.Button(new Rect(width - 200f, 361f, 170f, 34f), L("뒤로", "BACK"), pauseButton))
            {
                pauseControls = false;
                rebinding = -1;
            }
        }

        private bool capturePointer;

        private void OnDisable()
        {
            RestoreTimeScale();
            StopShiftDash();
            if (capturePointer) SetPointerCapture(false);
        }

        private void SetPointerCapture(bool captured)
        {
            capturePointer = captured;
            Cursor.lockState = captured ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !captured;
        }

        private static bool Pressed(KeyCode key)
        {
#if ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            if (keyboard == null) return false;
            return key switch
            {
                KeyCode.Alpha1 => keyboard.digit1Key.wasPressedThisFrame,
                KeyCode.Alpha2 => keyboard.digit2Key.wasPressedThisFrame,
                KeyCode.Alpha3 => keyboard.digit3Key.wasPressedThisFrame,
                KeyCode.R => keyboard.rKey.wasPressedThisFrame,
                KeyCode.Return => keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame,
                KeyCode.M => keyboard.mKey.wasPressedThisFrame,
                KeyCode.E => keyboard.eKey.wasPressedThisFrame,
                KeyCode.F => keyboard.fKey.wasPressedThisFrame,
                KeyCode.H => keyboard.hKey.wasPressedThisFrame,
                KeyCode.Space => keyboard.spaceKey.wasPressedThisFrame,
                KeyCode.Alpha4 => keyboard.digit4Key.wasPressedThisFrame,
                KeyCode.Alpha5 => keyboard.digit5Key.wasPressedThisFrame,
                KeyCode.Escape => keyboard.escapeKey.wasPressedThisFrame,
                _ => false
            };
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(key);
#else
            return false;
#endif
        }
    }
}
