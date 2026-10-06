using UnityEngine;

namespace DeepSea
{
    /// <summary>中心点の周りをゆったりと周回する生物 (サメ・巨大生物)。モデルは +Z が前向き。</summary>
    public class Swimmer : MonoBehaviour
    {
        public float radius = 25f;
        public float speed = 3f;
        public float verticalAmplitude = 4f;
        [Tooltip("楕円のつぶれ具合 (1 = 円)")] public float ellipse = 0.7f;
        public bool clockwise;

        Vector3 center;
        float angle;
        float phase;

        void Start()
        {
            center = transform.position;
            angle = Random.Range(0f, Mathf.PI * 2f);
            phase = Random.Range(0f, 10f);
            transform.position = PositionAt(angle, 0f);
        }

        Vector3 PositionAt(float a, float time)
        {
            return center + new Vector3(Mathf.Cos(a) * radius,
                                        Mathf.Sin(time * 0.15f + phase) * verticalAmplitude,
                                        Mathf.Sin(a) * radius * ellipse);
        }

        /// <summary>seconds 秒後に、周回の中で point にいちばん近いところへ来るよう位置を合わせる (演出用)。</summary>
        public void ArriveNear(Vector3 point, float seconds)
        {
            Vector3 to = point - center;
            float nearest = Mathf.Atan2(to.z / Mathf.Max(ellipse, 0.01f), to.x);
            float dir = clockwise ? -1f : 1f;
            angle = nearest - dir * speed / radius * seconds;
            transform.position = PositionAt(angle, Time.time);
        }

        void Update()
        {
            float dir = clockwise ? -1f : 1f;
            angle += dir * speed / radius * Time.deltaTime;
            Vector3 next = PositionAt(angle, Time.time);
            Vector3 delta = next - transform.position;
            transform.position = next;
            if (delta.sqrMagnitude > 1e-6f)
            {
                Quaternion look = Quaternion.LookRotation(delta.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, look, Time.deltaTime * 2f);
            }
        }
    }
}
