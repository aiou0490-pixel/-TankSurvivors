using System.Collections.Generic;
using UnityEngine;

namespace TankSurvivors
{
    /// <summary>
    /// Run progression: randomized upgrade cards, the between-stage repair shop (spends gold), stage pacing
    /// (minimum stage length before the boss), boss durability scaling, the death camera and audio cues.
    /// </summary>
    public sealed partial class TankSurvivalGame
    {
        private const int BaseMaxHealth = 100;
        private const float MinimumStageTime = 150f;
        private const float StageClearRepair = .35f;
        private const int TrainDamage = 40;

        // ---- run modifiers (carried between stages through TankCampaign.Stats)
        private int maxHealthBonus, multishot, pierce;
        private float splashRadius, magnetBonus, ramArmor;
        private int MaxHealth => BaseMaxHealth + maxHealthBonus;

        private TankAudio sound;
        private float deathOrbit = float.NaN, menuConfirmUntil, nextTrainHit;

        private void ResetRunExtras()
        {
            maxHealthBonus = multishot = pierce = 0;
            splashRadius = magnetBonus = ramArmor = 0f;
            deathOrbit = float.NaN;
            menuConfirmUntil = 0f;
            offerRolled = false;
            rerolls = 0;
            nextTrainHit = 0f;
            for (int i = 0; i < shopBought.Length; i++) shopBought[i] = 0;
            runRecorded = false;
            lastMedals = -1;
            route = nextRoute = Route.Standard;
            nextScene = null;
            evolutions = 0;
            ResetSkills();
            ResetSpecialUpgrades();
            killFeed.Clear();
            eventLog.Clear();
            cueRelay = false;
        }

        // ================================================================ upgrade cards
        private enum UpgradeId { Reload, Damage, Speed, Armor, Repair, Multishot, Pierce, Splash, Magnet, Ram, Volatile, Regen, Ricochet, Railgun, Cluster, Autocannon, Juggernaut, Dynamo, Bastion, Reactor, Pulse, Salvage, RicochetPlus, Mastery, Kit1, Kit2, Kit3, Kit4, Phoenix, LastStand, GoldArmor, TimeWarp, Growth, Fortune, Overload, Rescue, Collector, Echo, Count }

        private readonly UpgradeId[] offered = new UpgradeId[4];
        /// <summary>Card text, formatted once per roll instead of every OnGUI pass.</summary>
        private readonly string[] offeredTitle = new string[4], offeredDetail = new string[4];
        private readonly List<UpgradeId> upgradePool = new();
        private readonly List<UpgradeId> readyEvolutions = new();
        private int evolutionOffset, evolutionSlots;
        private int offeredCount;
        private bool offerRolled;

        private bool Available(UpgradeId id) => id switch
        {
            UpgradeId.Reload => fireInterval > .22f,
            UpgradeId.Speed => speed < 15f,
            UpgradeId.Armor => maxHealthBonus < 100,
            UpgradeId.Repair => health < MaxHealth * .8f,
            UpgradeId.Multishot => multishot < 2,
            UpgradeId.Pierce => pierce < 3,
            UpgradeId.Splash => splashRadius < 6f,
            UpgradeId.Magnet => magnetBonus < 1.8f,
            UpgradeId.Ram => ramArmor < .75f,
            UpgradeId.Volatile => volatileLevel < 3,
            UpgradeId.Regen => regenLevel < 3,
            UpgradeId.Ricochet => ricochetLevel < 2,
            _ => true
        };

        private static string UpgradeTitle(UpgradeId id) => id switch
        {
            UpgradeId.Reload => L("자동 장전", "AUTOLOADER"),
            UpgradeId.Damage => L("철갑탄", "AP SHELLS"),
            UpgradeId.Speed => L("엔진 개량", "TUNED ENGINE"),
            UpgradeId.Armor => L("추가 장갑", "ADD-ON ARMOR"),
            UpgradeId.Repair => L("현장 수리", "FIELD REPAIR"),
            UpgradeId.Multishot => L("다중 발사", "TWIN LAUNCHERS"),
            UpgradeId.Pierce => L("관통 강화", "PENETRATOR"),
            UpgradeId.Splash => L("범위 강화", "HE FILLER"),
            UpgradeId.Magnet => L("수집가", "SCAVENGER"),
            UpgradeId.Volatile => L("연쇄 폭발", "VOLATILE AMMO"),
            UpgradeId.Regen => L("자동 수리", "AUTO-REPAIR"),
            UpgradeId.Ricochet => L("도탄", "RICOCHET"),
            UpgradeId.Railgun => L("레일건", "RAILGUN"),
            UpgradeId.Cluster => L("확산탄", "CLUSTER SHELLS"),
            UpgradeId.Autocannon => L("자동포", "AUTOCANNON"),
            UpgradeId.Juggernaut => L("돌격 전차", "JUGGERNAUT"),
            _ => L("충돌 장갑", "RAM PLATE")
        };

