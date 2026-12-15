using System.Collections.Generic;
using UnityEngine;

namespace TankSurvivors
{
    /// <summary>
    /// Operations: from stage 2 on, every stage rolls a mission variant on top of the map, and the boss line-up is
    /// randomised too, so the same map plays differently from run to run.
    ///   Assault  - the classic survive-and-kill-the-boss stage.
    ///   Night    - dark battlefield, headlights, enemies only show on radar/minimap up close. Coins worth +1.
    ///   Storm    - sand/snow storm: thick fog, short radar, weather particles. Coins worth +1.
    ///   Uplink   - capture three uplink beacons in order; the boss only comes once all are secured.
    ///   Defense  - a supply depot must survive: some tanks raid it instead of chasing you.
    ///   AceHunt  - fewer tanks, but a heavily armored Ace with a gold bounty arrives regularly.
    /// </summary>
    public sealed partial class TankSurvivalGame
    {
        private enum Operation { Assault, Night, Storm, Uplink, Defense, AceHunt, Escort, Escape, Rescue, Collect, Survival, Count }

        private Operation operation;

        private static string OperationName(Operation op) => op switch
        {
            Operation.Escort => L("수송 호위","ESCORT"),
            Operation.Escape => L("긴급 탈출","EVACUATION"),
            Operation.Rescue => L("아군 구조","RESCUE"),
            Operation.Collect => L("기록 회수","RECOVERY"),
            Operation.Survival => L("한계 생존","ENDURANCE"),
            Operation.Night => L("야간전", "NIGHT RAID"),
            Operation.Storm => L("폭풍 전선", "STORM FRONT"),
            Operation.Uplink => L("통신망 점령", "UPLINK"),
            Operation.Defense => L("보급 기지 방어", "DEPOT DEFENSE"),
            Operation.AceHunt => L("에이스 사냥", "ACE HUNT"),
            _ => L("돌격전", "ASSAULT")
        };

        private static string OperationBrief(Operation op) => op switch
        {
            Operation.Escort => L("수송차를 M까지 인도하세요. 작전 명령으로 정차하거나 다시 부를 수 있습니다.","Escort the truck to M. Use Mission command to hold or follow."),
            Operation.Escape => L("45초 안에 M 지점에 도달하세요. 실패하면 새 경로가 열립니다.","Reach M in 45s. Miss the deadline to reroute."),
            Operation.Rescue => L("M에서 구조를 4초 진행하세요. 잠시 이탈해도 진행도가 유지됩니다.","Rescue the crew at M for 4s. Brief dodges preserve progress."),
            Operation.Collect => L("파란 화살표를 따라 M 지점의 기록 상자 3개를 회수하세요.","Follow the blue arrow to recover three archives marked M."),
            Operation.Survival => L("120초 동안 증원 부대를 버티세요.","Survive reinforcement waves for 120 seconds."),
            Operation.Night => L("근거리에서만 적을 탐지합니다. 코인당 골드 +1", "Darkness: enemies appear on radar only up close. Coins +1"),
            Operation.Storm => L("시야와 레이더 범위가 감소합니다. 코인당 골드 +1", "Low visibility and short radar range. Coins +1"),
            Operation.Uplink => L("거점을 순서대로 점령하세요. 마지막 거점에서 보스를 일찍 호출할 수 있습니다.", "Secure the uplinks in order. Call the boss early at the final beacon."),
            Operation.Defense => L("기지로 향하는 적 포탄을 막으세요. 기지 내구도가 0이 되면 실패합니다.", "Intercept incoming shells. Losing the depot ends the mission."),
            Operation.AceHunt => L("일반 적이 줄고 현상금이 걸린 에이스가 추격합니다.", "Fewer tanks, but armored Aces with gold bounties hunt you"),
            _ => L("적의 공세를 버티고 보스를 격파하세요.", "Survive the assault and destroy the boss")
        };

