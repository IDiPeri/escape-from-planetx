using PlanetX.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace PlanetX.Game
{
    /// <summary>The sun, the light of the sky, shadow quality, and the probe that gives ice, rock, metal and glass something to reflect.</summary>
    public sealed class SurfaceLighting : MonoBehaviour
    {
        private const float ProbeHeight = 9f, ProbeEvery = 2.5f, ProbeMove = 8f;

        private static readonly Quaternion SunRotation = Quaternion.Euler(38f, 142f, 0f); // from the upper left in the default view
        public static Vector3 TowardsSun => SunRotation * Vector3.back;
        public static readonly Color SunColor = new Color(0.90f, 0.93f, 1f);

        private CameraRig _rig;
        private ReflectionProbe _probe;
        private Material _sky;
        private float _nextProbe;

        public static void Create(CameraRig rig)
        {
            QualitySettings.vSyncCount = 1;
            QualitySettings.antiAliasing = 4;
            QualitySettings.pixelLightCount = 8;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            QualitySettings.realtimeReflectionProbes = true;
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
            QualitySettings.shadowProjection = ShadowProjection.StableFit;
            QualitySettings.shadowCascades = 4; // PlanetXSoftShadows.shader expects four
            QualitySettings.shadowCascade4Split = new Vector3(0.18f, 0.34f, 0.60f);
            QualitySettings.shadowDistance = 170f;

            var lighting = new GameObject("Lighting").AddComponent<SurfaceLighting>();
            lighting._rig = rig;
            lighting.Build();
        }

        /// <summary>Gives a lamp soft shadows.</summary>
        public static void CastSoftShadows(Light light, float strength, LightShadowResolution resolution)
        {
            light.shadows = LightShadows.Soft;
            light.shadowStrength = strength;
            light.shadowBias = 0.04f;
            light.shadowNormalBias = 0.3f;
            light.shadowNearPlane = 0.1f;
            light.shadowResolution = resolution;
        }

        private void Build()
        {
            var sun = new GameObject("Distant sun").AddComponent<Light>();
            sun.transform.SetParent(transform, false);
            sun.transform.rotation = SunRotation;
            sun.type = LightType.Directional;
            sun.color = SunColor;
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.92f;
            sun.shadowBias = 0.03f;
            sun.shadowNormalBias = 0.25f;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.34f, 0.39f, 0.48f);
            RenderSettings.ambientEquatorColor = new Color(0.25f, 0.28f, 0.34f);
            RenderSettings.ambientGroundColor = new Color(0.13f, 0.14f, 0.17f);

            _sky = new Material(Resources.Load<Shader>("Shaders/PlanetXSky")) { name = "Sky" };
            _sky.SetVector("_SunDirection", TowardsSun);
            _sky.SetColor("_SunColor", SunColor);
            RenderSettings.skybox = _sky;

            _probe = new GameObject("Reflections").AddComponent<ReflectionProbe>();
            _probe.transform.SetParent(transform, false);
            _probe.mode = ReflectionProbeMode.Realtime;
            _probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            _probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            _probe.clearFlags = ReflectionProbeClearFlags.Skybox;
            _probe.hdr = true;
            _probe.resolution = 256; // smooth metal and glass show it clearly
            _probe.shadowDistance = 0f;
            _probe.nearClipPlane = 0.3f;
            _probe.farClipPlane = 90f;
            _probe.size = Vector3.one * (WorldMap.Extent * 3f);
        }

        private void LateUpdate()
        {
            Vector3 at = _rig.FocusPoint + Vector3.up * ProbeHeight;
            bool moved = (at - _probe.transform.position).sqrMagnitude > ProbeMove * ProbeMove;
            if (Time.unscaledTime < _nextProbe - (moved ? ProbeEvery * 0.8f : 0f)) return;
            _nextProbe = Time.unscaledTime + ProbeEvery;
            _probe.transform.position = at;
            _probe.RenderProbe();
        }

        private void OnDestroy() => Destroy(_sky);
    }
}
