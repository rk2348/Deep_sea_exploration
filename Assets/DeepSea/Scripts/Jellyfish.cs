using UnityEngine;

namespace DeepSea
{
    /// <summary>ふわふわと漂い、脈打つように光るクラゲ。</summary>
    public class Jellyfish : MonoBehaviour
    {
        public Transform bell;
        public Light glow;
        public float driftRadius = 3f;
        public float pulseSpeed = 1.2f;

        Vector3 origin;
        float seed;
        float baseIntensity;
        Vector3 bellScale;

        void Start()
        {
            origin = transform.position;
            seed = Random.Range(0f, 100f);
            if (glow != null) baseIntensity = glow.intensity;
            if (bell != null) bellScale = bell.localScale;
        }

        void Update()
        {
            float t = Time.time + seed;
            float pulse = Mathf.Sin(t * pulseSpeed * Mathf.PI * 2f * 0.5f);

            transform.position = origin + new Vector3(
                Mathf.Sin(t * 0.13f) * driftRadius,
                Mathf.Sin(t * 0.21f) * driftRadius * 0.5f + pulse * 0.15f,
                Mathf.Cos(t * 0.11f) * driftRadius);
            transform.Rotate(0f, 8f * Time.deltaTime, 0f, Space.World);

            if (bell != null)
                bell.localScale = new Vector3(bellScale.x * (1f - pulse * 0.08f), bellScale.y * (1f + pulse * 0.1f), bellScale.z * (1f - pulse * 0.08f));
            if (glow != null)
                glow.intensity = baseIntensity * (0.75f + 0.25f * Mathf.Sin(t * 1.7f));
        }
    }
}