        // ---------------------------------------------------------------- setup (once per stage load)
        private int stageSeed;
        private void SetupOperation()
        {
            stageSeed = stageEntryStats?.StageSeed ?? 0;
            if(TankEndgame.Current==TankEndgame.Mode.Daily)stageSeed=TankEndgame.Seed;
            if (stageSeed == 0) stageSeed = Random.Range(1, int.MaxValue);
            var previous = Random.state;
            try
            {
                Random.InitState(stageSeed);
                ConfigureOperation((Operation)Random.Range(0, (int)Operation.Count));
            }
            finally { Random.state = previous; }
        }

        private void ConfigureOperation(Operation randomOperation)
        {
            operation = Operation.Assault;
            if (campaignStage >= 1)
            {
                // A resumed save keeps its operation; otherwise roll a fresh one.
                operation = stageEntryStats is { Operation: >= 0 } saved ? (Operation)saved.Operation
                    : randomOperation;
                RollBossLineUp();
            }
            if(TankEndgame.Current==TankEndgame.Mode.Daily)operation=(stageSeed%2==0?Operation.Night:Operation.Storm);
            BuildOperationScene();
            if(TankEndgame.Difficulty>=1 && operation!=Operation.Storm) ApplyStorm();
            if(TankEndgame.Difficulty==2 && operation!=Operation.Night) ApplyNight();
        }

        /// <summary>Randomises which boss guards the stage (the prefabs are set up in every scene).</summary>
        private void RollBossLineUp()
        {
            if (BattleshipScheduled)
            {
                // Harbor: the battleship always comes; sometimes a helicopter escort follows it.
                helicopterBossTime = Random.value < .4f ? battleshipBossTime + 1f : 0f;
                pmcBossTime = 0f;
                return;
            }
            float first = Mathf.Max(helicopterBossTime, pmcBossTime, 60f);
            bool twin = campaignStage >= 2 || Random.value < .15f;
            bool helicopter = Random.value < .5f;
            helicopterBossTime = helicopter || twin ? first : 0f;
            pmcBossTime = !helicopter || twin ? first + 1f : 0f;
        }

        private void BuildOperationScene()
        {
            // Reachability is measured from the spawn: the navigation field is built towards the player.
            streetNavigation?.UpdateTarget(Vector3.zero);
            switch (operation)
            {
                case Operation.Night: ApplyNight(); break;
                case Operation.Storm: ApplyStorm(); break;
                case Operation.Uplink: BuildUplinks(); break;
                case Operation.Defense: BuildDepot(); break;
            }
        }

        private void ResetOperation()
        {
            uplinkIndex = 0;
            uplinkHeld = 0f;
            uplinkContested = earlyBossCalled = false;
            depotHealth = DepotMaxHealth;
            depotLost = false;
            nextAce = 40f;
            acesKilled = 0;
            for (int i = 0; i < uplinks.Count; i++) SetBeaconState(i);
            if (depotRoot != null) depotRoot.gameObject.SetActive(true);
        }

        // ---------------------------------------------------------------- shared effects
        private int OperationCoinBonus => operation is Operation.Night or Operation.Storm ? 1 : 0;
        private int OperationCapPenalty => operation == Operation.AceHunt ? 2 : 0;

        /// <summary>Beyond this distance enemies are hidden from radar, minimap and markers.</summary>
        private float EnemyDetectRange => TankEndgame.Difficulty==2?32f:TankEndgame.Difficulty==1?44f:operation switch { Operation.Night => 38f, Operation.Storm => 46f, _ => float.MaxValue };
        private float RadarRange => elapsed < scanUntil ? 120f : (operation == Operation.Storm || TankEndgame.Difficulty>0) ? 45f : 80f;

        /// <summary>Gates the boss behind the operation objective.</summary>
        private bool OperationBlocksBoss => MissionPending || (operation == Operation.Uplink && uplinkIndex < uplinks.Count);

        private void TickOperation(float dt)
        {
            switch (operation)
            {
                case Operation.Uplink: TickUplink(dt); break;
                case Operation.AceHunt: TickAces(); break;
            }
        }

        // ---------------------------------------------------------------- night / storm
        private void ApplyNight()
        {
            var sun = RenderSettings.sun != null ? RenderSettings.sun : FindDirectionalLight();
            if (sun != null)
            {
                sun.intensity *= .12f;
                sun.color = new Color(.55f, .65f, 1f);
            }
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.07f, .08f, .13f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(.02f, .03f, .06f);
            RenderSettings.fogStartDistance = 25f;
            RenderSettings.fogEndDistance = 90f;
            if (arenaCamera != null) arenaCamera.backgroundColor = RenderSettings.fogColor;
            if (arenaCamera != null) arenaCamera.clearFlags = CameraClearFlags.SolidColor;
        }