        private string UpgradeDetail(UpgradeId id) => id switch
        {
            UpgradeId.Reload => (TankGui.Ko ? $"재장전 시간 -15%\n{fireInterval:0.00}초 → {Mathf.Max(.2f, fireInterval * .85f):0.00}초" : $"Reload -15%\n({fireInterval:0.00}s -> {Mathf.Max(.2f, fireInterval * .85f):0.00}s)"),
            UpgradeId.Damage => (TankGui.Ko ? $"피해량 +1\n{damage} → {damage + 1}" : $"Shell damage +1\n({damage} -> {damage + 1})"),
            UpgradeId.Speed => (TankGui.Ko ? $"최고 속도 +1.5\n{speed:0.0} → {Mathf.Min(15f, speed + 1.5f):0.0}" : $"Top speed +1.5\n({speed:0.0} -> {Mathf.Min(15f, speed + 1.5f):0.0})"),
            UpgradeId.Armor => L("최대 체력 +20\n체력 20 회복", "Max HP +20\nand repair 20"),
            UpgradeId.Repair => L("즉시 체력 45 회복", "Repair 45 HP now"),
            UpgradeId.Multishot => multishot == 0 ? L("부채꼴로 2발 추가 발사", "Fire 2 extra shells\nin a spread") : L("추가 발사 수 +2", "2 more spread shells"),
            UpgradeId.Pierce => TankGui.Ko ? $"최대 {pierce + 1}대 관통" : $"Shells pass through\n{pierce + 1} enem{(pierce == 0 ? "y" : "ies")}",
            UpgradeId.Splash => splashRadius <= 0f ? L("반경 2.5m 안에 피해 50%", "Hits splash 50% damage\nin 2.5 m") : (TankGui.Ko ? $"폭발 반경\n{splashRadius:0.0} → {splashRadius+1.5f:0.0}m" : $"Splash radius\n{splashRadius:0.0} -> {splashRadius + 1.5f:0.0} m"),
            UpgradeId.Magnet => L("아이템 수집 거리 +60%", "Pickup pull range +60%"),
            UpgradeId.Volatile => volatileLevel == 0 ? L("격파한 적이 폭발해\n주변 적에게 피해", "Destroyed tanks explode,\nhurting nearby enemies") : L("연쇄 폭발 피해 증가", "Bigger death blasts"),
            UpgradeId.Regen => (TankGui.Ko ? $"{3f/(regenLevel+1):0.0}초마다 체력 1 회복" : $"Repair 1 HP every\n{3f / (regenLevel + 1):0.0}s"),
            UpgradeId.Ricochet => ricochetLevel == 0 ? L("12m 이내의 다른 적에게 튕김", "Hits bounce to the\nnearest tank (12 m)") : L("도탄 횟수 +1", "One more bounce"),
            UpgradeId.Railgun => L("모든 적 관통, 피해량 +2", "Shells pierce every tank\nin the line, damage +2"),
            UpgradeId.Cluster => L("범위 피해 100%, 반경 +1m", "Splash deals 100% damage,\nradius +1 m"),
            UpgradeId.Autocannon => L("재장전 시간 -40%", "Reload -40%"),
            UpgradeId.Juggernaut => L("최대 체력 +50, 충돌 피해 면역", "Max HP +50, ramming\ncosts you nothing"),
            _ => L("받는 충돌 피해 -25%\n주는 충돌 피해 +1", "Ramming: take -25%,\ndeal +1 damage")
        };

        private float UpgradeWeight(UpgradeId id) => id switch
        {
            UpgradeId.Multishot => multishot > 0 ? 2f : 1f,
            UpgradeId.Pierce => pierce > 0 ? 2f : 1f,
            UpgradeId.Splash => splashRadius > 0f ? 2f : 1f,
            UpgradeId.Ram => ramArmor > 0f ? 2f : 1f,
            UpgradeId.Armor => maxHealthBonus > 0 ? 1.5f : 1f,
            _ => 1f
        };

