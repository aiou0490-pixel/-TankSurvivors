using System.Collections.Generic;
using UnityEngine;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        [SerializeField] private GameObject healPackPrefab;
        [SerializeField] private GameObject goldCoinPrefab;

        private const int HealAmount = 20;
        private float HealDropChance => health <= MaxHealth * .3f ? .30f : health < MaxHealth * .75f ? .20f : .10f;
        private const float PickupHeight = .52f;
        private const int MaxCachedItems = 64;
        private const float PickupLifetime = 25f;
        private const float PickupWarningTime = 4f;

        private struct Pickup
        {
            internal Transform Visual;
            internal Vector3 Anchor;
            internal bool IsHealPack;
            internal float ExpiresAt;
        }

        private readonly List<Pickup> pickups = new(64);
        private readonly Stack<Transform> healPackPool = new();
        private readonly Stack<Transform> goldCoinPool = new();
        private Transform pickupRoot;
        private int level, xp, goal, upgrades, gold;

        private void GrantKillReward(Vector3 position, int experience)
        {
            xp += experience;
            while (xp >= goal)
            {
                xp -= goal;
                goal += 2 + level / 2;
                level++;
                if (Owned(UpgradeId.Growth)) { maxHealthBonus += 3; Heal(3); }
                upgrades++;
                SetPointerCapture(false);
            }

            SpawnPickup(position, Random.value < HealDropChance);
        }

        private void SpawnPickup(Vector3 position, bool isHealPack)
        {
            var prefab = isHealPack ? healPackPrefab : goldCoinPrefab;
            if (prefab == null) return;

            if (pickupRoot == null)
            {
                pickupRoot = new GameObject("Battle pickups").transform;
                pickupRoot.SetParent(transform, false);
            }

            var pool = isHealPack ? healPackPool : goldCoinPool;
            var visual = pool.Count > 0 ? pool.Pop() : Instantiate(prefab, pickupRoot, false).transform;
            position.y = TankBattlefield.HeightAt(position) + PickupHeight;
            visual.SetPositionAndRotation(position, Quaternion.identity);
            visual.gameObject.SetActive(true);
            pickups.Add(new Pickup { Visual = visual, Anchor = position, IsHealPack = isHealPack, ExpiresAt = elapsed + PickupLifetime });
        }

        private void ClearPickups()
        {
            foreach (var pickup in pickups) ReturnPickup(pickup);
            pickups.Clear();
        }

        private void ReturnPickup(Pickup pickup)
        {
            pickup.Visual.gameObject.SetActive(false);
            var pool = pickup.IsHealPack ? healPackPool : goldCoinPool;
            if (pool.Count < MaxCachedItems)
                pool.Push(pickup.Visual);
            else
                Destroy(pickup.Visual.gameObject);
        }

        private void CollectPickups(float dt)
        {
            var target = tank.position + Vector3.up * PickupHeight;
            for (int i = pickups.Count - 1; i >= 0; i--)
            {
                var pickup = pickups[i];
                float timeLeft = pickup.ExpiresAt - elapsed;
                if (timeLeft <= 0f)
                {
                    ReturnPickup(pickup);
                    pickups.RemoveAt(i);
                    continue;
                }
                bool visible = timeLeft > PickupWarningTime || Mathf.FloorToInt(timeLeft * 8f) % 2 == 0;
                if (pickup.Visual.gameObject.activeSelf != visible) pickup.Visual.gameObject.SetActive(visible);
                bool canCollect = !pickup.IsHealPack || health < MaxHealth;
                float distance = (target - pickup.Anchor).sqrMagnitude;
                if (canCollect && distance < PickupReach * PickupReach && !TankBattlefield.LineBlocked(pickup.Anchor, target))
                {
                    if (distance <= 1.44f)
                    {
                        if (pickup.IsHealPack) health = CountRecovery(Mathf.Min(MaxHealth, health + HealAmount));
                        else
                        {
                            AwardGold(CoinValue + (Has(Evolution.Salvage) ? 1 : 0));
                            if (Has(Evolution.Pulse)) Heal(2);
                        }
                        sound?.Play(pickup.IsHealPack ? TankAudio.Sound.Heal : TankAudio.Sound.Coin, .5f);
                        ReturnPickup(pickup);
                        pickups.RemoveAt(i);
                        continue;
                    }

                    var towardsTank = new Vector3(target.x, pickup.Anchor.y, target.z);
                    pickup.Anchor = Vector3.MoveTowards(pickup.Anchor, towardsTank, 11f * dt);
                    pickup.Anchor.y = TankBattlefield.HeightAt(pickup.Anchor) + PickupHeight;
                    pickups[i] = pickup;
                }

                float sway = .09f * Mathf.Sin(elapsed * 3.8f + pickup.Anchor.x * .7f);
                pickup.Visual.SetPositionAndRotation(pickup.Anchor + Vector3.up * sway,
                    Quaternion.Euler(0f, elapsed * (pickup.IsHealPack ? 44f : 96f), pickup.IsHealPack ? 0f : 9f));
            }
        }
    }
}