        private void AttachHeadlights()
        {
            if ((operation != Operation.Night && TankEndgame.Difficulty<2) || tank == null || tank.Find("Headlight") != null) return;
            var beam = new GameObject("Headlight").AddComponent<Light>();
            beam.transform.SetParent(tank, false);
            beam.transform.localPosition = new Vector3(0f, 1.1f, 1.2f);
            beam.transform.localRotation = Quaternion.Euler(12f, 0f, 0f);
            beam.type = LightType.Spot;
            beam.range = 55f;
            beam.spotAngle = 75f;
            beam.intensity = 25f;
            beam.color = new Color(1f, .95f, .8f);
            var glow = new GameObject("Tank glow").AddComponent<Light>();
            glow.transform.SetParent(tank, false);
            glow.transform.localPosition = new Vector3(0f, 3f, 0f);
            glow.type = LightType.Point;
            glow.range = 14f;
            glow.intensity = 4f;
            glow.color = new Color(.7f, .8f, 1f);
        }

        private void ApplyStorm()
        {
            bool snow = gameObject.scene.name.Contains("Winter");
            bool cityRain = gameObject.scene.name is "UrbanCrossroads" or TankCampaign.RailScene or TankCampaign.AirbaseScene or "FreightTerminal" or TankCampaign.DowntownScene or TankCampaign.RefineryScene;
            var tint = snow ? new Color(.82f, .86f, .9f)
                : cityRain ? new Color(.36f, .46f, .53f) : new Color(.78f, .62f, .42f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = tint;
            RenderSettings.fogStartDistance = 6f;
            RenderSettings.fogEndDistance = 62f;
            if (arenaCamera != null)
            {
                arenaCamera.clearFlags = CameraClearFlags.SolidColor;
                arenaCamera.backgroundColor = tint;
                var particleTint = snow ? new Color(1f, 1f, 1f, .8f)
                    : cityRain ? new Color(.68f, .83f, .98f, .58f) : new Color(.86f, .72f, .5f, .6f);
                stormEmitter = battleEffects.StartWeather(arenaCamera.transform, particleTint, snow);
            }
            var sun = RenderSettings.sun != null ? RenderSettings.sun : FindDirectionalLight();
            if (sun != null) sun.intensity *= .6f;
        }

        private static Light FindDirectionalLight()
        {
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.type == LightType.Directional) return light;
            return null;
        }

        // ---------------------------------------------------------------- shared placement / models
        private static Material operationMaterial;
        private static MaterialPropertyBlock tintBlockInstance;
        // Created lazily: Unity objects may not be constructed from a MonoBehaviour field/static initializer.
        private static MaterialPropertyBlock tintBlock => tintBlockInstance ??= new MaterialPropertyBlock();

        private static GameObject CreatePart(Transform parent, string label, PrimitiveType shape, Vector3 position, Vector3 scale, bool cover)
        {
            var part = GameObject.CreatePrimitive(shape);
            part.name = label;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            if (cover) part.layer = TankBattlefield.CoverLayer;
            else Destroy(part.GetComponent<Collider>());
            return part;
        }

        private static Transform Block(Transform parent, string label, PrimitiveType shape, Vector3 position, Vector3 scale, Color color, bool cover = false)
        {
            var part = CreatePart(parent, label, shape, position, scale, cover);
            var renderer = part.GetComponent<MeshRenderer>();
            if (operationMaterial == null)
                operationMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Operation props" };
            renderer.sharedMaterial = operationMaterial;
            tintBlock.SetColor("_BaseColor", color);
            renderer.SetPropertyBlock(tintBlock);
            return part.transform;
        }