        private int rerolls;
        private int RollCost => rerolls < 2 ? 0 : 5;
        private readonly UpgradeId[] previousOffer = new UpgradeId[4];
        private readonly string[] hints = new string[4];
        private bool CanChange()
        {
            for (var id = (UpgradeId)0; id < UpgradeId.Count; id++)
                if (!IsEvolution(id) && Eligible(id) && System.Array.IndexOf(offered, id, 0, offeredCount) < 0) return true;
            return false;
        }

        private void Reroll()
        {
            if (!offerRolled || upgrades <= 0 || gold < RollCost || !CanChange()) return;
            System.Array.Copy(offered, previousOffer, offeredCount);
            gold -= RollCost;
            rerolls++;
            RollUpgrades(true);
            sound?.Play(TankAudio.Sound.Click, .7f, 0f);
        }

        private string RecipeHint(UpgradeId id)
        {
            bool ko = TankGui.Ko;
            string combo = ko ? $"확산  다중 {Mathf.Min(1,multishot)}/1  범위 {(splashRadius >= 2.5f ? 1 : 0)}/1"
                : $"Cluster  Multi {Mathf.Min(1,multishot)}/1  Splash {(splashRadius >= 2.5f ? 1 : 0)}/1";
            string auto = ko ? $"자동포  {fireInterval:0.00}초/0.55초  다중 {Mathf.Min(1,multishot)}/1"
                : $"Auto  {fireInterval:0.000}s / 0.55s  Multi {Mathf.Min(1,multishot)}/1";
            return id switch
            {
                UpgradeId.Pierce or UpgradeId.Damage or UpgradeId.Railgun => ko ? $"레일건  관통 {pierce}/2  피해 {damage}/3" : $"Railgun  Pierce {pierce}/2  DMG {damage}/3",
                UpgradeId.Splash or UpgradeId.Cluster => combo,
                UpgradeId.Multishot => combo + "\n" + auto,
                UpgradeId.Reload or UpgradeId.Autocannon => auto,
                UpgradeId.Ram or UpgradeId.Armor or UpgradeId.Juggernaut => ko ? $"돌격  충돌 {Mathf.RoundToInt(ramArmor*100)}%/25%  체력 +{maxHealthBonus}/20" : $"Juggernaut  Ram {Mathf.RoundToInt(ramArmor*100)}%/25%  HP +{maxHealthBonus}/20",
                _ => ""
            };
        }

        private void RollUpgrades(bool refresh = false)
        {
            cardAt=Time.unscaledTime;
            int oldCount = offeredCount;
            offeredCount = 0;
            int limit = Owned(UpgradeId.Fortune) ? 4 : 3;
            readyEvolutions.Clear();
            for (var id = UpgradeId.Railgun; id < UpgradeId.Mastery; id++)
                if (EvolutionReady(id)) readyEvolutions.Add(id);
            evolutionSlots = Mathf.Min(readyEvolutions.Count, limit - 1);
            if (!refresh || evolutionOffset >= readyEvolutions.Count) evolutionOffset = 0;
            offeredCount = evolutionSlots;
            ShowEvolutionChoices();
            upgradePool.Clear();
            for (var id = (UpgradeId)0; id < UpgradeId.Count; id++)
                if (!IsEvolution(id) && Eligible(id)) upgradePool.Add(id);
            while (offeredCount < limit && upgradePool.Count > 0)
            {
                int index = DrawCard(refresh ? oldCount : 0);
                offered[offeredCount++] = upgradePool[index];
                upgradePool.RemoveAt(index);
                refresh = false;
            }
            for (int i = evolutionSlots; i < offeredCount; i++) RefreshCardText(i);
            offerRolled = true;
        }

        private void ShowEvolutionChoices()
        {
            for (int i = 0; i < evolutionSlots; i++)
            {
                offered[i] = readyEvolutions[(evolutionOffset + i) % readyEvolutions.Count];
                RefreshCardText(i);
            }
        }

        private void CycleEvolutions()
        {
            if (!offerRolled || readyEvolutions.Count <= evolutionSlots) return;
            evolutionOffset = (evolutionOffset + evolutionSlots) % readyEvolutions.Count;
            ShowEvolutionChoices();
        }

        private void RefreshCardText(int i)
        {
            var id = offered[i];
            offeredTitle[i] = id < UpgradeId.Dynamo ? UpgradeTitle(id) : SpecialText(id, false);
            offeredDetail[i] = id < UpgradeId.Dynamo ? UpgradeDetail(id) : SpecialText(id, true);
            hints[i] = id < UpgradeId.Dynamo ? RecipeHint(id) : SpecialHint(id);
            if (id < UpgradeId.Railgun) hints[i] = (hints[i] + ExtraRecipe(id)).Trim();
        }

