using UnityEngine;

namespace TankSurvivors
{
    /// <summary>
    /// Tank skills (Space), branching routes between stages and weapon evolutions.
    /// </summary>
    public sealed partial class TankSurvivalGame
    {
        // ================================================================ tank skills
        private float SmokeRadius => Kit(1) ? 14f : 9f;
        private float SmokeTime => Kit(2) ? 9f : 6f;
        private float skillReadyAt, smokeUntil, dashUntil, dashImmuneUntil;
        private Vector3 smokeCenter;

        private TankModel SkillModel => TankLoadout.Selected.Model;
        private float bossArrivedAt;
        private float SkillCooldown => (mastery > 0 ? .8f : 1f) * (SkillModel switch { TankModel.Hifumi => 9f, TankModel.Cherino => 14f, _ => 18f });
        private string SkillName => SkillModel switch { TankModel.Hifumi => L("돌진", "DASH"), TankModel.Cherino => L("일제사격", "SALVO"), _ => L("연막", "SMOKE") };
        private float SkillCharge => Mathf.Clamp01(1f - (skillReadyAt - elapsed) / SkillCooldown);
        private bool Dashing => elapsed < dashUntil;

        /// <summary>Inside a smoke screen enemies lose the lock and hold fire.</summary>
        private bool PlayerConcealed
        {
            get
            {
                if (elapsed >= smokeUntil || tank == null) return false;
                var offset = tank.position - smokeCenter;
                offset.y = 0f;
                return offset.sqrMagnitude < SmokeRadius * SmokeRadius;
            }
        }

        private void ResetSkills()
        {
            skillReadyAt = smokeUntil = dashUntil = dashImmuneUntil = 0f;
        }

        private void TryUseSkill()
        {
            if (health <= 0) return;
            if (elapsed < skillReadyAt)
            {
                sound?.Play(TankAudio.Sound.Click, .5f, 0f);
                return;
            }
            skillReadyAt = elapsed + SkillCooldown;
            trainingRange?.SkillUsed();
            switch (SkillModel)
            {
                case TankModel.Hifumi:
                    // Burst of speed: shells can't hurt the tank and ramming hits much harder.
                    dashUntil = elapsed + (Kit(1) ? 1.7f : 1.1f);
                    dashImmuneUntil = dashUntil + (Kit(2) ? 1.25f : .25f);
                    Heal((Kit(4) ? 10 : 0) + (mastery == 2 ? 15 : 0));
                    sound?.Play(TankAudio.Sound.Clank, .8f);
                    break;
                case TankModel.Cherino:
                    CastSalvo();
                    if (mastery == 2) repeatAt = elapsed + .6f;
                    if (Kit(4)) safeUntil = elapsed + 2f;
                    break;
                default:
                    if (Kit(4)) safeUntil = elapsed + 2f;
                    smokeCenter = tank.position;
                    smokeUntil = elapsed + SmokeTime;
                    battleEffects.SmokeScreen(tank.position + Vector3.up * .4f, SmokeTime, SmokeRadius);
                    break;
            }
        }

        // ================================================================ branching routes
        private enum Route { Standard, Hazard, Calm }

        private Route route;
        private Route nextRoute;
        private string nextScene;

        private float RouteSpawnFactor => route == Route.Hazard ? .85f : route == Route.Calm ? 1.4f : 1f;
        private int RouteCapBonus => route == Route.Hazard ? 2 : route == Route.Calm ? -3 : 0;
        /// <summary>On the calm road enemy crews also reload more slowly.</summary>
        private float RouteReload => route == Route.Calm ? 1.2f : 1f;
        private float RouteDurability => route == Route.Hazard ? 1f : 0f;
        private float RouteEliteBonus => route == Route.Hazard ? .08f : 0f;
        private int CoinValue => (route == Route.Hazard ? 2 : 1) + OperationCoinBonus;
        private float ShopDiscount => route == Route.Calm ? .7f : 1f;

        private string RouteTag => route switch { Route.Hazard => L("  [위험]", "  [HAZARD]"), Route.Calm => L("  [안전]", "  [CALM]"), _ => "" };

        /// <summary>Route 0: the hard road (tougher, denser, double gold). Route 1: the quiet road (fewer tanks, cheaper shop).</summary>
        private static Route RouteKind(int option) => option == 0 ? Route.Hazard : Route.Calm;

        /// <summary>The two maps offered for the next stage (rolled when the stage is cleared).</summary>
        private readonly string[] routeScenes = new string[2];