        /// <summary>An open, reachable spot between minRange and maxRange of 'around', away from 'avoid' points.</summary>
        private bool FindOpenSpot(Vector3 around, float minRange, float maxRange, List<Vector3> avoid, float spacing, out Vector3 spot)
        {
            float edge = arenaLimit - 8f;
            for (int i = 0; i < 80; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                var candidate = around + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Random.Range(minRange, maxRange);
                if (Mathf.Abs(candidate.x) > edge || candidate.z < -edge || candidate.z > NorthTravelLimit(edge)) continue;
                if (TankBattlefield.CoverAt(candidate, 3f)) continue;
                if (streetNavigation != null && !streetNavigation.CanReach(candidate)) continue;
                bool crowded = false;
                foreach (var other in avoid)
                    if ((other - candidate).sqrMagnitude < spacing * spacing) { crowded = true; break; }
                if (crowded) continue;
                candidate.y = TankBattlefield.HeightAt(candidate);
                spot = candidate;
                return true;
            }
            spot = around;
            return false;
        }

        // ---------------------------------------------------------------- uplink
        private const float UplinkRadius = 7.5f, UplinkHoldTime = 7f;
        private readonly List<Transform> uplinks = new();
        private readonly List<Renderer> uplinkRings = new();
        private int uplinkIndex;
        private float uplinkHeld;
        private bool uplinkContested, earlyBossCalled;
        private bool CanCallUplinkBoss => operation == Operation.Uplink && uplinks.Count > 0
            && uplinkIndex == uplinks.Count && CanCallFirstBoss;
        private bool CanCallRelayBoss => relayObjective != null && relayObjective.Secured && CanCallFirstBoss;
        private bool CanCallFirstBoss => !TankEndgame.Special && health > 0 && !earlyBossCalled
            && !helicopterSpawned && !pmcSpawned && !battleshipSpawned && BossCountdown > 0f;
        private bool AtFinalUplink => Reached(ActiveUplink, UplinkRadius);

        private void CallFirstBoss()
        {
            earlyBossCalled = true;
            PushEvent(L("보스 조기 호출 · 신호 송신", "Early boss call transmitted"));
            UpdateBossSpawning();
        }

        private Vector3 ActiveUplink => uplinks[Mathf.Min(uplinkIndex, uplinks.Count - 1)].position;

        private readonly List<Mesh> captureBoundaryMeshes = new();

        private void FitCaptureBoundary(Transform ring)
        {
            // Raised visual sidewalks sit above the collision ground. The boundary also follows uneven terrain.
            const float surfaceClearance = .28f;
            var filter = ring.GetComponent<MeshFilter>();
            var mesh = filter.mesh;
            captureBoundaryMeshes.Add(mesh);
            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                var world = ring.TransformPoint(vertices[i]);
                world.y = TankBattlefield.HeightAt(world) + surfaceClearance;
                vertices[i] = ring.InverseTransformPoint(world);
            }
            mesh.vertices = vertices;
            mesh.RecalculateBounds();
        }

        private void BuildUplinks()
        {
            var beaconVisual = Resources.Load<GameObject>("CivicOperations/SurveyRelay");
            var captureDial = Resources.Load<GameObject>("CivicOperations/CaptureDial");
            var placed = new List<Vector3> { Vector3.zero };
            var from = Vector3.zero;
            for (int i = 0; i < 3; i++)
            {
                if (!FindOpenSpot(from, 32f, 58f, placed, 26f, out var spot)) continue;
                placed.Add(spot);
                from = spot;
                var root = new GameObject($"Uplink beacon {i + 1}").transform;
                root.SetParent(transform, false);
                root.position = spot;
                Transform ring;
                if (captureDial)
                {
                    ring = Instantiate(captureDial, root, false).transform;
                    ring.localScale = new Vector3(UplinkRadius, 1f, UplinkRadius);
                    FitCaptureBoundary(ring);
                }
                else
                {
                    ring = Block(root, "Capture ring", PrimitiveType.Cylinder, new Vector3(0f, .05f, 0f),
                        new Vector3(UplinkRadius * 2f, .04f, UplinkRadius * 2f), new Color(.3f, .9f, .9f, 1f));
                }
                if (beaconVisual)
                    Instantiate(beaconVisual, root, false);
                else
                {
                    Block(root, "Mast", PrimitiveType.Cylinder, new Vector3(0f, 2.5f, 0f), new Vector3(.25f, 2.5f, .25f), new Color(.75f, .78f, .8f));
                    Block(root, "Dish", PrimitiveType.Sphere, new Vector3(0f, 5.2f, 0f), new Vector3(1.6f, .5f, 1.6f), new Color(.85f, .88f, .9f));
                    Block(root, "Base", PrimitiveType.Cube, new Vector3(0f, .45f, 0f), new Vector3(1.6f, .9f, 1.6f), new Color(.3f, .33f, .35f));
                }
                uplinks.Add(root);
                uplinkRings.Add(ring.GetComponent<Renderer>());
            }
            for (int i = 0; i < uplinks.Count; i++) SetBeaconState(i);
        }