        private void ChooseUpgrade(int choice)
        {
            if (upgrades == 0) return;
            if (!offerRolled) RollUpgrades();
            if (choice < 1 || choice > offeredCount) return;
            var picked = offered[choice - 1];
            if(trainingRange==null){TankEndgame.Discover("Card."+picked);TankEndgame.Metric(5,1,true);if(IsEvolution(picked))TankEndgame.BuildAchievement(picked.ToString());}
            prizePending = false;
            if (IsEvolution(picked)) ApplyEvolution(picked);
            else if (picked >= UpgradeId.Mastery) TakeSpecial(picked);
            else
            {
                ApplyBasic(picked);
                if (echoReady && Available(picked))
                {
                    ApplyBasic(picked);
                    echoReady = false;
                }
            }
            sound?.Play(TankAudio.Sound.Purchase, .6f, 0f);
            upgrades--;
            offerRolled = false;
            if (upgrades == 0 && !stageCleared) SetPointerCapture(true);
        }

        private void ApplyBasic(UpgradeId picked)
        {
            ownedCards |= Bit(picked);
            switch (picked)
            {
                case UpgradeId.Reload: fireInterval = Mathf.Max(.2f, fireInterval * .85f); break;
                case UpgradeId.Damage: damage += 1; break;
                case UpgradeId.Speed: speed = Mathf.Min(15f, speed + 1.5f); break;
                case UpgradeId.Armor: maxHealthBonus += 20; health = CountRecovery(Mathf.Min(MaxHealth, health + 20)); break;
                case UpgradeId.Repair: health = CountRecovery(Mathf.Min(MaxHealth, health + 45)); break;
                case UpgradeId.Multishot: multishot++; break;
                case UpgradeId.Pierce: pierce++; break;
                case UpgradeId.Splash: splashRadius = splashRadius <= 0f ? 2.5f : splashRadius + 1.5f; break;
                case UpgradeId.Magnet: magnetBonus += .6f; break;
                case UpgradeId.Ram: ramArmor += .25f; break;
                case UpgradeId.Volatile: volatileLevel++; break;
                case UpgradeId.Regen: regenLevel++; break;
                case UpgradeId.Ricochet: ricochetLevel++; break;
            }
        }

        // ======================== combat modifiers
        private void FireSpread()
        {
            for (int k = 1; k <= multishot; k++)
                for (int side = -1; side <= 1; side += 2)
                    FireShell(muzzle.position, Quaternion.AngleAxis(side * 8f * k, tank.up) * muzzle.forward, false);
        }

        private readonly List<Unit> splashTargets = new();

        private void Splash(Vector3 point, float amount, Unit direct)
        {
            if (splashRadius <= 0f) return;
            splashTargets.Clear();
            foreach (var enemy in enemyIndex.Query(point, point, splashRadius + MaxEnemyHitRadius))
            {
                if (enemy == direct || enemy.Health <= 0f) continue;
                float reach = splashRadius + enemy.HitRadius;
                if ((enemy.HitCenter - point).sqrMagnitude <= reach * reach) splashTargets.Add(enemy);
            }
            foreach (var enemy in splashTargets)
                if (enemy.Health > 0f) DamageEnemy(enemy, amount * (Has(Evolution.Cluster) ? 1f : .5f), enemy.HitCenter - point);
        }

        private float RamDamageDealt => RamBonus + EnemyCollisionDamage + ramArmor * 4f + (Dashing ? 4f : 0f) + (Has(Evolution.Juggernaut) ? 6f : 0f);
        private int RamDamageTaken(int amount) => Has(Evolution.Juggernaut) || Dashing ? 0 : Mathf.Max(1, Mathf.CeilToInt(amount * (1f - ramArmor)));
        private float PickupReach => (elapsed < magnetUntil ? 100f : 3.5f) * (1f + magnetBonus);

        private float EnemyDurability => 1f + Mathf.Max(0, campaignStage) + Mathf.Floor(Mathf.Max(0f, elapsed - 15f) / 105f) + RouteDurability;

        // A later stage increases boss HP by 25% of base per stage. Special modes apply their wave modifiers at spawn.
        private float BossDurability(float baseHealth) =>
            Mathf.Ceil(baseHealth * (1f + .25f * Mathf.Max(0, campaignStage)));

        /// <summary>The campaign stage lasts at least <see cref="MinimumStageTime"/> before its boss arrives.</summary>
        private float StageBossTime(float authored) => earlyBossCalled ? 0f : campaignStage < 0 ? authored : Mathf.Max(authored, MinimumStageTime);

