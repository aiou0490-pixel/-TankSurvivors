using UnityEngine;
using UnityEngine.InputSystem;

namespace TankSurvivors
{
    internal enum TankAction { DriveForward, DriveBack, SteerLeft, SteerRight, TurretLeft, TurretRight, GunUp, GunDown, Fire, Skill, MissionCommand, Count }

    /// <summary>Rebindable battle controls, stored in PlayerPrefs.</summary>
    internal static class TankBindings
    {
        private const string Prefix = "TankSurvivors.Key.";
        private static readonly Key[] Defaults =
        {
            Key.UpArrow, Key.DownArrow, Key.LeftArrow, Key.RightArrow, Key.A, Key.D, Key.W, Key.S, Key.F, Key.Space, Key.G
        };
        private static Key[] keys;

        /// <summary>Bumped whenever a binding changes, so cached labels know to refresh.</summary>
        internal static int Version { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            keys = null;
            names = null;
            Version++;
        }

        private static void Load()
        {
            if (keys != null) return;
            keys = new Key[(int)TankAction.Count];
            // Keep valid saved controls, including profiles that predate MissionCommand.
            for (int i = 0; i < keys.Length; i++)
            {
                var saved = (Key)PlayerPrefs.GetInt(Prefix + (TankAction)i, (int)Key.None);
                if (CanBind(saved) && System.Array.IndexOf(keys, saved) < 0) keys[i] = saved;
            }
            for (int i = 0; i < keys.Length; i++)
                if (keys[i] == Key.None && System.Array.IndexOf(keys, Defaults[i]) < 0) keys[i] = Defaults[i];

            bool repaired = false;
            for (int i = 0; i < keys.Length; i++)
            {
                if (keys[i] == Key.None)
                    keys[i] = System.Array.Find(Defaults, key => System.Array.IndexOf(keys, key) < 0);
                string pref = Prefix + (TankAction)i;
                if (PlayerPrefs.GetInt(pref, (int)Defaults[i]) == (int)keys[i]) continue;
                PlayerPrefs.SetInt(pref, (int)keys[i]);
                repaired = true;
            }
            if (repaired) PlayerPrefs.Save();
        }

        internal static Key Get(TankAction action)
        {
            Load();
            return keys[(int)action];
        }

        private static bool CanBind(Key key) => key != Key.None && System.Enum.IsDefined(typeof(Key), key)
            && key is not (Key.M or Key.H or Key.R or Key.E or Key.Escape or Key.Enter or Key.NumpadEnter
                or Key.LeftShift or Key.RightShift or Key.Digit1 or Key.Digit2 or Key.Digit3 or Key.Digit4 or Key.Digit5);

        internal static bool Set(TankAction action, Key key)
        {
            if (!CanBind(key)) return false;
            Load();
            // A key can only drive one action: swap with whatever used it before.
            for (int i = 0; i < keys.Length; i++)
                if (keys[i] == key && i != (int)action)
                {
                    keys[i] = keys[(int)action];
                    PlayerPrefs.SetInt(Prefix + (TankAction)i, (int)keys[i]);
                }
            keys[(int)action] = key;
            Version++;
            PlayerPrefs.SetInt(Prefix + action, (int)key);
            PlayerPrefs.Save();
            return true;
        }

        internal static void ResetDefaults()
        {
            for (int i = 0; i < Defaults.Length; i++) PlayerPrefs.SetInt(Prefix + (TankAction)i, (int)Defaults[i]);
            PlayerPrefs.Save();
            keys = null;
            Version++;
        }

        internal static bool Held(TankAction action)
        {
            var keyboard = Keyboard.current;
            var key = Get(action);
            return keyboard != null && key != Key.None && keyboard[key].isPressed;
        }

        internal static bool Pressed(TankAction action)
        {
            var keyboard = Keyboard.current;
            var key = Get(action);
            return keyboard != null && key != Key.None && keyboard[key].wasPressedThisFrame;
        }

        /// <summary>The key pressed this frame (for rebinding), or Key.None.</summary>
        internal static Key PressedThisFrame()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return Key.None;
            foreach (var control in keyboard.allKeys)
                if (control != null && control.wasPressedThisFrame && control.keyCode != Key.Escape) return control.keyCode;
            return Key.None;
        }

        internal static string Label(TankAction action) => action switch
        {
            TankAction.DriveForward => (TankGui.Ko ? "전진" : "Drive forward"),
            TankAction.DriveBack => (TankGui.Ko ? "후진" : "Reverse"),
            TankAction.SteerLeft => (TankGui.Ko ? "좌회전" : "Steer left"),
            TankAction.SteerRight => (TankGui.Ko ? "우회전" : "Steer right"),
            TankAction.TurretLeft => (TankGui.Ko ? "포탑 왼쪽" : "Turret left"),
            TankAction.TurretRight => (TankGui.Ko ? "포탑 오른쪽" : "Turret right"),
            TankAction.GunUp => (TankGui.Ko ? "각도 올리기" : "Gun up"),
            TankAction.GunDown => (TankGui.Ko ? "각도 내리기" : "Gun down"),
            TankAction.Fire => (TankGui.Ko ? "발사" : "Fire"),
            TankAction.Skill => (TankGui.Ko ? "전차 스킬" : "Tank skill"),
            _ => (TankGui.Ko ? "작전 명령" : "Mission command")
        };

        private static string[] names;
        private static int namesVersion = -1;

        /// <summary>Display name of the bound key, cached until a binding changes (the HUD asks every frame).</summary>
        internal static string KeyName(TankAction action)
        {
            if (names == null || namesVersion != Version)
            {
                names ??= new string[(int)TankAction.Count];
                for (int i = 0; i < names.Length; i++)
                    names[i] = Get((TankAction)i) switch
                    {
                        Key.UpArrow => "UP", Key.DownArrow => "DOWN", Key.LeftArrow => "LEFT", Key.RightArrow => "RIGHT",
                        var other => other.ToString().ToUpperInvariant()
                    };
                namesVersion = Version;
            }
            return names[(int)action];
        }
    }
}