        private void SetBeaconState(int i)
        {
            if (i >= uplinkRings.Count) return;
            var color = i < uplinkIndex ? new Color(.3f, .95f, .45f) : i == uplinkIndex ? new Color(1f, .7f, .2f) : new Color(.45f, .5f, .55f);
            tintBlock.SetColor("_BaseColor", color);
            uplinkRings[i].SetPropertyBlock(tintBlock);
        }

        private void TickUplink(float dt)
        {
            if (uplinkIndex >= uplinks.Count)
            {
                if (CanCallUplinkBoss && AtFinalUplink && TankBindings.Pressed(TankAction.MissionCommand)) CallFirstBoss();
                return;
            }
            var center = ActiveUplink;
            bool inside = Flat(tank.position - center).sqrMagnitude <= UplinkRadius * UplinkRadius;
            uplinkContested = false;
            if (inside)
                foreach (var enemy in enemyIndex.Query(center, center, UplinkRadius))
                    if (!enemy.Airborne && Flat(enemy.Body.position - center).sqrMagnitude <= UplinkRadius * UplinkRadius)
                    {
                        uplinkContested = true;
                        break;
                    }
            if (!inside || uplinkContested) return;
            uplinkHeld += dt;
            if (uplinkHeld < UplinkHoldTime) return;
            uplinkHeld = 0f;
            uplinkIndex++;
            AwardGold(3 * CoinValue);
            health = CountRecovery(Mathf.Min(MaxHealth, health + 10));
            sound?.Play(TankAudio.Sound.LevelUp, .6f, 0f);
            PushEvent(uplinkIndex >= uplinks.Count ? L("통신망 확보 완료", "All uplinks secured") : (TankGui.Ko ? $"거점 {uplinkIndex}/{uplinks.Count} 확보" : $"Uplink {uplinkIndex}/{uplinks.Count} secured"));
            for (int i = 0; i < uplinks.Count; i++) SetBeaconState(i);
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }

        // ---------------------------------------------------------------- depot defense
        private const float DepotMaxHealth = 100f, DepotAttackRange = 9f;
        private Transform depotRoot;
        private Collider depotHull;
        private Vector3 depotPosition;
        private float depotHealth = DepotMaxHealth;
        private bool depotLost;
        private bool DepotActive => operation == Operation.Defense && depotRoot != null && !depotLost;

