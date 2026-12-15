using UnityEngine;
using System.Collections.Generic;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        [SerializeField] private Camera arenaCamera;

        private const float CameraDistance = 6.6f;
        private static readonly RaycastHit[] CameraHits = new RaycastHit[32];
        private readonly HashSet<Renderer> cameraOccluders = new();
        private readonly Dictionary<Renderer, bool> cameraOccluderStates = new();
        private readonly List<Renderer> restoredOccluders = new();
        private float cameraBoom;
        private Vector3 shiftCameraShotDirection;
        private float shiftCameraShotUntil;
        private Vector3 gunReticle;
        private System.Action restartRun, returnToMenu;

        /// <summary>Cached delegates for the destroyed-screen buttons (avoids allocating them every OnGUI call).</summary>
        private void BindHudActions()
        {
            restartRun = ResetRun;
            returnToMenu = ReturnToMenu;
        }

        private void UpdateGunReticle()
        {
            var start = muzzle.position;
            var travel = muzzle.forward * PlayerShellRange;
            float distance = 0f;
            TankBattlefield.ShotLimit(barrel.position, start - barrel.position, out var muzzleObstruction);
            if (muzzleObstruction == null)
            {
                float obstacle = TankBattlefield.ShotLimit(start, travel, out var cover);
                FindShellTarget(start, travel, obstacle, cover, out distance);
            }

            gunReticle = arenaCamera.WorldToViewportPoint(start + travel * distance);
        }

        private void UpdateCamera(bool snap)
        {
            // Follow the actual barrel, holding briefly on each launched shell so it stays in view.
            var viewDirection = shiftDashing && Time.unscaledTime < shiftCameraShotUntil
                ? shiftCameraShotDirection : muzzle.forward;
            var rotation = Quaternion.LookRotation(viewDirection, tank.up);
            var pivot = turret.position + Vector3.up * (.70f * playerModelScale);
            var offset = rotation * new Vector3(1.1f, .30f, -CameraDistance - shiftCameraPush) * playerModelScale;
            var direction = offset.normalized;
            float limit = offset.magnitude;
            cameraOccluders.Clear();
            int hitCount = Physics.SphereCastNonAlloc(pivot, .22f, direction, CameraHits, limit,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                var hit = CameraHits[i];
                if (hit.collider == null || hit.collider.transform == tank || hit.collider.transform.IsChildOf(tank))
                    continue;
                int layer = hit.collider.gameObject.layer;
                if (layer != TankBattlefield.CoverLayer && layer != TankCrushableProp.PropLayer) continue;
                if (hit.collider.TryGetComponent<TankCoverVisual>(out var cover) && !cover.Exterior)
                {
                    limit = Mathf.Min(limit, Mathf.Max(.28f, hit.distance - .14f));
                    continue;
                }
                var renderer = cover && cover.Exterior
                    ? cover.Exterior : hit.collider.GetComponent<Renderer>();
                if (renderer == null) renderer = hit.collider.GetComponentInParent<Renderer>();
                if (renderer == null) { if (quay && hit.collider.transform.IsChildOf(quay)) limit=Mathf.Min(limit,Mathf.Max(.28f,hit.distance-.14f)); continue; }
                cameraOccluders.Add(renderer);
            }

            restoredOccluders.Clear();
            foreach (var pair in cameraOccluderStates)
            {
                if (pair.Key == null) { restoredOccluders.Add(pair.Key); continue; }
                if (!cameraOccluders.Contains(pair.Key))
                {
                    pair.Key.enabled = pair.Value;
                    restoredOccluders.Add(pair.Key);
                }
            }
            foreach (var renderer in restoredOccluders) cameraOccluderStates.Remove(renderer);
            foreach (var renderer in cameraOccluders)
            {
                if (!cameraOccluderStates.ContainsKey(renderer)) cameraOccluderStates.Add(renderer, renderer.enabled);
                renderer.enabled = false;
            }

            cameraBoom = Mathf.Min(limit,offset.magnitude);
            arenaCamera.transform.position = pivot + direction * cameraBoom + CameraImpulse(rotation);
            if (snap || Quaternion.Angle(arenaCamera.transform.rotation, rotation) > .01f)
                arenaCamera.transform.rotation = rotation;
            if (!reducedMotion && activeBoss!=null && Time.unscaledTime<bossIntroUntil) {
                var delta=activeBoss.HitCenter-arenaCamera.transform.position;
                if(delta.sqrMagnitude>.01f) arenaCamera.transform.rotation=Quaternion.Slerp(rotation,Quaternion.LookRotation(delta),.52f*Mathf.Sin(Mathf.PI*Mathf.Clamp01((bossIntroUntil-Time.unscaledTime)/1.35f)));
            }
        }

        private void HandleTrainingChoice(int option)
        {
            if (leavingStage || paused || trainingRange == null || !trainingRange.ShowChoices) return;
            if (option == 3) { trainingRange.ConfirmLaunch = false; return; }
            if (option == 1 && !trainingRange.ConfirmLaunch)
            {
                trainingRange.StartDrill(tank.position);
                skillReadyAt = elapsed;
                SetPointerCapture(true);
            }
            else if (option == 2)
            {
                if (!trainingRange.ConfirmLaunch && TankSave.HasSave)
                {
                    trainingRange.ConfirmLaunch = true;
                    return;
                }
                leavingStage = true;
                TankEndgame.Reset();
                SetPointerCapture(false);
                TankCampaign.Start(0);
            }
        }

        private void OnGUI()
        {
            if (tank == null) return;
            if (paused)
            {
                if (helpOpen) DrawControlsHelp();
                else DrawPauseMenu();
                return;
            }
            if (trainingRange != null)
            {
                if (Event.current.type == EventType.Repaint)
                    TankSurvivalHud.DrawTraining(trainingRange.Title, trainingRange.Instruction, trainingRange.Hits,
                        gunReticle, Mathf.Clamp01(1f - shotTimer / fireInterval),
                        trainingRange.HasGuide ? arenaCamera.WorldToViewportPoint(trainingRange.GuidePoint) : Vector3.zero,
                        ReloadFlash, SkillFlash, SkillName);
                if (trainingRange.ShowChoices)
                {
                    int option = TankSurvivalHud.DrawTrainingChoices(trainingRange.ConfirmLaunch);
                    if (option != 0) HandleTrainingChoice(option);
                }
                return;
            }
            DrawWarHud();
            if (health > 0 && (FieldOpen || upgrades > 0 || stageCleared || Time.unscaledTime < menuConfirmUntil)) DrawRunOverlay();
        }
    }
}
