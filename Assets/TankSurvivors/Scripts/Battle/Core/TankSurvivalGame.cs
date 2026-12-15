using UnityEngine;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame : MonoBehaviour
    {
        [SerializeField] private Transform[] ambientSmokeSources;
        [SerializeField] private TankTrainingRange trainingRange;
        private TankNeutralVehicle[] neutralVehicles;
        private TankBattleEffects battleEffects;
        private TankVisualPool visualPool;
        private float elapsed;
        private bool snowMap;
        private int health, kills;

        private void Start()
        {
            useGUILayout = false;
            battleEffects = gameObject.AddComponent<TankBattleEffects>();
            visualPool = gameObject.AddComponent<TankVisualPool>();
            string sceneName = gameObject.scene.name;
            campaignStage = TankCampaign.IndexOf(sceneName);
            stageEntryStats = TankCampaign.TakeProgress(sceneName);
            snowMap = sceneName.IndexOf("Winter", System.StringComparison.OrdinalIgnoreCase) >= 0
                || sceneName.IndexOf("Snow", System.StringComparison.OrdinalIgnoreCase) >= 0
                || sceneName.IndexOf("Ice", System.StringComparison.OrdinalIgnoreCase) >= 0;
            neutralVehicles = FindObjectsByType<TankNeutralVehicle>(FindObjectsSortMode.None);
            crushableProps = FindObjectsByType<TankCrushableProp>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (ambientSmokeSources != null)
                foreach (var source in ambientSmokeSources)
                    if (source != null) battleEffects.StartAmbientSmoke(source);
            selectedTrail = TankEndgame.Get("trail" + TankLoadout.Selection);
            BindHudActions();
            sound = gameObject.AddComponent<TankAudio>();
            SetupOperation();
            BuildField();
            ResetRun();
            sound.Initialize(tank, StageMusicResource);
            SaveCheckpoint();
            if (campaignStage >= 0 && !stageEntryStats.HasValue && !TankEndgame.Special
                && PlayerPrefs.GetInt(ControlsSeenKey, 0) == 0)
                OpenControlsHelp(true);
        }

        private void ResetRun()
        {
            stageCleared = leavingStage = false;
            battleEffects?.Clear();
            RestoreNeutralVehicles();
            RestoreCrushableProps();
            foreach (var enemy in enemies) ReleaseEnemy(enemy);
            foreach (var shot in shots) visualPool.Return(shot.Visual);
            ClearPickups();
            ResetSupply();
            enemies.Clear();
            enemyIndex.Clear();
            ResetBosses();
            ResetHarborSupport();
            railCrossing?.ResetCrossing();
            relayObjective?.ResetObjective();
            spawnOrder = 0;
            previousEnemyModel = -1;
            pendingCollisions.Clear();
            pendingShiftCollisions.Clear();
            pendingEnemyDeaths.Clear();
            shots.Clear();
            if (tank == null){BuildTank();TankEndgame.Style(tank,TankLoadout.Selection);}
            if (dashAfterimage == null)
                dashAfterimage = GetComponent<TankAfterimage>() ?? gameObject.AddComponent<TankAfterimage>();
            dashAfterimage.Initialize(tank, TankLoadout.Selected.Model == TankModel.Cherino);
            dashAfterimage.Clear();
            AttachHeadlights();
            ResetOperation();
            tank.gameObject.SetActive(true);
            StopShiftDash();
            driveSpeed = 0f;
            shiftCameraPush = 0f;
            driveHeading = Quaternion.identity;
            var spawn = Vector3.up * TankBattlefield.HeightAt(Vector3.zero);
            tank.SetPositionAndRotation(spawn, TankBattlefield.GroundRotation(spawn, driveHeading, 1.05f * playerModelScale, .7f * playerModelScale));
            playerRig?.ResetVisuals();
            playerTracks?.ResetTracks();
            playerTreads?.ResetTracks();
            gunYaw = gunElevation = gunYawRate = gunElevationRate = 0f;
            ApplyGunPose();
            elapsed = shotTimer = hurtTimer = 0f;
            shiftReadyAt = 0f;
            shiftRechargeDuration = 5f;
            minionSpawningLocked = false;
            spawnTimer = Mathf.Min(firstSpawnDelay, 5f);
            ResetRunExtras();
            ResetBuild();
            ResetFeedback();
            ResetEndgame();
            ResetField();
            health = MaxHealth;
            kills = xp = upgrades = gold = 0;
            var loadout = TankLoadout.Selected;
            level = 1;
            damage = loadout.Damage;
            goal = 5;
            speed = loadout.Speed;
            fireInterval = loadout.FireInterval;
            if (stageEntryStats is { } checkpoint) ApplyStats(checkpoint);
            else if (campaignStage >= 0) ApplyMeta();
            stageStartKills = kills;
            ResetCombatCues();
            helpHintUntil = campaignStage == 0 && !TankEndgame.Special ? Time.time + 12f : 0f;
            SetPointerCapture(upgrades == 0);
            UpdateCamera(true);
            trainingRange?.ResetLessons();
            UpdateGunReticle();
        }

        private void Update()
        {
            if (leavingStage) return;
            CrewTick();
            if(crewDown && TankCrewLink.Connected && health<=0){HandlePause();return;}
            if (TankEndgame.Current == TankEndgame.Mode.Endless && (int)elapsed > bestEndlessSecond)
            {
                bestEndlessSecond = (int)elapsed;
                TankEndgame.Metric(7, bestEndlessSecond);
            }
            if (HandlePause()) return;
            if (Pressed(KeyCode.M) && Application.CanStreamedLevelBeLoaded(TankCampaign.MenuScene) && MenuKeyConfirmed())
            {
                ReturnToMenu();
                return;
            }

            if (health <= 0)
            {
                StopShiftDash();
                RecordRun(false);
                UpdateDeathCamera(Time.deltaTime);
                if (Pressed(KeyCode.R)) ResetRun();
                return;
            }
            if (FieldOpen)
            {
                StopShiftDash();
                if (Pressed(KeyCode.Alpha1)) PickField(0);
                else if (Pressed(KeyCode.Alpha2)) PickField(1);
                else if (Pressed(KeyCode.Alpha3)) PickField(2);
                else if (Pressed(KeyCode.Alpha4)) PickField(3);
                return;
            }
            if (upgrades > 0)
            {
                StopShiftDash();
                if (Pressed(KeyCode.R)) Reroll();
                else if (Pressed(KeyCode.Alpha1)) ChooseUpgrade(1);
                else if (Pressed(KeyCode.Alpha2)) ChooseUpgrade(2);
                else if (Pressed(KeyCode.Alpha3)) ChooseUpgrade(3);
                else if (Pressed(KeyCode.Alpha4)) ChooseUpgrade(4);
                else if (Pressed(KeyCode.Alpha5)) CycleEvolutions();
                return;
            }

            if (stageCleared)
            {
                StopShiftDash();
                UpdateStageClear();
                return;
            }

            if (trainingRange != null && Pressed(KeyCode.R))
            {
                ResetRun();
                return;
            }

            if (trainingRange != null && trainingRange.ShowChoices)
            {
                int option = Pressed(KeyCode.Alpha1) ? 1 : Pressed(KeyCode.Alpha2) ? 2 : Pressed(KeyCode.Alpha3) ? 3 : 0;
                if (option != 0) HandleTrainingChoice(option);
                if (leavingStage || trainingRange.ConfirmLaunch) return;
            }

            HandleShiftDashInput();
            // Discard long editor stalls and loading gaps instead of simulating them as a single step.
            float dt = Mathf.Min(Time.unscaledDeltaTime, .1f) * Time.timeScale;
            if (Time.unscaledTime < impactUntil) dt *= .18f;
            // Check the cooldown edge before held input can start the next cycle.
            float previousTime = elapsed;
            elapsed += dt;
            hurtTimer -= dt;
            if (shotTimer > 0f && shotTimer <= dt) reloadCueAt = elapsed;
            shotTimer -= dt;
            if (skillReadyAt > previousTime && skillReadyAt <= elapsed) skillCueAt = elapsed;
            MoveTank(dt);
            if (trainingRange == null)
            {
                streetNavigation?.UpdateTarget(tank.position);
                TickField(dt);
                if (FieldOpen || health <= 0) return;
                UpdateSupply(dt);
                if (FieldOpen) return;
                TickBuild();
                UpdateEnemySpawning(dt);
                UpdateBossSpawning();
                UpdateHarborSupport(dt);
                TickOperation(dt);
                if (health<=0) return;
                MoveEnemies(elapsed < slowEnd ? dt * .38f : dt);
                ResolveTankCollisions();
                if (health > 0 && !stageCleared)
                {
                    UpdateRailCrossing(dt);
                    UpdateRelayObjective(dt);
                }
            }
            if (health <= 0)
            {
                StopShiftDash();
                SetPointerCapture(false);
                return;
            }
            if (stageCleared)
            {
                StopShiftDash();
                return;
            }
            MoveGun(dt);
            UpdateCamera(false);
            if (trainingRange != null)
            {
                trainingRange.Tick(dt, tank.position, gunYaw, gunElevation, Pressed(KeyCode.Return));
                if (capturePointer == trainingRange.ShowChoices) SetPointerCapture(!trainingRange.ShowChoices);
            }
            if (TankBindings.Held(TankAction.Fire) && !(shiftDashing && shiftAutoAimEnabled)) TryFirePlayer();
            if (TankBindings.Pressed(TankAction.Skill)) TryUseSkill();
            MoveShots(dt);
            if (health <= 0)
            {
                StopShiftDash();
                SetPointerCapture(false);
                return;
            }
            ProcessBlasts();
            TickRegen(dt);
            CollectPickups(dt);
            UpdateGunReticle();
        }
    }
}