        private readonly Operation[] routeOperations = new Operation[2];
        private Operation nextOperation;
        private void RollRouteScenes()
        {
            if (FinalStage) return;
            routeOperations[0] = (Operation)Random.Range(0, (int)Operation.Count);
            routeOperations[1] = (Operation)(((int)routeOperations[0] + Random.Range(1, (int)Operation.Count)) % (int)Operation.Count);
            routeScenes[0] = TankCampaign.RandomScene(campaignStage + 1);
            routeScenes[1] = TankCampaign.RandomScene(campaignStage + 1, routeScenes[0]);
        }

        private string RouteSceneLabel(int option) => TankCampaign.Label(campaignStage + 1, routeScenes[option]);

        private string RouteDescription(int option) => option == 0
            ? L("위험 · 강한 적과 정예 증가, 기본 골드 2배", "HAZARD: tougher foes, more elites, 2x gold")
            : campaignStage + 2 == TankCampaign.StageCount ? L("안전 · 적 수 감소, 즉시 체력 25 회복", "CALM: fewer foes, repair +25 HP") : L("안전 · 적 수 감소, 상점 30% 할인", "CALM: fewer foes, shop 30% cheaper");

        private void ChooseRoute(int option)
        {
            if (!stageCleared || FinalStage || upgrades > 0) return;
            nextRoute = RouteKind(option);
            nextOperation = routeOperations[option];
            if (option == 1 && campaignStage + 2 == TankCampaign.StageCount)
                health = CountRecovery(Mathf.Min(MaxHealth, health + 25));
            nextScene = routeScenes[option];
            ContinueStage();
        }

        // ================================================================ weapon evolutions
        [System.Flags]
        private enum Evolution { None = 0, Railgun = 1, Cluster = 2, Autocannon = 4, Juggernaut = 8, Dynamo = 16, Bastion = 32, Reactor = 64, Pulse = 128, Salvage = 256, RicochetPlus = 512 }

        private int evolutions;
        private bool Has(Evolution evolution) => (evolutions & (int)evolution) != 0;

        private static Evolution EvolutionOf(UpgradeId id) => id switch
        {
            UpgradeId.Railgun => Evolution.Railgun,
            UpgradeId.Cluster => Evolution.Cluster,
            UpgradeId.Autocannon => Evolution.Autocannon,
            UpgradeId.Juggernaut => Evolution.Juggernaut,
            UpgradeId.Dynamo => Evolution.Dynamo,
            UpgradeId.Bastion => Evolution.Bastion,
            UpgradeId.Reactor => Evolution.Reactor,
            UpgradeId.Pulse => Evolution.Pulse,
            UpgradeId.Salvage => Evolution.Salvage,
            UpgradeId.RicochetPlus => Evolution.RicochetPlus,
            _ => Evolution.None
        };

        private static bool IsEvolution(UpgradeId id) => EvolutionOf(id) != Evolution.None;

        /// <summary>Evolutions unlock when two upgrade lines are built up far enough.</summary>
        private bool EvolutionReady(UpgradeId id) => !Has(EvolutionOf(id)) && id switch
        {
            UpgradeId.Dynamo => speed >= 10.5f && ramArmor >= .25f,
            UpgradeId.Bastion => regenLevel >= 1 && maxHealthBonus >= 20,
            UpgradeId.Reactor => volatileLevel >= 1 && splashRadius > 0f,
            UpgradeId.Pulse => regenLevel >= 1 && magnetBonus > 0f,
            UpgradeId.Salvage => magnetBonus >= 1.2f && volatileLevel >= 1,
            UpgradeId.RicochetPlus => ricochetLevel >= 1 && pierce >= 1,
            UpgradeId.Railgun => pierce >= 2 && damage >= 3,
            UpgradeId.Cluster => multishot >= 1 && splashRadius >= 2.5f,
            UpgradeId.Autocannon => fireInterval <= .55f && multishot >= 1,
            UpgradeId.Juggernaut => ramArmor >= .25f && maxHealthBonus >= 20,
            _ => false
        };

        private void ApplyEvolution(UpgradeId id)
        {
            evolutions |= (int)EvolutionOf(id);
            switch (id)
            {
                case UpgradeId.Railgun: pierce = 99; damage += 2; break;
                case UpgradeId.Cluster: splashRadius += 1f; break;
                case UpgradeId.Autocannon: fireInterval = Mathf.Max(.12f, fireInterval * .6f); break;
                case UpgradeId.Juggernaut: maxHealthBonus += 50; health = CountRecovery(Mathf.Min(MaxHealth, health + 50)); break;
            }
            PushEvent(L("진화 완료 · ", "Weapon evolved: ") + (id >= UpgradeId.Dynamo ? SpecialText(id, false) : UpgradeTitle(id)));
        }
    }
}
