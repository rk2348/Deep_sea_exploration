using UnityEngine;

namespace DeepSea
{
    /// <summary>
    /// 効果音をすべて実行時に合成する (音声ファイル不要)。
    /// エンジン音・深海の環境音・ソナー・発見・衝突・警告・スキャン音。
    /// </summary>
    public class SubAudio : MonoBehaviour
    {
        public SubmarineController sub;

        const int Rate = 44100;

        AudioSource engine, ambience, scanTone, oneShot;
        AudioClip pingClip, discoverClip, impactClip, warnClip, clickClip;

        void Awake()
        {
            engine = CreateSource("Engine", MakeEngine(), true, 0f);
            ambience = CreateSource("Ambience", MakeAmbience(), true, 0.35f);
            scanTone = CreateSource("ScanTone", MakeTone(620f, 1f, true), true, 0f);
            oneShot = CreateSource("OneShot", null, false, 1f);

            pingClip = MakePing();
            discoverClip = MakeDiscover();
            impactClip = MakeImpact();
            warnClip = MakeWarning();
            clickClip = MakeTone(1400f, 0.04f, false);

            engine.Play();
            ambience.Play();
            scanTone.Play();
        }

        AudioSource CreateSource(string name, AudioClip clip, bool loop, float volume)
        {
            var src = new GameObject(name).AddComponent<AudioSource>();
            src.transform.SetParent(transform, false);
            src.clip = clip;
            src.loop = loop;
            src.volume = volume;
            src.spatialBlend = 0f;
            src.playOnAwake = false;
            return src;
        }

        void Update()
        {
            float throttle = sub != null ? sub.ThrottleAmount : 0f;
            float speed = sub != null ? sub.Speed : 0f;
            engine.volume = Mathf.Lerp(engine.volume, 0.12f + throttle * 0.35f, Time.deltaTime * 3f);
            engine.pitch = Mathf.Lerp(engine.pitch, 0.8f + throttle * 0.35f + speed * 0.03f, Time.deltaTime * 2f);
            float depth = sub != null ? sub.Depth : 0f;
            ambience.pitch = Mathf.Lerp(1f, 0.7f, Mathf.Clamp01(depth / 250f));
        }

        public void SetScanTone(bool active, float progress)
        {
            scanTone.volume = Mathf.MoveTowards(scanTone.volume, active ? 0.18f : 0f, Time.deltaTime * 2f);
            scanTone.pitch = 0.8f + progress * 0.9f;
        }

        public void PlayPing() => oneShot.PlayOneShot(pingClip, 0.8f);
        public void PlayDiscover() => oneShot.PlayOneShot(discoverClip, 0.7f);
        public void PlayImpact(float strength) => oneShot.PlayOneShot(impactClip, Mathf.Lerp(0.25f, 1f, strength));
        public void PlayWarning() => oneShot.PlayOneShot(warnClip, 0.45f);
        public void PlayClick() => oneShot.PlayOneShot(clickClip, 0.4f);

        // ---- 合成 ----

        static AudioClip Create(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip MakeEngine()
        {
            // 2 秒ループ: 低い唸り + 濾波したノイズ
            int n = Rate * 2;
            var d = new float[n];
            var rng = new System.Random(1);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                lp += ((float)rng.NextDouble() * 2f - 1f - lp) * 0.02f;
                d[i] = 0.35f * Mathf.Sin(2f * Mathf.PI * 50f * t)
                     + 0.2f * Mathf.Sin(2f * Mathf.PI * 100f * t + 0.5f)
                     + 0.12f * Mathf.Sin(2f * Mathf.PI * 150f * t) * (0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 4f * t))
                     + lp * 2.5f;
            }
            return Create("Engine", Crossfade(d, Rate / 20));
        }

        static AudioClip MakeAmbience()
        {
            // 6 秒ループ: 低いうねり
            int n = Rate * 6;
            var d = new float[n];
            var rng = new System.Random(2);
            float lp1 = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                lp1 += ((float)rng.NextDouble() * 2f - 1f - lp1) * 0.01f;
                lp2 += (lp1 - lp2) * 0.01f;
                float swell = 0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * t / 6f);
                d[i] = lp2 * 18f * swell + 0.05f * Mathf.Sin(2f * Mathf.PI * 38f * t);
            }
            return Create("Ambience", Crossfade(d, Rate / 4));
        }

        static AudioClip MakeTone(float freq, float seconds, bool loop)
        {
            int n = (int)(Rate * seconds);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float env = loop ? 1f : Mathf.Exp(-t * 60f);
                d[i] = 0.5f * env * (Mathf.Sin(2f * Mathf.PI * freq * t) + 0.3f * Mathf.Sin(2f * Mathf.PI * freq * 2f * t));
            }
            return Create("Tone", d);
        }

        static AudioClip MakePing()
        {
            // 「コーン」+ 反響
            int n = (int)(Rate * 2.2f);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float s = 0f;
                for (int e = 0; e < 3; e++)
                {
                    float te = t - e * 0.55f;
                    if (te < 0f) continue;
                    float gain = Mathf.Pow(0.35f, e);
                    s += gain * Mathf.Sin(2f * Mathf.PI * 1180f * te) * Mathf.Exp(-te * 4.5f) * Mathf.Min(1f, te * 400f);
                }
                d[i] = 0.6f * s;
            }
            return Create("Ping", d);
        }

        static AudioClip MakeDiscover()
        {
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
            float step = 0.11f;
            int n = (int)(Rate * (step * notes.Length + 0.8f));
            var d = new float[n];
            for (int k = 0; k < notes.Length; k++)
            {
                int start = (int)(Rate * step * k);
                for (int i = start; i < n; i++)
                {
                    float t = (float)(i - start) / Rate;
                    d[i] += 0.22f * Mathf.Sin(2f * Mathf.PI * notes[k] * t) * Mathf.Exp(-t * 3.5f) * Mathf.Min(1f, t * 300f);
                }
            }
            return Create("Discover", d);
        }

        static AudioClip MakeImpact()
        {
            int n = (int)(Rate * 0.8f);
            var d = new float[n];
            var rng = new System.Random(3);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                lp += ((float)rng.NextDouble() * 2f - 1f - lp) * 0.08f;
                d[i] = (lp * 2.2f * Mathf.Exp(-t * 9f) + 0.7f * Mathf.Sin(2f * Mathf.PI * 55f * t) * Mathf.Exp(-t * 6f));
            }
            return Create("Impact", d);
        }

        static AudioClip MakeWarning()
        {
            int n = (int)(Rate * 0.45f);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                bool on = t < 0.12f || (t > 0.2f && t < 0.32f);
                d[i] = on ? 0.35f * Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 880f * t)) * 0.5f : 0f;
            }
            return Create("Warning", d);
        }

        /// <summary>ループの継ぎ目を目立たなくするため、末尾を先頭にクロスフェードして切り詰める。</summary>
        static float[] Crossfade(float[] d, int len)
        {
            int n = d.Length - len;
            var result = new float[n];
            for (int i = 0; i < n; i++)
            {
                float w = i < len ? (float)i / len : 1f;
                result[i] = d[i] * w + (i < len ? d[n + i] * (1f - w) : 0f);
            }
            return result;
        }
    }
}