        private void BuildDepot()
        {
            if (!FindOpenSpot(Vector3.zero, 10f, 22f, new List<Vector3>(), 0f, out depotPosition)) return;
            depotRoot = new GameObject("Supply depot").transform;
            depotRoot.SetParent(transform, false);
            depotRoot.position = depotPosition;
            var depotVisual = Resources.Load<GameObject>("CivicOperations/DispatchDepot");
            var crateVisual = Resources.Load<GameObject>("CivicOperations/TransitCrate");
            if (depotVisual && crateVisual)
            {
                depotHull = Instantiate(depotVisual, depotRoot, false).GetComponentInChildren<BoxCollider>();
                for (int i = 0; i < 4; i++)
                {
                    var crate = Instantiate(crateVisual, depotRoot, false);
                    crate.transform.localPosition = new Vector3(-4.6f + i % 2 * 1.2f, .55f + i / 2 * 1.1f, -1f + i % 2 * .3f);
                    if (i >= 2) continue;
                    crate.layer = TankBattlefield.CoverLayer;
                    crate.AddComponent<BoxCollider>().size = Vector3.one * 1.1f;
                }
            }
            else
            {
                var olive = new Color(.36f, .4f, .28f);
                depotHull = Block(depotRoot, "Bunker", PrimitiveType.Cube, new Vector3(0f, 1.4f, 0f), new Vector3(6f, 2.8f, 5f), olive, cover: true).GetComponent<BoxCollider>();
                Block(depotRoot, "Roof", PrimitiveType.Cube, new Vector3(0f, 2.95f, 0f), new Vector3(6.6f, .3f, 5.6f), new Color(.25f, .27f, .2f));
                Block(depotRoot, "Door", PrimitiveType.Cube, new Vector3(0f, 1f, 2.52f), new Vector3(2.2f, 2f, .1f), new Color(.15f, .15f, .14f));
                for (int i = 0; i < 4; i++)
                    Block(depotRoot, "Crate", PrimitiveType.Cube, new Vector3(-4.6f + (i % 2) * 1.2f, .55f + (i / 2) * 1.1f, -1f + (i % 2) * .3f),
                        Vector3.one * 1.1f, new Color(.55f, .42f, .24f), cover: i < 2);
                Block(depotRoot, "Antenna", PrimitiveType.Cylinder, new Vector3(2.2f, 4.6f, -1.6f), new Vector3(.1f, 1.6f, .1f), new Color(.7f, .7f, .7f));
                Block(depotRoot, "Flag", PrimitiveType.Cube, new Vector3(2.65f, 5.7f, -1.6f), new Vector3(.9f, .55f, .04f), new Color(.2f, .75f, .7f));
            }
            Physics.SyncTransforms();
            streetNavigation?.RefreshCover(new Bounds(depotPosition, new Vector3(8f, 4f, 8f)));
        }

        private void DamageDepot(int amount)
        {
            if (!DepotActive || stageCleared || health <= 0 || amount <= 0) return;
            depotHealth = Mathf.Max(0f, depotHealth - amount);
            if (depotHealth > 0f) return;
            depotLost = true;
            battleEffects.TankExplosion(depotPosition + Vector3.up * 1.5f);
            depotRoot.gameObject.SetActive(false);
            PushEvent(L("보급 기지 파괴 · 작전 실패", "Depot destroyed - mission failed"));
            // Losing the objective ends this attempt even with a damage-reduction build.
            health=0;
            tank.gameObject.SetActive(false);
            SetPointerCapture(false);
        }

        /// <summary>About a third of new tanks raid the depot, at most three at a time so it can be defended.</summary>
        private bool RollDepotRaider()
        {
            if (!DepotActive || Random.value >= .35f) return false;
            int raiders = 0;
            foreach (var enemy in enemies) if (enemy.DepotRaider) raiders++;
            return raiders < 3;
        }

        // ---------------------------------------------------------------- ace hunt
        private float nextAce = 40f;
        private int acesKilled;

        private void TickAces()
        {
            if (elapsed < nextAce || activeBoss != null) return;
            nextAce = elapsed + 50f;
            if (!SpawnEnemy()) { nextAce = elapsed + 3f; return; }
            var ace = enemies[^1];
            ace.Role = EnemyRole.Elite;
            ace.Ace = true;
            ace.Trait = (Trait)Random.Range(1,5);
            ace.Health = ace.MaxHealth = ace.Health * 4f;
            ace.Body.localScale = Vector3.one * (EnemyModelScale * 1.35f);
            ace.DisplayName = null;
            ace.DisplayName = "ACE " + UnitName(ace).Replace("Elite ", "");
            sound?.Play(TankAudio.Sound.Warning, .7f, 0f);
            PushEvent(L("에이스 발견 · ", "Ace sighted: ") + ace.DisplayName);
        }

        /// <summary>Operation-specific rewards when a regular tank is destroyed.</summary>
        private void OnOperationKill(Unit enemy, Vector3 position)
        {
            if (!enemy.Ace) return;
            acesKilled++;
            AwardGold(8 * CoinValue);
            SpawnPickup(position + Vector3.forward * 1.6f, true);
            PushEvent((TankGui.Ko ? $"에이스 격파  +{8 * CoinValue} G" : $"Ace destroyed  +{8 * CoinValue} G"));
        }

