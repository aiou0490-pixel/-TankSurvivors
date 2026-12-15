using UnityEngine;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        [SerializeField] private GameObject helicopterBossPrefab, pmcBossPrefab;
        [SerializeField, Min(0f)] private float helicopterBossTime;
        [SerializeField, Min(0f)] private float pmcBossTime;

        private enum BossKind { None, Helicopter, Pmc, Battleship }
        private enum BossPhase { Approach, Warning, Charge, Recover }

        private const float BombRadius = 2.8f;
        private const float HelicopterModelScale = 1.85f;
        private const float HelicopterOrbitHeight = 6.6f;
        private const float HelicopterHoverHeight = 5.95f;
        private const float HelicopterPlayerClearance = 9f;
        private const float PmcGroundOffset = 1.17f;
        private const float PmcModelScale = 1.8f;
        private const int WarningSegments = 32;
        private Unit activeBoss;
        private BossPhase bossPhase;
        private bool helicopterSpawned, pmcSpawned;
        private float bossTimer, orbitAngle, rotorAngle, nextBossTime;
        private Transform bossRotor, bossMuzzle, helicopterModel;
        private Quaternion helicopterRestRotation;
        private Vector3 bombTarget, chargeDirection;
        private LineRenderer bombWarning;

        private readonly HudLabel specialLabel = new();
        private string SpecialStatus()
        {
            var mode = TankEndgame.Current;
            int progress = mode == TankEndgame.Mode.Endless
                ? Mathf.Max(0, Mathf.CeilToInt(nextSpecialBoss - elapsed)) : specialBossKills;
            int crew = mode != TankEndgame.Mode.Crew || !TankCrewLink.Connected ? 0 : gunHP + 1;
            long key = HudLabel.Key((int)mode, progress, crew, TankGui.Ko ? 1 : 0);
            if (specialLabel.Changed(key))
                specialLabel.Text = mode switch
                {
                    TankEndgame.Mode.Endless => L("무한 생존 · 다음 보스 ", "Endless · next boss ") + progress + "s",
                    TankEndgame.Mode.Rush => L("보스 러시 ", "Boss rush ") + progress + "/5",
                    TankEndgame.Mode.Daily => L("일일 도전 ", "Daily ") + TankEndgame.Seed + " · " + progress + "/2",
                    TankEndgame.Mode.Crew => L("협동 ", "Crew ") + progress + "/3 · " + (crew == 0 ? L("포수 연결 대기", "Waiting for gunner")
                        : gunHP <= 0 ? L("E · 포수 부활", "E · revive gunner") : "P2 HP " + gunHP),
                    _ => ""
                };
            return specialLabel.Text;
        }
        private static readonly string[][] catalogPages = new string[5][];
        internal static string[] Catalog(int page)
        {
            if ((uint)page >= catalogPages.Length) page = 2;
            return catalogPages[page] ??= BuildCatalogPage(page);
        }

        private static string[] BuildCatalogPage(int page){
            if(page==0)return System.Array.ConvertAll((EnemyRole[])System.Enum.GetValues(typeof(EnemyRole)),x=>"Role."+x);
            if(page==1)return new[]{"Boss.Helicopter","Boss.Pmc","Boss.Battleship"};
            if(page==4)return new[]{"Map.DesertOutpost","Map."+TankCampaign.WinterScene,"Map."+TankCampaign.PlainsScene,"Map.UrbanCrossroads","Map."+TankCampaign.RailScene,"Map."+TankCampaign.AirbaseScene,"Map.FreightTerminal","Map."+TankCampaign.DowntownScene,"Map."+TankCampaign.RefineryScene};
            var list=new System.Collections.Generic.List<string>();for(var id=UpgradeId.Reload;id<UpgradeId.Count;id++)if(IsEvolution(id)==(page==3))list.Add("Card."+id);return list.ToArray();
        }
        private string BossStatus
        {
            get
            {
                if (activeBoss == null) return null;
                if (activeBoss.Boss == BossKind.Battleship) return BattleshipStatus;
                if (activeBoss.Airborne)
                    return bossPhase switch
                    {
                        BossPhase.Warning => L("헬기 / 폭격 경고", "HELICOPTER / BOMB INCOMING"),
                        BossPhase.Recover => L("헬기 / 자세 복구 · 지금 반격", "HELICOPTER / RECOVERING - FIRE NOW"),
                        _ => L("암시장 헬기", "BLACK MARKET HELICOPTER")
                    };
                return bossPhase == BossPhase.Warning ? L("카이저 PMC / 공격 경고", "KAISER PMC / ATTACK INCOMING") : L("카이저 PMC 크루세이더", "KAISER PMC CRUSADER");
            }
        }

        private void ResetBosses()
        {
            FinishBoss();
            helicopterSpawned = pmcSpawned = battleshipSpawned = false;
            if (harborBerth != null) harborBerth.gameObject.SetActive(false);
            nextBossTime = 0f;
        }

        private void FinishBoss()
        {
            if (TankEndgame.Current == TankEndgame.Mode.Endless) minionSpawningLocked = false;
            ClearZones();
            activeBoss = null;
            bossRotor = bossMuzzle = helicopterModel = null;
            nextBossTime = elapsed + 15f;
            if (bombWarning != null) bombWarning.enabled = false;
        }

        private void UpdateBossSpawning()
        {
            if(TankEndgame.Special){SpecialBoss();return;}
            if (activeBoss != null || elapsed < nextBossTime || OperationBlocksBoss || (relayObjective != null && !relayObjective.Secured)) return;
            if (BattleshipScheduled && !battleshipSpawned && elapsed >= StageBossTime(battleshipBossTime))
                SpawnBattleship();
            else if (!helicopterSpawned && helicopterBossPrefab != null && helicopterBossTime > 0f && elapsed >= StageBossTime(helicopterBossTime))
                helicopterSpawned = SpawnBoss(BossKind.Helicopter, helicopterBossPrefab);
            else if (!pmcSpawned && pmcBossPrefab != null && pmcBossTime > 0f && elapsed >= StageBossTime(pmcBossTime))
                pmcSpawned = SpawnBoss(BossKind.Pmc, pmcBossPrefab);
            if (activeBoss != null) earlyBossCalled = false;
        }

        private bool SpawnBoss(BossKind kind, GameObject prefab)
        {
            if (!TryFindSpawn(out var position)) return false;

            ClearMinionsForBossArrival();
            bool airborne = kind == BossKind.Helicopter;
            position.y = airborne ? HelicopterAltitude(position, HelicopterOrbitHeight)
                : TankBattlefield.HeightAt(position) + PmcGroundOffset;
            var body = new GameObject(prefab.name).transform;
            body.SetParent(transform, false);
            body.SetPositionAndRotation(position, Quaternion.identity);
            var model = Instantiate(prefab, body, false).transform;
            model.localScale = Vector3.one * (airborne ? HelicopterModelScale : PmcModelScale);
            if (airborne) { helicopterModel = model; helicopterRestRotation = model.localRotation; }
            bossRotor = model.Find("Main Rotor");
            bossMuzzle = model.Find("Muzzle");

            float durability = BossDurability(airborne ? 18f : 42f);
            bossArrivedAt = elapsed;
            activeBoss = new Unit
            {
                Body = body, Boss = kind, Health = durability, MaxHealth = durability,
                Treads = model.GetComponent<TankTreadMotion>(),
                Gun = model.GetComponent<TankEnemyGunRig>(),
                SpawnOrder = spawnOrder++
            };
            bossPhase = BossPhase.Approach;
            bossTimer = 2.1f;
            rotorAngle = 0f;
            var offset = position - tank.position;
            orbitAngle = Mathf.Atan2(offset.z, offset.x);
            TankEndgame.Discover("Boss."+kind);
            enemies.Add(activeBoss);
            enemyIndex.Add(activeBoss, position);
            return true;
        }

        private void ClearMinionsForBossArrival()
        {
            minionSpawningLocked = true;
            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                var enemy = enemies[i];
                if (enemy.Boss != BossKind.None || enemy.NavalSupport) continue;
                var position = enemy.Body.position;
                enemyIndex.Remove(enemy, position);
                enemies.RemoveAt(i);
                pendingEnemyDeaths.Remove(enemy);
                pendingCollisions.Remove(enemy);
                pendingShiftCollisions.Remove(enemy);
                ReleaseEnemy(enemy);
            }
        }

        private void MoveBoss(Unit unit, float dt)
        {
            if (!unit.Airborne || bossPhase != BossPhase.Recover) TickBossZones(unit,dt);
            bossTimer -= dt;
            if (unit.Boss == BossKind.Battleship)
            {
                MoveBattleship(unit, dt);
                return;
            }

            var previous = unit.Body.position;
            if (unit.Airborne) MoveHelicopter(unit, dt);
            else MovePmc(unit, dt);
            if (previous != unit.Body.position) enemyIndex.Move(unit, previous, unit.Body.position);
        }
    }
}
