using System.Collections.Generic;
using UnityEngine;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        [SerializeField] private GameObject supplyHelicopterPrefab, supplyCratePrefab;

        private const float SupplyMinInterval = 60f;
        private const float SupplyMaxInterval = 120f;
        private const float SupplyAltitude = 28f;
        private const float SupplyFlightDistance = 112f;
        private const float SupplyFlightSpeed = 19f;
        private const float SupplyDescent = 7.5f;
        private const float CrateHeight = .46f;

        private readonly List<SupplyDrop> supplyDrops = new();
        private Transform supplyFlight, supplyRotor;
        private Vector3 supplyTarget, supplyDirection;
        private float nextSupplyCall, supplyProgress, supplyArrivalUntil;
        private bool SupplyArrival => elapsed < supplyArrivalUntil;
        private bool releasedSupply;

        private struct SupplyDrop
        {
            internal Transform Root, Canopy;
            internal Vector3 Landing;
            internal float Height;
            internal bool Landed;
        }

        private string SupplyStatus
        {
            get
            {
                if (supplyHelicopterPrefab == null || supplyCratePrefab == null) return null;
                if (supplyFlight != null && !releasedSupply) return L("보급 접근 중", "SUPPLY INBOUND");
                if (supplyDrops.Count > 0 && !supplyDrops[^1].Landed) return L("보급품 낙하 중", "SUPPLY DESCENDING");
                return supplyDrops.Count > 0 ? L("보급품 착지", "SUPPLY ON GROUND") : null;
            }
        }

        private void ResetSupply()
        {
            if (supplyFlight != null) Destroy(supplyFlight.gameObject);
            supplyFlight = supplyRotor = null;
            foreach (var drop in supplyDrops) Destroy(drop.Root.gameObject);
            supplyDrops.Clear();
            releasedSupply = false;
            supplyProgress = 0f;
            supplyArrivalUntil = 0f;
            nextSupplyCall = Random.Range(SupplyMinInterval, SupplyMaxInterval);
        }

        private bool TryCallSupply()
        {
            if (elapsed < nextSupplyCall || supplyFlight != null || supplyHelicopterPrefab == null
                || supplyCratePrefab == null || !TryFindSupplyZone(out supplyTarget)) return false;

            var heading = Vector3.ProjectOnPlane(tank.forward, Vector3.up).normalized;
            supplyDirection = new Vector3(heading.z, 0f, -heading.x);
            var entry = supplyTarget - supplyDirection * (SupplyFlightDistance * .5f) + Vector3.up * SupplyAltitude;
            supplyFlight = Instantiate(supplyHelicopterPrefab, entry,
                Quaternion.LookRotation(supplyDirection), transform).transform;
            supplyRotor = supplyFlight.Find("Supply Rotor");
            supplyProgress = 0f;
            releasedSupply = false;
            nextSupplyCall = elapsed + Random.Range(SupplyMinInterval, SupplyMaxInterval);
            return true;
        }

        private bool TryFindSupplyZone(out Vector3 landing)
        {
            var heading = Vector3.ProjectOnPlane(tank.forward, Vector3.up).normalized;
            for (int i = 0; i < 10; i++)
            {
                float angle = i == 9 ? 0f : ((i + 1) / 2) * 37f * (i % 2 == 0 ? -1f : 1f);
                float range = i == 9 ? 0f : 12f;
                var p = ClampToArena(tank.position + Quaternion.Euler(0f, angle, 0f) * heading * range, arenaLimit - 4f);
                p.y = TankBattlefield.HeightAt(p);
                if (TankBattlefield.CoverAt(p, 1.7f) || (streetNavigation != null && !streetNavigation.CanReach(p)))
                    continue;

                landing = p;
                return true;
            }

            landing = default;
            return false;
        }

        private void UpdateSupply(float dt)
        {
            if (elapsed >= nextSupplyCall && supplyHelicopterPrefab != null && supplyCratePrefab != null && !TryCallSupply())
                nextSupplyCall = elapsed + 1f;

            if (supplyFlight != null)
            {
                supplyProgress += SupplyFlightSpeed * dt;
                supplyFlight.position = supplyTarget + Vector3.up * SupplyAltitude
                    + supplyDirection * (supplyProgress - SupplyFlightDistance * .5f);
                if (supplyRotor != null) supplyRotor.Rotate(0f, 1200f * dt, 0f, Space.Self);
                if (!releasedSupply && supplyProgress >= SupplyFlightDistance * .5f)
                {
                    releasedSupply = true;
                    supplyArrivalUntil = elapsed + 4f;
                    var crate = Instantiate(supplyCratePrefab, supplyTarget + Vector3.up * (SupplyAltitude - 1.3f),
                        Quaternion.identity, transform).transform;
                    supplyDrops.Add(new SupplyDrop
                    {
                        Root = crate, Canopy = crate.Find("Parachute"), Landing = supplyTarget, Height = SupplyAltitude - 1.3f
                    });
                }
                if (supplyProgress >= SupplyFlightDistance)
                {
                    Destroy(supplyFlight.gameObject);
                    supplyFlight = supplyRotor = null;
                }
            }

            for (int i = supplyDrops.Count - 1; i >= 0; i--)
            {
                var drop = supplyDrops[i];
                if (!drop.Landed)
                {
                    drop.Height = Mathf.Max(CrateHeight, drop.Height - SupplyDescent * dt);
                    drop.Landed = drop.Height <= CrateHeight;
                    var sway = Vector3.right * Mathf.Sin(drop.Height * .37f) * Mathf.InverseLerp(CrateHeight, 8f, drop.Height) * .42f;
                    drop.Root.position = drop.Landing + Vector3.up * drop.Height + sway;
                    if (drop.Landed && drop.Canopy != null) drop.Canopy.gameObject.SetActive(false);
                    supplyDrops[i] = drop;
                }

                if (!drop.Landed || (tank.position - drop.Landing).sqrMagnitude > 2.8f * 2.8f
                    || TankBattlefield.LineBlocked(tank.position + Vector3.up, drop.Root.position))
                    continue;

                OpenField(FieldPanel.Supply);
                Destroy(drop.Root.gameObject);
                supplyDrops.RemoveAt(i);
                break;
            }
        }
    }
}
