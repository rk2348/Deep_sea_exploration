using UnityEngine;

namespace DeepSea
{
    /// <summary>
    /// 深度に応じて霧の色・濃さ、環境光、太陽光を変化させる。
    /// 浅瀬は明るい青緑、200m を超えるとほぼ真っ暗になりライトが頼りになる。
    /// </summary>
    public class DepthEnvironment : MonoBehaviour
    {
        public Transform viewer;
        public Camera viewCamera;
        public Light sun;

        [System.Serializable]
        public struct Layer
        {
            public float depth;
            public Color fog;
            public Color ambient;
            public float fogDensity;
            public float sunIntensity;
        }

        public Layer[] layers =
        {
            new Layer { depth = 0f,   fog = new Color(0.10f, 0.42f, 0.52f), ambient = new Color(0.42f, 0.58f, 0.62f), fogDensity = 0.016f, sunIntensity = 1.2f },
            new Layer { depth = 60f,  fog = new Color(0.04f, 0.20f, 0.30f), ambient = new Color(0.20f, 0.30f, 0.36f), fogDensity = 0.020f, sunIntensity = 0.6f },
            new Layer { depth = 140f, fog = new Color(0.01f, 0.06f, 0.11f), ambient = new Color(0.09f, 0.12f, 0.17f), fogDensity = 0.020f, sunIntensity = 0.12f },
            new Layer { depth = 230f, fog = new Color(0.004f, 0.018f, 0.04f), ambient = new Color(0.06f, 0.08f, 0.12f), fogDensity = 0.017f, sunIntensity = 0f },
        };

        void OnEnable()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            Apply();
        }

        void LateUpdate() => Apply();

        void Apply()
        {
            if (viewer == null) return;
            float depth = Mathf.Max(0f, -viewer.position.y);
            Layer a = layers[0], b = layers[0];
            float t = 0f;
            for (int i = 0; i < layers.Length; i++)
            {
                if (depth >= layers[i].depth)
                {
                    a = layers[i];
                    b = i + 1 < layers.Length ? layers[i + 1] : layers[i];
                    t = b.depth > a.depth ? Mathf.InverseLerp(a.depth, b.depth, depth) : 0f;
                }
            }
            t = Mathf.SmoothStep(0f, 1f, t);

            Color fog = Color.Lerp(a.fog, b.fog, t);
            RenderSettings.fogColor = fog;
            RenderSettings.fogDensity = Mathf.Lerp(a.fogDensity, b.fogDensity, t);
            RenderSettings.ambientLight = Color.Lerp(a.ambient, b.ambient, t);
            if (viewCamera != null) viewCamera.backgroundColor = fog;
            if (sun != null)
            {
                sun.intensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t);
                sun.enabled = sun.intensity > 0.01f;
            }
        }
    }
}
