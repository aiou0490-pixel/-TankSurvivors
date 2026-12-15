using UnityEngine;

namespace TankSurvivors
{
    internal enum TankModel { Toramaru, Hifumi, Cherino }

    internal sealed class TankLoadout
    {
        internal static readonly TankLoadout[] Options =
        {
            new("Toramaru", "Balanced", "Steady fire and handling. Skill: Smoke screen (enemies lose the lock).", 9f, .72f, 1, TankModel.Toramaru, new Color32(232, 178, 102, 255)),
            new("Hifumi's Crusader", "Mobility", "Fast acceleration with a longer reload. Skill: Dash (shell-proof ramming charge).", 11f, .9f, 1, TankModel.Hifumi, new Color32(146, 212, 184, 255)),
            new("Cherino - Purge No. 1", "Heavy firepower", "Slow but heavily armored (+20 HP). Heavy shell damage. Skill: Salvo (7-shell fan).",
                7.4f, 1f, 2, TankModel.Cherino, new Color32(242, 128, 135, 255))
        };

        internal static int Selection { get; set; }
        internal static TankLoadout Selected => Options[Mathf.Clamp(Selection, 0, Options.Length - 1)];

        internal readonly string Name;
        internal readonly string Role;
        internal readonly string Description;
        internal readonly float Speed;
        internal readonly float FireInterval;
        internal readonly int Damage;
        internal readonly TankModel Model;
        internal readonly Color Accent;

        private TankLoadout(string name, string role, string description, float speed,
            float fireInterval, int damage, TankModel model, Color accent)
        {
            Name = name;
            Role = role;
            Description = description;
            Speed = speed;
            FireInterval = fireInterval;
            Damage = damage;
            Model = model;
            Accent = accent;
        }

    }
}