        // ---------------------------------------------------------------- HUD hooks
        private string OperationObjective()
        {
            if (MissionPending) return MissionText();
            switch (operation)
            {
                case Operation.Uplink when uplinkIndex < uplinks.Count:
                    if (Flat(tank.position - ActiveUplink).sqrMagnitude <= UplinkRadius * UplinkRadius)
                        return uplinkContested ? (TankGui.Ko ? $"거점 {uplinkIndex+1}/{uplinks.Count} 교전 중 · 구역 내 적 제거" : $"UPLINK {uplinkIndex + 1}/{uplinks.Count} CONTESTED - CLEAR THE ZONE")
                            : (TankGui.Ko ? $"거점 {uplinkIndex+1}/{uplinks.Count} 점령 중  {Mathf.RoundToInt(uplinkHeld/UplinkHoldTime*100f)}%" : $"SECURING UPLINK {uplinkIndex + 1}/{uplinks.Count}  {Mathf.RoundToInt(uplinkHeld / UplinkHoldTime * 100f)}%");
                    return (TankGui.Ko ? $"거점 {uplinkIndex+1}/{uplinks.Count} 점령  {Mathf.CeilToInt(Flat(ActiveUplink-tank.position).magnitude)} m" : $"CAPTURE UPLINK {uplinkIndex + 1}/{uplinks.Count}  {Mathf.CeilToInt(Flat(ActiveUplink - tank.position).magnitude)} m");
                case Operation.Uplink when earlyBossCalled:
                    return L("호출 송신 · 응답 대기", "Call sent · awaiting response");
                case Operation.Uplink when CanCallUplinkBoss:
                    string command = AtFinalUplink ? $"[{TankBindings.KeyName(TankAction.MissionCommand)}] " + L("보스 조기 호출", "Call boss now")
                        : L("조기 호출은 마지막 거점에서", "Return to final uplink to call early");
                    return command + L(" · 자동 출현 ", " · Auto arrival ") + Mathf.CeilToInt(BossCountdown) + "s";
                case Operation.Defense when DepotActive && activeBoss == null:
                    return (TankGui.Ko ? $"보급 기지 방어  {Mathf.CeilToInt(depotHealth)}%" : $"DEFEND THE DEPOT  {Mathf.CeilToInt(depotHealth)}%");
                case Operation.AceHunt when activeBoss == null:
                    return (TankGui.Ko ? $"에이스 {acesKilled}대 격파" : $"ACE HUNT  -  {acesKilled} destroyed");
            }
            return null;
        }

        private long OperationObjectiveKey()
        {
            if (MissionPending) return HudLabel.Key(50+(int)operation, Mathf.FloorToInt(elapsed*5), missionProgress);

            switch (operation)
            {
                case Operation.Uplink when uplinkIndex < uplinks.Count:
                    bool inside = Flat(tank.position - ActiveUplink).sqrMagnitude <= UplinkRadius * UplinkRadius;
                    return HudLabel.Key(10 + uplinkIndex, inside ? (uplinkContested ? 1 : 2) : 0,
                        inside ? Mathf.RoundToInt(uplinkHeld / UplinkHoldTime * 100f) : Mathf.CeilToInt(Flat(ActiveUplink - tank.position).magnitude));
                case Operation.Uplink when earlyBossCalled:
                    return HudLabel.Key(15);
                case Operation.Uplink when CanCallUplinkBoss:
                    return HudLabel.Key(16, AtFinalUplink ? 1 : 0, Mathf.CeilToInt(BossCountdown), TankBindings.Version);
                case Operation.Defense when DepotActive && activeBoss == null:
                    return HudLabel.Key(20, Mathf.CeilToInt(depotHealth));
                case Operation.AceHunt when activeBoss == null:
                    return HudLabel.Key(30, acesKilled);
            }
            return 0;
        }

        private void OperationStatusMarkers(ref int count)
        {
            if (count >= objectiveMarkers.Length) return;
            if (operation == Operation.Uplink && uplinks.Count > 0)
                objectiveMarkers[count++] = ("U", uplinkIndex >= uplinks.Count ? WtCyan : WtOrange);
            else if (operation == Operation.Defense && depotRoot != null)
                objectiveMarkers[count++] = ("D", depotHealth > 40f ? WtCyan : WtRed);
        }