        private float BossCountdown
        {
            get
            {
                if (activeBoss != null || stageCleared) return -1f;
                if (TankEndgame.Special)
                    return float.IsPositiveInfinity(nextSpecialBoss) ? -1f : Mathf.Max(0f, nextSpecialBoss - elapsed);
                if (campaignStage < 0 || OperationBlocksBoss || (relayObjective != null && !relayObjective.Secured)) return -1f;
                float at = float.MaxValue;
                if (BattleshipScheduled && !battleshipSpawned) at = StageBossTime(battleshipBossTime);
                else if (!helicopterSpawned && helicopterBossPrefab != null && helicopterBossTime > 0f) at = StageBossTime(helicopterBossTime);
                else if (!pmcSpawned && pmcBossPrefab != null && pmcBossTime > 0f) at = StageBossTime(pmcBossTime);
                return at == float.MaxValue ? -1f : Mathf.Max(0f, Mathf.Max(nextBossTime, at) - elapsed);
            }
        }

        private void DropBossLoot(Vector3 position)
        {
            for (int i = 0; i < 6; i++)
            {
                float angle = i * 60f * Mathf.Deg2Rad;
                SpawnPickup(position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 2.2f, i == 0);
            }
        }

        private void HitByTrain()
        {
            if (elapsed < nextTrainHit) return;
            nextTrainHit = elapsed + 2f;
            sound?.Play(TankAudio.Sound.Explosion, 1f);
            HurtPlayer(TrainDamage, DamageSource.Train, true);
            if (health <= 0) return;
            // Thrown clear of the rails instead of being destroyed outright.
            float side = Mathf.Sign(tank.position.z - railCrossing.TrackZ);
            if (side == 0f) side = 1f;
            var p = tank.position;
            p.z = railCrossing.TrackZ + side * (railCrossing.HalfWidth + PlayerRadius + .8f);
            p = ClampToArena(p, arenaLimit);
            p.y = TankBattlefield.HeightAt(p);
            tank.position = p;
            driveSpeed = 0f;
        }

        // ================================================================ stage clear + shop
        private readonly int[] shopBought = new int[3];
        private int ShopPrice(int item) => item switch
        {
            0 => Mathf.CeilToInt((5 + 2 * shopBought[0]) * ShopDiscount),
            1 => Mathf.CeilToInt((7 + 3 * shopBought[1]) * ShopDiscount),
            _ => Mathf.CeilToInt((11 + 4 * shopBought[2]) * ShopDiscount)
        };

        private bool FinalStage => TankEndgame.Special || campaignStage + 1 >= TankCampaign.StageCount;

        private void OnStageCleared()
        {
            if (clearBuild.HasValue) return;
            clearBuild = CurrentStats;
            resultBuildText = null;
            clearTotals = (stageDamage, stageHealing, bestChain);
            health = CountRecovery(Mathf.Min(MaxHealth, health + Mathf.CeilToInt(MaxHealth * StageClearRepair)));
            for (int i = 0; i < shopBought.Length; i++) shopBought[i] = 0;
            RollRouteScenes();
            sound?.Play(TankAudio.Sound.LevelUp, .8f, 0f);
            RecordRun(true);
            if (FinalStage && !TankEndgame.Special) TankSave.Clear();
        }

        private void UpdateStageClear()
        {
            if (!FinalStage)
            {
                if (Pressed(KeyCode.Alpha1)) BuyShopItem(0);
                else if (Pressed(KeyCode.Alpha2)) BuyShopItem(1);
                else if (Pressed(KeyCode.Alpha3)) BuyShopItem(2);
                else if (Pressed(KeyCode.Alpha4)) ChooseRoute(0);
                else if (Pressed(KeyCode.Alpha5)) ChooseRoute(1);
                return;
            }
            if (Pressed(KeyCode.Return)) ContinueStage();
        }

        private void BuyShopItem(int item)
        {
            int price = ShopPrice(item);
            bool useful = item != 0 || health < MaxHealth;
            if (gold < price || !useful)
            {
                sound?.Play(TankAudio.Sound.Click, .6f, 0f);
                return;
            }
            gold -= price;
            shopBought[item]++;
            switch (item)
            {
                case 0: health = CountRecovery(Mathf.Min(MaxHealth, health + 40)); break;
                case 1: maxHealthBonus += 15; health = CountRecovery(Mathf.Min(MaxHealth, health + 15)); break;
                default: upgrades++; break;
            }
            sound?.Play(TankAudio.Sound.Purchase, .7f, 0f);
        }
    }
}
