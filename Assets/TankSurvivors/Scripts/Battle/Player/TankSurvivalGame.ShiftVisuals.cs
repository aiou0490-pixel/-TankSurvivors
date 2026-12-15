using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TankSurvivors
{
    public sealed partial class TankSurvivalGame
    {
        internal const int ShiftPlayerVisualLayer = 30;
        private const int ShiftFilterVolumeLayer = 31;
        private static readonly Color ShiftGreenFilter = new(.62f, 1f, .46f, 1f);
        private static readonly FieldInfo OverlayClearDepthField = typeof(UniversalAdditionalCameraData)
            .GetField("m_ClearDepth", BindingFlags.Instance | BindingFlags.NonPublic);

        private readonly Dictionary<GameObject, int> shiftOriginalLayers = new();
        private Camera shiftOverlayCamera;
        private UniversalAdditionalCameraData baseCameraData;
        private UniversalAdditionalCameraData shiftOverlayData;
        private Volume shiftGreenVolume;
        private VolumeProfile shiftGreenProfile;
        private int cameraMaskBeforeShift;
        private int volumeMaskBeforeShift;
        private bool renderPostProcessingBeforeShift;
        private bool shiftVisualsActive;

        private void BeginShiftVisuals()
        {
            if (shiftVisualsActive || arenaCamera == null || tank == null) return;
            shiftVisualsActive = true;
            SaveAndSetPlayerLayer(tank.gameObject);

            baseCameraData = arenaCamera.GetUniversalAdditionalCameraData();
            cameraMaskBeforeShift = arenaCamera.cullingMask;
            volumeMaskBeforeShift = baseCameraData.volumeLayerMask.value;
            renderPostProcessingBeforeShift = baseCameraData.renderPostProcessing;
            baseCameraData.renderType = CameraRenderType.Base;
            arenaCamera.cullingMask &= ~(1 << ShiftPlayerVisualLayer);
            baseCameraData.volumeLayerMask = volumeMaskBeforeShift | (1 << ShiftFilterVolumeLayer);
            baseCameraData.renderPostProcessing = true;

            var volumeObject = new GameObject("Shift Lime Screen Filter");
            volumeObject.layer = ShiftFilterVolumeLayer;
            shiftGreenVolume = volumeObject.AddComponent<Volume>();
            shiftGreenVolume.isGlobal = true;
            shiftGreenVolume.priority = 1000f;
            shiftGreenProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            shiftGreenProfile.name = "Shift Lime Filter (Runtime)";
            var adjustments = shiftGreenProfile.Add<ColorAdjustments>(true);
            adjustments.colorFilter.overrideState = true;
            adjustments.colorFilter.value = ShiftGreenFilter;
            shiftGreenVolume.profile = shiftGreenProfile;

            var overlayObject = new GameObject("Shift Player Overlay Camera");
            shiftOverlayCamera = overlayObject.AddComponent<Camera>();
            shiftOverlayCamera.CopyFrom(arenaCamera);
            overlayObject.transform.SetParent(arenaCamera.transform, false);
            overlayObject.transform.localPosition = Vector3.zero;
            overlayObject.transform.localRotation = Quaternion.identity;
            overlayObject.transform.localScale = Vector3.one;
            shiftOverlayCamera.cullingMask = 1 << ShiftPlayerVisualLayer;
            shiftOverlayData = shiftOverlayCamera.GetUniversalAdditionalCameraData();
            shiftOverlayData.renderType = CameraRenderType.Overlay;
            // URP 17.3 exposes clearDepth as read-only, though the serialized field controls it.
            OverlayClearDepthField?.SetValue(shiftOverlayData, false);
            shiftOverlayData.renderShadows = false;
            shiftOverlayData.renderPostProcessing = renderPostProcessingBeforeShift;
            shiftOverlayData.volumeLayerMask = volumeMaskBeforeShift & ~(1 << ShiftFilterVolumeLayer);
            baseCameraData.cameraStack.Add(shiftOverlayCamera);
        }

        private void EndShiftVisuals()
        {
            if (!shiftVisualsActive) return;
            shiftVisualsActive = false;

            if (shiftOverlayCamera != null && baseCameraData != null)
                baseCameraData.cameraStack.Remove(shiftOverlayCamera);
            if (arenaCamera != null)
            {
                arenaCamera.cullingMask = cameraMaskBeforeShift;
                if (baseCameraData != null)
                {
                    baseCameraData.volumeLayerMask = volumeMaskBeforeShift;
                    baseCameraData.renderPostProcessing = renderPostProcessingBeforeShift;
                }
            }

            foreach (var pair in shiftOriginalLayers)
                if (pair.Key != null) pair.Key.layer = pair.Value;
            shiftOriginalLayers.Clear();

            if (shiftOverlayCamera != null) Destroy(shiftOverlayCamera.gameObject);
            if (shiftGreenVolume != null) Destroy(shiftGreenVolume.gameObject);
            if (shiftGreenProfile != null) Destroy(shiftGreenProfile);
            shiftOverlayCamera = null;
            shiftOverlayData = null;
            shiftGreenVolume = null;
            shiftGreenProfile = null;
            baseCameraData = null;
        }

        private void SaveAndSetPlayerLayer(GameObject root)
        {
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
            {
                if (!shiftOriginalLayers.ContainsKey(child.gameObject))
                    shiftOriginalLayers.Add(child.gameObject, child.gameObject.layer);
                child.gameObject.layer = ShiftPlayerVisualLayer;
            }
        }
    }
}
