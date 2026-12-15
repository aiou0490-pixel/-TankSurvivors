using UnityEngine;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        // Stable card IDs double as bit positions in the checkpoint.
        private long ownedCards, excludedCards;
        private int mastery, bans, chain, attacks, nearby, splitPending;
        private bool echoReady, revived, veteranSent, prizePending;
        private float chainEnd, slowEnd, rescueAt, magnetUntil, magnetAt, fieldTick, veteranAt, repeatAt, safeUntil;
        private Unit veteran;
        private int SkillRank => 1 + mastery;
        private static long Bit(UpgradeId id) => 1L << (int)id;
        private bool Owned(UpgradeId id) => (ownedCards & Bit(id)) != 0;
        private bool Kit(int index) => Owned((UpgradeId)((int)UpgradeId.Mastery + index));
        private static string L(string ko, string en) => TankGui.Ko ? ko : en;
        private void ResetBuild()
        {
            ownedCards = excludedCards = 0;
            mastery = bans = chain = attacks = nearby = splitPending = 0;
            echoReady = revived = veteranSent = prizePending = false;
            chainEnd = slowEnd = rescueAt = magnetUntil = fieldTick = repeatAt = safeUntil = 0f;
            magnetAt = 15f;
            veteranAt = 90f;
            veteran = null;
        }

        private bool Eligible(UpgradeId id)
        {
            if ((excludedCards & Bit(id)) != 0) return false;
            if (id == UpgradeId.Mastery) return mastery < 2;
            return id < UpgradeId.Railgun ? Available(id) : !Owned(id);
        }
        private bool CanExclude(UpgradeId id) => bans < 3 && !IsEvolution(id) && id != UpgradeId.Damage && CanChange();
        private void ExcludeCard(int index)
        {
            if (!offerRolled || upgrades < 1 || index < 0 || index >= offeredCount || !CanExclude(offered[index])) return;
            excludedCards |= Bit(offered[index]);
            bans++;
            RollUpgrades();
            sound?.Play(TankAudio.Sound.Click);
        }

        private static int Grade(UpgradeId id)
        {
            if (IsEvolution(id)) return 4;
            if (id >= UpgradeId.Phoenix) return 3;
            if (id >= UpgradeId.Mastery) return 2;
            return id is UpgradeId.Multishot or UpgradeId.Splash or UpgradeId.Ricochet or UpgradeId.Regen or UpgradeId.Volatile ? 1 : 0;
        }
        private readonly float[] gradeWeights = new float[4];
        private static readonly float[] chances = {55f,30f,12f,3f};
        private static readonly Color[] gradeColors = { new(.8f,.86f,.91f),new(.36f,.75f,1f),new(.82f,.53f,1f),new(1f,.77f,.28f),new(1f,.36f,.29f) };
        private static string GradeName(int grade) => grade switch
        {
            0 => L("일반","COMMON"), 1 => L("희귀","RARE"), 2 => L("영웅 · 전용","EPIC · UNIQUE"),
            3 => L("전설","LEGENDARY"), _ => L("진화","EVOLUTION")
        };
        private int DrawCard(int avoid)
        {
            System.Array.Clear(gradeWeights,0,4);
            float total = 0;
            foreach (var id in upgradePool)
            {
                if (System.Array.IndexOf(previousOffer,id,0,avoid) >= 0) continue;
                int group = Grade(id);
                if (gradeWeights[group] == 0) total += chances[group];
                gradeWeights[group] += UpgradeWeight(id);
            }
            float roll = Random.value * total;
            int chosen = 0;
            for (int i=0; i<4; i++)
            {
                if (gradeWeights[i] <= 0) continue;
                chosen = i;
                if ((roll -= chances[i]) <= 0) break;
            }
            float draw = Random.value * gradeWeights[chosen];
            int last = 0;
            for (int i=0; i<upgradePool.Count; i++)
            {
                var id = upgradePool[i];
                if (Grade(id) != chosen || System.Array.IndexOf(previousOffer,id,0,avoid) >= 0) continue;
                last = i;
                if ((draw -= UpgradeWeight(id)) <= 0) break;
            }
            return last;
        }

        private void TakeSpecial(UpgradeId id)
        {
            if (id == UpgradeId.Mastery)
            {
                float remaining = 1f - SkillCharge;
                mastery = Mathf.Min(2,mastery+1);
                skillReadyAt = elapsed + remaining * SkillCooldown;
                return;
            }
            ownedCards |= Bit(id);
            if (id == UpgradeId.Echo) echoReady = true;
            if (id == UpgradeId.Overload)
            {
                maxHealthBonus -= Mathf.FloorToInt(MaxHealth*.3f);
                health = Mathf.Min(health,MaxHealth);
            }
            if (id == UpgradeId.Collector) magnetAt = elapsed + 1;
        }

        private string SpecialText(UpgradeId id, bool detail)
        {
            int index = (int)id - (int)UpgradeId.Dynamo;
            if (id >= UpgradeId.Mastery && id <= UpgradeId.Kit4)
                index += SkillModel == TankModel.Hifumi ? 5 : SkillModel == TankModel.Cherino ? 10 : 0;
            if (id >= UpgradeId.Phoenix) index += 10;
            var data = buildCards[index];
            if (id == UpgradeId.Mastery && detail) return SkillUpgrade();
            return detail ? L(data.koInfo,data.info) : L(data.ko,data.en);
        }
        private string SkillUpgrade()
        {
            if (mastery == 0) return L("2단계 · 재사용 시간 -20%","Rank 2 · Cooldown -20%");
            return SkillModel switch
            {
                TankModel.Hifumi => L("3단계 · 돌진 시 체력 15 회복","Rank 3 · Heal 15 on dash"),
                TankModel.Cherino => L("3단계 · 0.6초 뒤 한 번 더 발동","Rank 3 · Repeat after 0.6s"),
                _ => L("3단계 · 연막 안에서 초당 체력 5 회복","Rank 3 · Heal 5/s in smoke")
            };
        }
        private string SpecialHint(UpgradeId id)
        {
            if (id < UpgradeId.Mastery) return L("조합 완성 · 지금 진화 가능","Recipe complete");
            if (id < UpgradeId.Phoenix) return SkillName + "  Lv." + SkillRank + (id == UpgradeId.Mastery ? " → " + (SkillRank+1) : "");
            return L("이번 캠페인에 적용","For this campaign");
        }
        private string ExtraRecipe(UpgradeId id)
        {
            string extra = "";
            void Show(UpgradeId evo,string req)
            {
                if (!Has(EvolutionOf(evo))) extra += "\n" + SpecialText(evo,false) + "  " + req;
            }
            if (id is UpgradeId.Speed or UpgradeId.Ram) Show(UpgradeId.Dynamo,L("속도 10.5 + 충돌 25%","Speed 10.5 + Ram 25%"));
            if (id is UpgradeId.Armor or UpgradeId.Regen) Show(UpgradeId.Bastion,L("회복 + 체력 20","Regen + HP 20"));
            if (id is UpgradeId.Volatile or UpgradeId.Splash) Show(UpgradeId.Reactor,L("폭발 + 범위","Blast + Splash"));
            if (id is UpgradeId.Regen or UpgradeId.Magnet) Show(UpgradeId.Pulse,L("회복 + 자석","Regen + Magnet"));
            if (id is UpgradeId.Magnet or UpgradeId.Volatile) Show(UpgradeId.Salvage,L("자석 2 + 폭발","Magnet 2 + Blast"));
            if (id is UpgradeId.Ricochet or UpgradeId.Pierce) Show(UpgradeId.RicochetPlus,L("도탄 + 관통","Bounce + Pierce"));
            return extra;
        }

        // Six evolution rows, five rows per model, then ten legendary cards.
        private static readonly (string ko,string en,string koInfo,string info)[] buildCards =
        {
            ("가속 돌파", "Dynamo", "충돌 피해 +4", "Ram damage +4"),
            ("철벽", "Bastion", "받는 피해 20% 감소", "Take 20% less damage"),
            ("연쇄 반응", "Reactor", "연쇄 폭발 피해 2배", "Double death blast damage"),
            ("생명 순환", "Pulse", "코인 수집 시 체력 2 회복", "Heal 2 per coin"),
            ("회수 작전", "Salvage", "코인당 골드 +1", "Each coin grants +1 gold"),
            ("반사 회로", "Rebound", "도탄 횟수 +2", "Two extra bounces"),
            ("연막 숙련", "Smoke mastery", "", ""),
            ("광역 연막", "Wide screen", "연막 반경 +5m", "Smoke radius +5m"),
            ("지속 연막", "Lingering mist", "연막 지속 시간 +3초", "Smoke lasts 3s longer"),
            ("야전 의무반", "Field medic", "연막 안에서 초당 체력 3 회복", "Heal 3/s in smoke"),
            ("긴급 엄폐", "Take cover", "연막 발동 시 2초 무적", "Invulnerable for 2s on use"),
            ("돌진 숙련", "Dash mastery", "", ""),
            ("터보 부스트", "Turbo", "돌진 지속 시간 +0.6초", "Dash lasts 0.6s longer"),
            ("충격 흡수", "Cushion", "돌진 후 무적 1초 연장", "One extra second of immunity"),
            ("가속 충격", "Momentum", "돌진 중 충돌 피해 +6", "Dash impact damage +6"),
            ("회생 제동", "Recovery", "돌진 시 체력 10 회복", "Heal 10 on dash"),
            ("일제사격 숙련", "Salvo mastery", "", ""),
            ("전력 집중", "Full power", "스킬 피해 배율 1.5 → 2", "Skill multiplier 1.5 to 2"),
            ("확장 대형", "Wide formation", "스킬 투사체 4개 추가", "Four extra skill projectiles"),
            ("즉시 준비", "Quick return", "스킬 사용 직후 일반 공격 가능", "No shot delay after skill"),
            ("철통 경호", "Escort", "스킬 발동 시 2초 무적", "Invulnerable for 2s on use"),
            ("불사조", "Phoenix", "파괴 시 체력 50%로 1회 부활", "Revive once at 50% HP"),
            ("최후의 저항", "Last stand", "체력 25% 이하 공격 속도 +50%", "+50% attack speed below 25% HP"),
            ("황금 장갑", "Gold armor", "10골드당 피해 2% 감소, 최대 20%", "-2% damage per 10 G, up to 20%"),
            ("시간의 지배자", "Time warp", "30대 격파마다 3초간 적 행동 감속", "Every 30 kills slow enemies for 3s"),
            ("무한 성장", "Growth", "레벨 상승마다 최대 체력 +3", "Gain 3 max HP per level"),
            ("행운의 주사위", "Fortune", "강화 선택지 1개 추가", "One more upgrade choice"),
            ("과부하", "Overload", "공격 피해 +70%, 최대 체력 -30%", "+70% damage, -30% max HP"),
            ("긴급 복구", "Rescue", "체력 15% 이하 시 30 회복, 90초 대기", "Heal 30 below 15% HP every 90s"),
            ("수집가의 손", "Collector", "15초마다 5초간 수집 거리 100m", "100m pickup reach for 5s every 15s"),
            ("복제 프로그램", "Echo", "다음 중복 가능한 기본 강화 2회 적용", "Double the next stackable basic card"),
        };

        private string PassiveLabel() => SkillModel switch
        {
            TankModel.Hifumi => L("기동 · 속도에 비례해 충돌 강화","Mobility · Speed boosts impact"),
            TankModel.Cherino => L("화력 · 4번째 공격 피해 2배","Power · Every fourth hit deals double"),
            _ => L("엄호 · 주변 적당 피해 감소 6%","Guard · -6% per nearby enemy")
        };
        private float RamBonus => (Has(Evolution.Dynamo) ? 4 : 0) + (SkillModel == TankModel.Hifumi ?
            Mathf.Min(5f, Mathf.Abs(driveSpeed)*.24f) + (Dashing && Kit(3) ? 6 : 0) : 0);
        private float IncomingFactor => (Has(Evolution.Bastion) ? .8f : 1f)
            * (Owned(UpgradeId.GoldArmor) ? 1f - Mathf.Min(.2f, gold/10*.02f) : 1f)
            * (SkillModel == TankModel.Toramaru ? 1f - Mathf.Min(.3f, nearby*.06f) : 1f);
        private void Heal(int amount) { if (health > 0) health = CountRecovery(Mathf.Min(MaxHealth,health+amount+(TankEndgame.Current==TankEndgame.Mode.Daily?0:TankMeta.Rank(TankMeta.Perk.Recovery)))); }
        private void TickBuild()
        {
            if (trainingRange != null) return;
            if (elapsed >= fieldTick)
            {
                fieldTick = elapsed + 1f;
                nearby = 0;
                foreach (var u in enemies)
                    if ((u.Body.position - tank.position).sqrMagnitude <= 144f) nearby++;
                if (PlayerConcealed) Heal((Kit(3) ? 3 : 0) + (mastery == 2 ? 5 : 0));
            }
            if (repeatAt > 0 && elapsed >= repeatAt) { repeatAt = 0; CastSalvo(); }
            if (Owned(UpgradeId.Collector) && elapsed >= magnetAt) { magnetUntil = elapsed+5; magnetAt = elapsed+15; }
            if (chain > 0 && elapsed > chainEnd) chain = 0;
            if (splitPending > 0 && enemies.Count < maxAliveEnemies && SpawnEnemy())
            {
                var child = enemies[^1];
                child.Role = EnemyRole.Raider;
                child.Trait = Trait.None;
                child.Health = child.MaxHealth = Mathf.Max(1f, EnemyDurability*.5f);
                child.Body.localScale = Vector3.one * (EnemyModelScale*.72f);
                splitPending--;
            }
            if (!veteranSent && elapsed >= veteranAt && activeBoss == null)
            {
                veteranAt = elapsed + 2f;
                if (!SpawnEnemy()) return;
                veteranSent = true;
                veteran = enemies[^1];
                veteran.Role = EnemyRole.Elite;
                veteran.DepotRaider = false;
                veteran.Trait = Trait.Haste;
                veteran.Health = veteran.MaxHealth = Mathf.Max(14f, 10f * EnemyDurability);
                veteran.Body.localScale = Vector3.one * EnemyModelScale * 1.35f;
                veteran.DisplayName = L("중간 보스 · 선봉대장","Mini-boss · Vanguard");
                vanguardCueAt = elapsed;
                PushEvent(veteran.DisplayName);
                sound?.Play(TankAudio.Sound.BossHorn,.65f);
            }
        }
        private void CastSalvo()
        {
            int saved = damage;
            damage = Mathf.CeilToInt(damage * (Kit(1) ? 2f : 1.5f));
            int count = Kit(2) ? 5 : 3;
            for (int i=-count; i<=count; i++)
                FireShell(muzzle.position,Quaternion.AngleAxis(i*8f,tank.up)*muzzle.forward,false);
            damage = saved;
            bool instantReload = Kit(3);
            if (instantReload && shotTimer > 0f) reloadCueAt = elapsed;
            shotTimer = instantReload ? 0f : fireInterval;
            sound?.Play(TankAudio.Sound.Cannon,1f);
        }
        private enum Trait { None, Shield, Regen, Split, Haste }
        private static string TraitName(Trait trait) => trait switch
        {
            Trait.Shield => L("방벽 ","Shield "),
            Trait.Regen => L("재생 ","Regen "),
            Trait.Split => L("분열 ","Split "),
            Trait.Haste => L("가속 ","Haste "),
            _ => ""
        };

        private void RewardChain(Unit enemy)
        {
            chain = elapsed <= chainEnd ? chain+1 : 1;
            bestChain=Mathf.Max(chain,bestChain);
            chainEnd = elapsed+5f;
            if (chain%3 == 0) AwardGold(2);
            if (Owned(UpgradeId.TimeWarp) && (kills+1)%30 == 0) slowEnd = elapsed+3f;
            if (enemy.Trait == Trait.Split)
            {
                splitPending += 2;
                PushEvent(L("분열 · 소형 적 2대 접근","Split · Two light enemies incoming"));
            }
            if (enemy != veteran) return;
            veteran = null;
            AwardGold(8);
            upgrades++;
            prizePending = true;
            offerRolled = false;
            SetPointerCapture(false);
            PushEvent(L("선봉대장 격파 · 강화 +1 / 골드 +8","Vanguard down · Card +1 / Gold +8"));
        }
    }
}
