using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        [SerializeField, Min(10f)] private float arenaLimit = 26f;
        [SerializeField] private PlayerTankRig playerTankVisualPrefab;
        [SerializeField] private GameObject hifumiPlayerPrefab, cherinoPlayerPrefab;
        [SerializeField] private Material tankMaterial, treadMaterial, metalMaterial;

        private const float PlayerTargetHeight = 1.2f;
        private const float GroundContactHeight = 1f;
        private float playerModelScale;
        private Transform tank;
        private PlayerTankRig playerRig;
        private TankTrackRig playerTracks;
        private TankTreadMotion playerTreads;
        private Transform suspensionModel;
        private Vector3 suspensionRest;
        private float suspensionPhase;
        private float speed, driveSpeed;
        private Quaternion driveHeading;
        private const float ShiftDashDistance = 12f;
        private const float ShiftDashSpeedMultiplier = 9f;
        private const float ShiftTimeScale = .1f;
        private const float ShiftEnemyAimSpeedMultiplier = .3f;
        private const int ShiftAfterimageFrameInterval = 5;
        private const int ShiftAutoAimShotsPerDash = 5;
        private bool shiftDashing;
        private bool shiftAutoAimEnabled;
        private Unit shiftAutoAimTarget;
        private const int ShiftBossShotLimit = 3;
        // SpawnOrder distinguishes a newly spawned unit from a previous occupant of its pooled body.
        private readonly Dictionary<int, int> shiftShotsBySpawn = new(ShiftAutoAimShotsPerDash);
        private int shiftAutoAimShotsFired;
        private float shiftDashElapsed;
        private float shiftDashDuration;
        private float shiftAutoAimShotInterval;
        private float shiftAutoAimNextShotTime;
        private float shiftReadyAt;
        private float shiftRechargeDuration = 5f;
        private bool shiftDashUsedAutoAim;
        private Vector3 shiftAutoAimHeldWorldDirection;
        private float shiftDashRemaining;
        private float shiftCameraPush;
        private float timeScaleBeforeShift = 1f;
        private bool shiftTimeScaleApplied;
        private int shiftDashFrame;
        private TankAfterimage dashAfterimage;

        private void BuildTank()
        {
            tank = new GameObject("Player Tank").transform;
            playerModelScale = TankLoadout.Selected.Model == TankModel.Cherino ? 1.75f : 1.55f;
            tank.localScale = Vector3.one * playerModelScale;
            var playerPrefab = TankLoadout.Selected.Model switch
            {
                TankModel.Hifumi => hifumiPlayerPrefab,
                TankModel.Cherino => cherinoPlayerPrefab,
                _ => null
            };
            if (playerPrefab != null)
            {
                var model = Instantiate(playerPrefab, tank, false);
                suspensionModel=model.transform; suspensionRest=suspensionModel.localPosition;
                playerTracks = model.GetComponent<TankTrackRig>();
                playerTreads = model.GetComponent<TankTreadMotion>();
                turret = model.transform.Find("Turret Pivot");
                barrel = turret.Find("Barrel Pivot");
                muzzle = barrel.Find("Muzzle");
                BindGun();
                return;
            }
            if (playerTankVisualPrefab != null)
            {
                playerRig = Instantiate(playerTankVisualPrefab, tank, false);
                suspensionModel=playerRig.transform; suspensionRest=suspensionModel.localPosition;
                turret = playerRig.TurretBone;
                muzzle = playerRig.Muzzle;
                barrel = playerRig.BarrelPitchPivot;
                BindGun();
                return;
            }

            Part("Hull", PrimitiveType.Cube, tank, new Vector3(0, .65f, 0), new Vector3(1.7f, .65f, 2.35f), tankMaterial);
            foreach (int side in new[] { -1, 1 })
            {
                Part("Track", PrimitiveType.Cube, tank, new Vector3(side * .95f, .39f, 0), new Vector3(.53f, .67f, 2.65f), treadMaterial);
                for (int wheel = 0; wheel < 4; wheel++)
                {
                    var axle = Part("Road wheel", PrimitiveType.Cylinder, tank,
                        new Vector3(side * 1.22f, .36f, -.87f + wheel * .58f), new Vector3(.48f, .06f, .48f), metalMaterial);
                    axle.localRotation = Quaternion.Euler(0, 0, 90);
                }
            }
            turret = new GameObject("Turret").transform;
            turret.SetParent(tank, false);
            turret.localPosition = new Vector3(0, 1.05f, -.18f);
            Part("Turret armor", PrimitiveType.Cube, turret, new Vector3(0, .18f, 0), new Vector3(1.2f, .52f, 1.2f), tankMaterial);
            barrel = new GameObject("Barrel Pivot").transform;
            barrel.SetParent(turret, false);
            barrel.localPosition = new Vector3(0, .22f, .32f);
            var cannon = Part("Barrel", PrimitiveType.Cylinder, barrel,
                new Vector3(0, 0, .70f), new Vector3(.22f, .7f, .22f), metalMaterial);
            cannon.localRotation = Quaternion.Euler(90, 0, 0);
            muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(barrel, false);
            muzzle.localPosition = new Vector3(0, 0, 1.43f);
            BindGun();
        }

        private static Transform Part(string label, PrimitiveType shape, Transform parent,
            Vector3 position, Vector3 scale, Material material)
        {
            var part = CreatePart(parent, label, shape, position, scale, false);
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
            return part.transform;
        }

        private void HandleShiftDashInput()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.rKey.wasPressedThisFrame)
                ToggleShiftAutoAim();
            if (shiftDashing || keyboard == null || !(keyboard.leftShiftKey.wasPressedThisFrame || keyboard.rightShiftKey.wasPressedThisFrame)) return;
            if (elapsed >= shiftReadyAt) BeginShiftDash();
            else sound?.Play(TankAudio.Sound.Click, .45f, 0f);
        }

        private void ToggleShiftAutoAim()
        {
            shiftAutoAimEnabled = !shiftAutoAimEnabled;
            shiftAutoAimTarget = null;
            if (shiftDashing)
            {
                shiftDashDuration = shiftDashElapsed + shiftDashRemaining
                    / Mathf.Max(.01f, speed * CurrentShiftDashSpeedMultiplier);
                int remainingSlots = Mathf.Max(1, ShiftAutoAimShotsPerDash - shiftAutoAimShotsFired);
                shiftAutoAimShotInterval = Mathf.Max(.001f, shiftDashDuration - shiftDashElapsed) / remainingSlots;
                shiftAutoAimNextShotTime = shiftDashElapsed + shiftAutoAimShotInterval;
            }
            PushEvent(shiftAutoAimEnabled ? "Dash auto-aim ON" : "Dash auto-aim OFF");
        }

        private void MoveTank(float dt)
        {
            int steering = (TankBindings.Held(TankAction.SteerRight) ? 1 : 0) - (TankBindings.Held(TankAction.SteerLeft) ? 1 : 0);
            int throttle = (TankBindings.Held(TankAction.DriveForward) ? 1 : 0) - (TankBindings.Held(TankAction.DriveBack) ? 1 : 0);
            DriveTank(throttle, steering, dt);
            UpdateShiftPresentation(dt);
        }

        private void BeginShiftDash()
        {
            shiftDashing = true;
            shiftDashUsedAutoAim = shiftAutoAimEnabled;
            shiftDashRemaining = ShiftDashDistance;
            shiftDashFrame = 0;
            shiftDashElapsed = 0f;
            shiftDashDuration = ShiftDashDistance / Mathf.Max(.01f, speed * CurrentShiftDashSpeedMultiplier);
            shiftAutoAimShotsFired = 0;
            shiftAutoAimShotInterval = shiftDashDuration / ShiftAutoAimShotsPerDash;
            shiftAutoAimNextShotTime = shiftAutoAimShotInterval;
            shiftAutoAimTarget = null;
            shiftShotsBySpawn.Clear();
            shiftAutoAimHeldWorldDirection = muzzle != null ? muzzle.forward : tank.forward;
            shiftCameraShotDirection = Vector3.zero;
            shiftCameraShotUntil = 0f;
            dashAfterimage.Clear();
            BeginShiftVisuals();
            timeScaleBeforeShift = Time.timeScale;
            shiftTimeScaleApplied = true;
            Time.timeScale = ShiftTimeScale;
        }

        private void StopShiftDash()
        {
            bool wasDashing = shiftDashing;
            if (wasDashing)
                foreach (var enemy in pendingShiftCollisions.Keys) ApplyPendingDashDeflection(enemy);
            shiftDashing = false;
            if (wasDashing)
            {
                shiftRechargeDuration = shiftDashUsedAutoAim ? 10f : 5f;
                shiftReadyAt = elapsed + shiftRechargeDuration;
                ResolvePendingShiftCollisions();
            }
            shiftDashRemaining = 0f;
            shiftAutoAimTarget = null;
            shiftShotsBySpawn.Clear();
            shiftAutoAimShotsFired = 0;
            shiftDashElapsed = 0f;
            shiftDashDuration = 0f;
            shiftAutoAimShotInterval = 0f;
            shiftAutoAimNextShotTime = 0f;
            if (wasDashing) driveSpeed = Mathf.Min(driveSpeed, speed);
            dashAfterimage?.Clear();
            EndShiftVisuals();
            if (!shiftTimeScaleApplied) return;

            if (paused) timeScaleBeforePause = timeScaleBeforeShift;
            else Time.timeScale = timeScaleBeforeShift;
            shiftTimeScaleApplied = false;
        }

        private void UpdateShiftPresentation(float dt)
        {
            shiftCameraPush = Mathf.MoveTowards(shiftCameraPush, shiftDashing ? 2.7f : 0f, (shiftDashing ? 8f : 11f) * dt);
            if (!shiftDashing) return;
            if (shiftDashFrame++ % ShiftAfterimageFrameInterval == 0)
            {
                float progress = 1f - shiftDashRemaining / ShiftDashDistance;
                dashAfterimage.Capture(Mathf.Clamp01(progress));
            }
        }

        private float GetEnemyAimDelta(float dt) => shiftDashing ? dt * ShiftEnemyAimSpeedMultiplier : dt;
        private float CurrentShiftDashSpeedMultiplier => shiftAutoAimEnabled
            ? ShiftDashSpeedMultiplier / 3f
            : ShiftDashSpeedMultiplier;

        private void DriveTank(int throttle, int steering, float dt)
        {
            if (Dashing) throttle = 1;
            float movementDt = dt;
            bool onIce = IceAt(tank.position);
            var previousPosition = tank.position;
            var previousHeading = driveHeading;
            float turnRate = Mathf.Lerp(108f, 58f, Mathf.Abs(driveSpeed) / speed);
            if (shiftDashing) turnRate *= 1.2f;
            driveHeading *= Quaternion.Euler(0f, steering * turnRate * movementDt * (onIce ? .66f : 1f), 0f);
            float requestedSpeed = shiftDashing ? speed * CurrentShiftDashSpeedMultiplier
                : throttle < 0 ? -.53f * speed : throttle * speed * (Dashing ? 2.3f : 1f);

            float acceleration = Mathf.Abs(requestedSpeed) < Mathf.Abs(driveSpeed) || requestedSpeed * driveSpeed < 0f ? 7.5f
                : TankLoadout.Selected.Model switch
                {
                    TankModel.Hifumi => 5.3f,
                    TankModel.Cherino => 3.3f,
                    _ => 4f
                };
            driveSpeed = shiftDashing ? requestedSpeed : Mathf.MoveTowards(driveSpeed, requestedSpeed, (Dashing ? 40f : acceleration * (onIce ? .36f : 1f)) * dt);
            var forward = Quaternion.Slerp(previousHeading, driveHeading, .5f) * Vector3.forward;
            float travel = shiftDashing ? Mathf.Min(shiftDashRemaining, speed * CurrentShiftDashSpeedMultiplier * movementDt) : driveSpeed * dt;
            var intended = ClampToArena(previousPosition + forward * travel, arenaLimit) - previousPosition;
            var displacement = MoveWithTankCollision(previousPosition, intended, PlayerRadius,
                impactSpeed: Mathf.Abs(driveSpeed), contactTime: movementDt, groundY: previousPosition.y);
            var next = previousPosition + displacement;
            float distance = Vector3.Dot(next - previousPosition, forward);
            if (Mathf.Abs(distance) < Mathf.Abs(driveSpeed * dt) * .3f) driveSpeed *= Mathf.Exp(-8f * dt);
            if (displacement.sqrMagnitude > 0f || steering != 0)
            {
                if (displacement.sqrMagnitude > 0f) next.y = TankBattlefield.HeightAt(next);
                tank.SetPositionAndRotation(next, TankBattlefield.GroundRotation(next, driveHeading, 1.05f * playerModelScale, .7f * playerModelScale));
            }
            float turn = Vector3.SignedAngle(previousHeading * Vector3.forward, driveHeading * Vector3.forward, Vector3.up);
            if (suspensionModel) {
                suspensionPhase+=distance*4;
                float amplitude=reducedMotion?0:Mathf.Clamp01(Mathf.Abs(driveSpeed)/5)*.018f;
                suspensionModel.localPosition=suspensionRest+Vector3.up*(Mathf.Sin(suspensionPhase)*amplitude);
            }
            playerRig?.AdvanceTracks(distance / playerModelScale, turn * Mathf.Deg2Rad);
            playerTracks?.Advance(distance / playerModelScale, turn * Mathf.Deg2Rad);
            playerTreads?.Advance(distance / playerModelScale, turn * Mathf.Deg2Rad);
            if (shiftDashing)
            {
                AdvanceShiftAutoAim(dt);
                shiftDashRemaining -= displacement.magnitude;
                if (shiftDashRemaining <= 0f || displacement.magnitude < .001f)
                {
                    StopShiftDash();
                }
            }
        }

        [SerializeField, Min(0f)] private float northArenaLimit;

        private float NorthTravelLimit(float limit) => northArenaLimit > 0f ? Mathf.Min(limit, northArenaLimit) : limit;

        private Vector3 ClampToArena(Vector3 position, float limit)
        {
            position.x = Mathf.Clamp(position.x, -limit, limit);
            position.z = Mathf.Clamp(position.z, -limit, NorthTravelLimit(limit));
            return position;
        }

        private Transform turret, barrel, muzzle;
        private Vector3 turretYawAxis, barrelPitchAxis;
        private Quaternion turretRest, barrelRest;
        private float gunYaw, gunElevation, gunYawRate, gunElevationRate;
        private float shotTimer, fireInterval;
        private int damage;

        private void BindGun()
        {
            turretRest = turret.localRotation;
            barrelRest = barrel.localRotation;
            turretYawAxis = turret.parent.InverseTransformDirection(tank.up);
            barrelPitchAxis = barrel.parent.InverseTransformDirection(tank.right);
        }

        private void MoveGun(float dt)
        {
            if (shiftDashing && shiftAutoAimEnabled)
            {
                if (TryGetShiftAutoAimTarget(out var target))
                {
                    shiftAutoAimHeldWorldDirection = (target.HitCenter - muzzle.position).normalized;
                    AimGunAtTarget(target);
                }
                else
                {
                    gunYawRate = gunElevationRate = 0f;
                    AimGunAlongWorldDirection(shiftAutoAimHeldWorldDirection);
                }
                gunYawRate = gunElevationRate = 0f;
                return;
            }

            int steer = (TankBindings.Held(TankAction.TurretRight) ? 1 : 0) - (TankBindings.Held(TankAction.TurretLeft) ? 1 : 0);
            int elevate = (TankBindings.Held(TankAction.GunUp) ? 1 : 0) - (TankBindings.Held(TankAction.GunDown) ? 1 : 0);
            gunYawRate = Mathf.MoveTowards(gunYawRate, steer * 64f, 360f * dt);
            gunElevationRate = Mathf.MoveTowards(gunElevationRate, elevate * 27f, 180f * dt);
            gunYaw = Mathf.Repeat(gunYaw + gunYawRate * dt + 180f, 360f) - 180f;
            float low = playerRig != null ? -7f : -10f;
            float high = playerRig != null ? 18f : 24f;
            gunElevation = Mathf.Clamp(gunElevation + gunElevationRate * dt, low, high);
            if (gunElevation <= low || gunElevation >= high)
                gunElevationRate = 0f;
            ApplyGunPose();
        }

        private void AimGunAtTarget(Unit target) => AimGunAtWorldPoint(target.HitCenter);

        private void AimGunAlongWorldDirection(Vector3 direction)
            => AimGunAtWorldPoint(turret.position + direction.normalized * 1000f);

        private void AimGunAtWorldPoint(Vector3 targetPoint)
        {
            var localTarget = Quaternion.Inverse(turret.parent.rotation) * (targetPoint - turret.position);
            var targetHeading = Vector3.ProjectOnPlane(localTarget, turretYawAxis).normalized;
            var restHeading = Vector3.ProjectOnPlane(turretRest * Vector3.forward, turretYawAxis).normalized;
            float targetYaw = Vector3.SignedAngle(restHeading, targetHeading, turretYawAxis);
            bool angleChanged = Mathf.Abs(Mathf.DeltaAngle(gunYaw, targetYaw)) > .01f;
            if (angleChanged) gunYaw = targetYaw;

            var barrelBase = barrel.parent.rotation * barrelRest;
            localTarget = Quaternion.Inverse(barrelBase) * (targetPoint - barrel.position);
            float desiredElevation = Mathf.Atan2(localTarget.y, new Vector2(localTarget.x, localTarget.z).magnitude) * Mathf.Rad2Deg;
            float low = playerRig != null ? -7f : -10f;
            float high = playerRig != null ? 18f : 24f;
            float targetElevation = Mathf.Clamp(desiredElevation, low, high);
            if (Mathf.Abs(gunElevation - targetElevation) > .01f)
            {
                gunElevation = targetElevation;
                angleChanged = true;
            }
            if (angleChanged) ApplyGunPose();
        }

        private bool CanTargetDuringDash(Unit unit)
        {
            if (unit == null || unit.NavalSupport || unit.Health <= 0f || unit.Dying || unit.BossDeathPending
                || unit.Body == null || !unit.Body.gameObject.activeInHierarchy) return false;
            int limit = unit.Boss != BossKind.None || unit == veteran ? ShiftBossShotLimit : 1;
            return !shiftShotsBySpawn.TryGetValue(unit.SpawnOrder, out int used) || used < limit;
        }

        private bool TryGetShiftAutoAimTarget(out Unit target)
        {
            if (CanTargetDuringDash(shiftAutoAimTarget))
            {
                target = shiftAutoAimTarget;
                return true;
            }

            shiftAutoAimTarget = FindNearestShiftAutoAimTarget();
            target = shiftAutoAimTarget;
            return target != null;
        }

        private Unit FindNearestShiftAutoAimTarget()
        {
            Unit nearest = null;
            float nearestDistance = float.PositiveInfinity;
            foreach (var candidate in enemies)
            {
                if (!CanTargetDuringDash(candidate)) continue;
                var offset = Vector3.ProjectOnPlane(candidate.HitCenter - tank.position, Vector3.up);
                float distance = offset.sqrMagnitude;
                if (distance >= nearestDistance) continue;
                nearestDistance = distance;
                nearest = candidate;
            }
            return nearest;
        }

        private void AdvanceShiftAutoAim(float dt)
        {
            if (!shiftDashing) return;
            shiftDashElapsed += dt;
            if (!shiftAutoAimEnabled || shiftAutoAimShotsFired >= ShiftAutoAimShotsPerDash
                || shiftDashElapsed < shiftAutoAimNextShotTime) return;

            if (TryGetShiftAutoAimTarget(out var target))
            {
                var direction = (target.HitCenter - muzzle.position).normalized;
                FireShell(muzzle.position, direction, false);
                // Looking at a target does not consume a shot.
                shiftShotsBySpawn.TryGetValue(target.SpawnOrder, out int used);
                shiftShotsBySpawn[target.SpawnOrder] = used + 1;
                shiftAutoAimHeldWorldDirection = direction;
                shiftCameraShotDirection = direction;
                shiftCameraShotUntil = Time.unscaledTime + .45f;
                AimGunAlongWorldDirection(direction);
                sound?.Play(TankAudio.Sound.Cannon, .75f);
                shiftAutoAimTarget = null;
            }

            shiftAutoAimShotsFired++;
            shiftAutoAimNextShotTime += shiftAutoAimShotInterval;
        }

        private void ApplyGunPose()
        {
            turret.localRotation = Quaternion.AngleAxis(gunYaw, turretYawAxis) * turretRest;
            barrel.localRotation = Quaternion.AngleAxis(-gunElevation, barrelPitchAxis) * barrelRest;
        }

        private void TryFirePlayer()
        {
            if (shotTimer > 0f) return;
            shotTimer = fireInterval / (Owned(UpgradeId.LastStand) && health * 4 <= MaxHealth ? 1.5f : 1f);
            var boreToMuzzle = muzzle.position - barrel.position;
            float clearance = TankBattlefield.ShotLimit(barrel.position, boreToMuzzle, out var obstacle);
            if (obstacle != null)
            {
                DamageNeutralVehicle(obstacle, damage);
                trainingRange?.RegisterHit(obstacle, trainingRange.MovingShot);
                battleEffects.ShellImpact(barrel.position + boreToMuzzle * clearance, muzzle.forward, false);
            }
            else
            {
                bool heavy = SkillModel == TankModel.Cherino && ++attacks % 4 == 0;
                if (heavy) damage *= 2;
                FireShell(muzzle.position, muzzle.forward, false);
                FireSpread();
                if (heavy) damage /= 2;
            }
            sound?.Play(TankAudio.Sound.Cannon, .75f);
        }
    }
}
