using System.Collections.Generic;
using PlanetX.Core;
using UnityEngine;

namespace PlanetX.Game
{
    /// <summary>Bloom and volumetric light, drawn over the world but under the interface.</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class SurfaceFx : MonoBehaviour
    {
        private enum Pass { Bright, Down, Up, Volume, Mix }

        private const int MaxLights = 8; // MAX_LIGHTS in PlanetXPost.shader
        private const int MaxBloomSteps = 6;

        /// <summary>Brightness at which something starts to glow. White surfaces in full sun stay below it.</summary>
        public float BloomThreshold = 0.95f;
        public float BloomStrength = 0.55f;
        public float DustDensity = 0.012f;
        /// <summary>Lamps that light up the dust around them.</summary>
        public IReadOnlyList<Light> Lights { get; set; }

        private readonly Vector4[] _pos = new Vector4[MaxLights], _color = new Vector4[MaxLights], _aim = new Vector4[MaxLights];
        private readonly List<Light> _near = new List<Light>();
        private readonly RenderTexture[] _bloom = new RenderTexture[MaxBloomSteps];
        private readonly Vector3[] _corners = new Vector3[4];
        private Camera _camera;
        private Material _material;

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _camera.allowHDR = true;
            _camera.allowMSAA = true;
            _camera.depthTextureMode |= DepthTextureMode.Depth;
            _material = new Material(Resources.Load<Shader>("Shaders/PlanetXPost")) { name = "Post" };
        }

        private void OnDestroy() => Destroy(_material);

        private void OnRenderImage(RenderTexture source, RenderTexture target)
        {
            RenderTexture volume = RenderVolume(source);
            RenderTexture bloom = RenderBloom(source);
            _material.SetTexture("_Volume", volume);
            _material.SetTexture("_Bloom", bloom);
            _material.SetFloat("_BloomStrength", BloomStrength);
            Graphics.Blit(source, target, _material, (int)Pass.Mix);
            RenderTexture.ReleaseTemporary(volume);
            RenderTexture.ReleaseTemporary(bloom);
        }

        private static RenderTexture Temporary(int width, int height)
        {
            RenderTexture rt = RenderTexture.GetTemporary(Mathf.Max(1, width), Mathf.Max(1, height), 0, RenderTextureFormat.ARGBHalf);
            rt.filterMode = FilterMode.Bilinear;
            rt.wrapMode = TextureWrapMode.Clamp;
            return rt;
        }

        private RenderTexture RenderBloom(RenderTexture source)
        {
            _material.SetFloat("_Threshold", BloomThreshold);
            _material.SetFloat("_Spread", 0.85f);
            int width = source.width / 2, height = source.height / 2, steps = 0;
            _bloom[0] = Temporary(width, height);
            Graphics.Blit(source, _bloom[0], _material, (int)Pass.Bright);
            while (++steps < MaxBloomSteps && Mathf.Min(width, height) > 8)
            {
                width /= 2;
                height /= 2;
                _bloom[steps] = Temporary(width, height);
                Graphics.Blit(_bloom[steps - 1], _bloom[steps], _material, (int)Pass.Down);
            }
            // Each step adds its wider glow to the next sharper one.
            for (int i = steps - 1; i > 0; i--)
            {
                Graphics.Blit(_bloom[i], _bloom[i - 1], _material, (int)Pass.Up);
                RenderTexture.ReleaseTemporary(_bloom[i]);
            }
            return _bloom[0];
        }

        private RenderTexture RenderVolume(RenderTexture source)
        {
            _camera.CalculateFrustumCorners(new Rect(0, 0, 1, 1), _camera.farClipPlane, Camera.MonoOrStereoscopicEye.Mono, _corners);
            var corners = new Matrix4x4();
            // Unity gives them clockwise from the bottom left.
            corners.SetRow(0, transform.TransformVector(_corners[0]));
            corners.SetRow(1, transform.TransformVector(_corners[3]));
            corners.SetRow(2, transform.TransformVector(_corners[1]));
            corners.SetRow(3, transform.TransformVector(_corners[2]));
            _material.SetMatrix("_ViewCorners", corners);
            _material.SetFloat("_DustDensity", DustDensity);
            _material.SetVector("_SunDirection", SurfaceLighting.TowardsSun);
            _material.SetVector("_SunLight", SurfaceLighting.SunColor.linear * 0.75f);
            _material.SetVector("_SkyLight", RenderSettings.ambientSkyColor.linear * 0.8f);
            CollectLights();
            RenderTexture volume = Temporary(source.width / 2, source.height / 2);
            Graphics.Blit(source, volume, _material, (int)Pass.Volume);
            return volume;
        }

        private void CollectLights()
        {
            _near.Clear();
            if (Lights != null)
                foreach (Light l in Lights)
                    if (l != null && l.isActiveAndEnabled && l.intensity > 0.01f) _near.Add(l);
            if (_near.Count > MaxLights)
            {
                Vector3 eye = transform.position + transform.forward * 40f;
                _near.Sort((a, b) => (a.transform.position - eye).sqrMagnitude.CompareTo((b.transform.position - eye).sqrMagnitude));
            }
            int count = Mathf.Min(MaxLights, _near.Count);
            for (int i = 0; i < count; i++)
            {
                Light l = _near[i];
                _pos[i] = l.transform.position;
                _pos[i].w = l.range;
                _color[i] = l.color.linear * (l.intensity * 5f);
                _aim[i] = l.transform.forward;
                _aim[i].w = l.type == LightType.Spot ? Mathf.Cos(l.spotAngle * 0.5f * Mathf.Deg2Rad) : -2f;
            }
            _material.SetInt("_LightCount", count);
            _material.SetVectorArray("_LightPos", _pos);
            _material.SetVectorArray("_LightColor", _color);
            _material.SetVectorArray("_LightAim", _aim);
        }
    }
}