        private void OperationTapeMarkers(float heading, float perDegree, float span)
        {
            if (operation == Operation.Uplink && uplinkIndex < uplinks.Count) TapeMarker(ActiveUplink, heading, perDegree, span, "U", WtOrange);
            else if (CanCallUplinkBoss) TapeMarker(ActiveUplink, heading, perDegree, span, "U", WtCyan);
            if (DepotActive) TapeMarker(depotPosition, heading, perDegree, span, "D", WtCyan);
        }

        private void OperationMinimap(float x, float y, float size)
        {
            if (operation == Operation.Uplink)
                for (int i = 0; i < uplinks.Count; i++)
                    Diamond(MapPoint(uplinks[i].position, x, y, size, out _), 7f,
                        i < uplinkIndex ? WtCyan : i == uplinkIndex ? WtOrange : WtGrey, "U");
            if (DepotActive) Diamond(MapPoint(depotPosition, x, y, size, out _), 8f, WtCyan, "D");
        }

        private void OperationWorldMarkers()
        {
            if (operation == Operation.Uplink && uplinkIndex < uplinks.Count)
                WorldMarker(ActiveUplink + Vector3.up * 7f, "U", WtOrange, true);
            else if (CanCallUplinkBoss) WorldMarker(ActiveUplink + Vector3.up * 7f, "U", WtCyan, true);
            if (DepotActive)
            {
                WorldMarker(depotPosition + Vector3.up * 7f, "D", depotHealth > 40f ? WtCyan : WtRed, true);
                var p = arenaCamera.WorldToScreenPoint(depotPosition + Vector3.up * 7f);
                if (p.z > 0f)
                {
                    var d = new Vector2(p.x, Screen.height - p.y) / hudScale;
                    Box(d.x - 31f, d.y - 26f, 62f, 7f, new Color(0f, 0f, 0f, .6f));
                    Box(d.x - 30f, d.y - 25f, 60f * depotHealth / DepotMaxHealth, 5f, depotHealth > 40f ? WtCyan : WtRed);
                }
            }
        }

        private void DrawOperationBanner()
        {
            Unit arrival = BannerBoss;
            bool boss = arrival != null;
            if (!boss && (stageIntro == null || elapsed >= 5f || activeBoss != null)) return;
            bool vanguard = boss && arrival == veteran;
            float age = boss ? elapsed - (vanguard ? vanguardCueAt : bossCueAt) : elapsed;
            float life = boss ? BossBannerDuration : 5f;
            float alpha = Mathf.SmoothStep(0f, 1f, age / .22f) *
                          Mathf.SmoothStep(0f, 1f, (life - age) / .62f);
            float cx = hudWidth * .5f, width = boss ? 540f : Mathf.Min(860f, hudWidth - 48f);
            float left = cx - width * .5f;
            float y = (vanguard ? 223f : 281f) + (reducedMotion ? 0f : 6f * (1f - alpha));
            Color accent = boss ? new Color(1f, .39f, .26f, alpha) : new Color(1f, .79f, .39f, alpha);
            Box(left, y, width, 82f, new Color(.028f, .045f, .061f, .8f * alpha));
            float reveal = reducedMotion ? 1f : Mathf.SmoothStep(0f, 1f, age / .36f);
            Box(left, y, width * reveal, 2f, accent);
            Box(left, y, 4f, 82f, accent);
            if (boss) Box(left + width - 4f, y, 4f, 82f, accent);
            Text(left, y + 7f, width, 34f, boss ? L("경고   /   보스 출현", "WARNING   /   BOSS INBOUND") : stageIntro,
                boss ? 18 : 24, accent, TextAnchor.MiddleCenter, true);
            Text(left, y + 39f, width, 33f, boss ? UnitName(arrival) : OperationBrief(operation),
                boss ? 24 : 16, new Color(.96f, .99f, 1f, alpha), TextAnchor.MiddleCenter, boss);
            if (vanguard) DrawVanguardHealth(y + 76f);
        }
    }
}
