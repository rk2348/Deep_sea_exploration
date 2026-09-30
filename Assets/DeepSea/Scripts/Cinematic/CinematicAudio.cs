using UnityEngine;

namespace DeepSea
{
    /// <summary>
    /// シネマティック用の効果音を実行時に合成する (音声ファイル不要)。
    /// 深海のうなり・心音・ソナー・重低音の衝撃 (BRAAM)・不協和音の悲鳴・突進・噛みつき・引きずり込みなど。
    /// </summary>
    public static class CinematicAudio
    {
        const int Rate = 44100;

        static AudioClip Create(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static float Noise(System.Random rng) => (float)rng.NextDouble() * 2f - 1f;

        /// <summary>深海の低いうなり (ループ)。うなりの揺らぎと、遠くで響く金属的な音を含む。</summary>
        public static AudioClip Drone()
        {
            int n = Rate * 8;
            var d = new float[n];
            var rng = new System.Random(11);
            float lp1 = 0f, lp2 = 0f, eerie = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                lp1 += (Noise(rng) - lp1) * 0.012f;
                lp2 += (lp1 - lp2) * 0.012f;
                eerie += 2f * Mathf.PI * (310f + 35f * Mathf.Sin(2f * Mathf.PI * t / 8f)) / Rate;
                d[i] = 0.22f * Mathf.Sin(2f * Mathf.PI * 36.7f * t)
                     + 0.22f * Mathf.Sin(2f * Mathf.PI * 37.2f * t)
                     + 0.12f * Mathf.Sin(2f * Mathf.PI * 55f * t + 0.8f * Mathf.Sin(2f * Mathf.PI * 0.25f * t))
                     + lp2 * 16f
                     + 0.025f * Mathf.Sin(eerie) * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * t / 4f));
            }
            return Create("Drone", Crossfade(d, Rate / 2));
        }

        /// <summary>「ドクン」という心音 1 拍。</summary>
        public static AudioClip Heartbeat()
        {
            int n = (int)(Rate * 0.6f);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float lub = Thump(t, 58f, 1f);
                float dub = t > 0.19f ? Thump(t - 0.19f, 48f, 0.7f) : 0f;
                d[i] = Mathf.Clamp(lub + dub, -1f, 1f);
            }
            return Create("Heartbeat", d);
        }

        static float Thump(float t, float freq, float gain)
        {
            float f = freq * (1f + 0.6f * Mathf.Exp(-t * 40f));
            return gain * (Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 16f) + 0.4f * Mathf.Sin(2f * Mathf.PI * f * 2f * t) * Mathf.Exp(-t * 30f))
                   * Mathf.Min(1f, t * 600f);
        }

        /// <summary>ソナーの「コーン」。near なら反響が短く、すぐ近くに何かいる感じになる。</summary>
        public static AudioClip Ping(bool near)
        {
            float freq = near ? 1150f : 960f;
            float delay = near ? 0.22f : 0.62f;
            int n = (int)(Rate * 2.8f);
            var d = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float s = 0f;
                for (int e = 0; e < 4; e++)
                {
                    float te = t - e * delay;
                    if (te < 0f) continue;
                    float gain = Mathf.Pow(near ? 0.7f : 0.38f, e);
                    s += gain * Mathf.Sin(2f * Mathf.PI * freq * te) * Mathf.Exp(-te * 3.8f) * Mathf.Min(1f, te * 400f);
                }
                d[i] = 0.55f * s;
            }
            return Create(near ? "PingNear" : "Ping", d);
        }

        /// <summary>映画予告のような重低音の「ブワーン」(BRAAM)。</summary>
        public static AudioClip Braam(float baseFreq, float seconds)
        {
            int n = (int)(Rate * seconds);
            var d = new float[n];
            var rng = new System.Random(12);
            float[] voices = { baseFreq, baseFreq * 1.007f, baseFreq * 0.5f, baseFreq * 1.498f };
            float[] gains = { 0.5f, 0.45f, 0.6f, 0.18f };
            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float env = Mathf.Min(1f, t / 0.06f) * Mathf.Exp(-t * 1.6f / seconds * 2f);
                float saw = 0f;
                for (int v = 0; v < voices.Length; v++)
                    for (int k = 1; k <= 9; k++)
                        saw += gains[v] * Mathf.Sin(2f * Mathf.PI * voices[v] * k * t) / k;
                saw += Noise(rng) * 0.15f;
                // 立ち上がりで明るく、すぐに暗くこもる
                float cutoff = Mathf.Lerp(0.015f, 0.25f, Mathf.Exp(-t * 3f));
                lp += (saw - lp) * cutoff;
                lp2 += (lp - lp2) * cutoff;
                d[i] = (float)System.Math.Tanh(lp2 * 1.6f) * env;
            }
            return Create("Braam", d);
        }

        /// <summary>巨体が水をかき分けて通り過ぎる「ゴォォ…」。</summary>
        public static AudioClip Whoosh(float seconds)
        {
            int n = (int)(Rate * seconds);
            var d = new float[n];
            var rng = new System.Random(13);
            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float u = t / seconds;
                float bell = Mathf.Sin(Mathf.PI * u);
                bell *= bell;
                float cutoff = 0.004f + 0.05f * bell;
                lp += (Noise(rng) - lp) * cutoff;
                lp2 += (lp - lp2) * cutoff;
                d[i] = bell * (lp2 * (6f / Mathf.Sqrt(cutoff * 40f)) + 0.35f * Mathf.Sin(2f * Mathf.PI * (38f + 10f * bell) * t));
            }
            return Create("Whoosh", d);
        }

        /// <summary>水圧で船体がきしむ金属音「ギギギ…」。</summary>
        public static AudioClip Creak(float seconds)
        {
            int n = (int)(Rate * seconds);
            var d = new float[n];
            var rng = new System.Random(14);
            float phase = 0f, jitter = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                jitter += (Noise(rng) - jitter) * 0.002f;
                float f = 170f + 55f * Mathf.Sin(2f * Mathf.PI * 0.6f * t) + 400f * jitter;
                phase += 2f * Mathf.PI * f / Rate;
                // 引っかかっては滑る (スティックスリップ) ような断続
                float grain = Mathf.PerlinNoise(t * 38f, 0.3f) > 0.45f ? 1f : 0.25f;
                float env = Mathf.Min(1f, t / 0.15f) * Mathf.Clamp01((seconds - t) / 0.4f);
                d[i] = 0.4f * env * grain * (Mathf.Sin(phase) + 0.5f * Mathf.Sin(phase * 2.01f) + 0.3f * Mathf.Sin(phase * 3.03f) + 0.2f * Noise(rng));
            }
            return Create("Creak", d);
        }

        /// <summary>「ウーッ、ウーッ」と鳴り続ける警報 (ループ)。</summary>
        public static AudioClip Alarm()
        {
            int n = Rate;
            var d = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float local = Mathf.Repeat(t, 0.5f);
                float freq = Mathf.Lerp(520f, 820f, Mathf.Clamp01(local / 0.38f));
                phase += 2f * Mathf.PI * freq / Rate;
                float env = local < 0.38f ? Mathf.Clamp01(local / 0.02f) * Mathf.Clamp01((0.38f - local) / 0.03f) : 0f;
                d[i] = 0.4f * env * (Mathf.Sin(phase) + 0.3f * Mathf.Sin(phase * 3f) + 0.15f * Mathf.Sin(phase * 5f));
            }
            return Create("Alarm", d);
        }

        /// <summary>ホラー映画の弦のような、上昇していく不協和音の悲鳴。</summary>
        public static AudioClip Screech(float seconds)
        {
            int n = (int)(Rate * seconds);
            var d = new float[n];
            var rng = new System.Random(15);
            float[] baseFreqs = { 700f, 741f, 787f, 833f, 882f, 934f, 1402f };
            var phases = new float[baseFreqs.Length];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float u = t / seconds;
                float rise = 1f + 0.8f * u * u;
                float s = 0f;
                for (int v = 0; v < baseFreqs.Length; v++)
                {
                    float vib = 1f + 0.012f * Mathf.Sin(2f * Mathf.PI * (5.5f + v * 0.7f) * t + v);
                    phases[v] += 2f * Mathf.PI * baseFreqs[v] * rise * vib / Rate;
                    // のこぎり波に近い倍音で弓で弾いた感じを出す
                    s += Mathf.Sin(phases[v]) + 0.35f * Mathf.Sin(phases[v] * 2f) + 0.18f * Mathf.Sin(phases[v] * 3f);
                }
                float tremolo = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * 11f * t);
                float env = Mathf.Pow(u, 1.6f) * Mathf.Clamp01((seconds - t) / 0.05f);
                d[i] = env * tremolo * (s * 0.075f + Noise(rng) * 0.04f);
            }
            return Create("Screech", d);
        }

        /// <summary>正面から迫ってくる水流の轟音 (だんだん大きくなる)。</summary>
        public static AudioClip Rush(float seconds)
        {
            int n = (int)(Rate * seconds);
            var d = new float[n];
            var rng = new System.Random(16);
            float lp1 = 0f, lp2 = 0f, phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float u = t / seconds;
                float rise = u * u * u;
                lp1 += (Noise(rng) - lp1) * (0.02f + 0.1f * rise);
                lp2 += (lp1 - lp2) * (0.04f + 0.1f * rise);
                phase += 2f * Mathf.PI * (30f + 30f * rise) / Rate;
                float growl = Mathf.Sin(phase) * (0.7f + 0.3f * Mathf.Sin(2f * Mathf.PI * 9f * t));
                d[i] = Mathf.Clamp01(u * 1.2f) * (lp2 * (4f + 6f * rise) + 0.5f * growl * rise);
            }
            return Create("Rush", d);
        }

        /// <summary>噛みつきの衝撃: 重低音の爆発 + 船体が砕ける音 + 金属がこすれる音。</summary>
        public static AudioClip Impact()
        {
            float seconds = 3.2f;
            int n = (int)(Rate * seconds);
            var d = new float[n];
            var rng = new System.Random(17);
            float lpBurst = 0f, bp1 = 0f, bp2 = 0f, phase = 0f;
            float[] crunches = { 0f, 0.07f, 0.13f, 0.26f, 0.41f, 0.6f };
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                float noise = Noise(rng);
                phase += 2f * Mathf.PI * (28f + 40f * Mathf.Exp(-t * 6f)) / Rate;
                float boom = Mathf.Sin(phase) * Mathf.Exp(-t * 1.5f) * 1.1f;
                lpBurst += (noise - lpBurst) * 0.15f;
                float burst = lpBurst * 2.5f * Mathf.Exp(-t * 10f);
                float crunch = 0f;
                foreach (float c in crunches)
                    if (t >= c) crunch += Mathf.Exp(-(t - c) * 45f);
                crunch = noise * Mathf.Min(1f, crunch) * 0.6f;
                // 帯域を絞ったノイズを揺らして「ギャリギャリ」という金属のこすれ
                bp1 += (noise - bp1) * 0.3f;
                bp2 += (bp1 - bp2) * 0.3f;
                float scrape = (bp1 - bp2) * (0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 17f * t)) * Mathf.Exp(-t * 1.1f) * Mathf.Clamp01((t - 0.1f) * 10f) * 1.6f;
                d[i] = (float)System.Math.Tanh(boom + burst + crunch + scrape);
            }
            return Create("Impact", d);
        }

        /// <summary>ショートした電気系統の「バチバチッ」。</summary>
        public static AudioClip Sparks(float seconds, int seed)
        {
            int n = (int)(Rate * seconds);
            var d = new float[n];
            var rng = new System.Random(seed);
            float env = 0f, hp = 0f, prev = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                if (rng.NextDouble() < 0.0015) env = 0.6f + (float)rng.NextDouble() * 0.4f;
                env *= 0.9985f;
                float noise = Noise(rng);
                hp = 0.9f * (hp + noise - prev);
                prev = noise;
                float buzz = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 120f * t)) * 0.15f;
                d[i] = (hp * 0.8f + buzz) * env * Mathf.Clamp01((seconds - t) / 0.05f);
            }
            return Create("Sparks", d);
        }

        /// <summary>深みへ引きずり込まれる間の、低い轟きと漏れ出す泡の音。</summary>
        public static AudioClip DragRumble(float seconds)
        {
            int n = (int)(Rate * seconds);
            var d = new float[n];
            var rng = new System.Random(18);
            float lp1 = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                lp1 += (Noise(rng) - lp1) * 0.02f;
                lp2 += (lp1 - lp2) * 0.02f;
                float env = Mathf.Min(1f, t / 0.3f) * Mathf.Clamp01((seconds - t) / 1.5f);
                d[i] = lp2 * 10f * env * (0.7f + 0.3f * Mathf.Sin(2f * Mathf.PI * 0.9f * t));
            }
            // ぶくぶくと泡がはじける音を散らす
            for (int b = 0; b < 140; b++)
            {
                int start = (int)(rng.NextDouble() * (n - Rate * 0.1f));
                float f0 = 180f + (float)rng.NextDouble() * 380f;
                float amp = 0.1f + (float)rng.NextDouble() * 0.2f;
                float phase = 0f;
                int len = (int)(Rate * 0.06f);
                for (int j = 0; j < len && start + j < n; j++)
                {
                    float tb = (float)j / Rate;
                    phase += 2f * Mathf.PI * f0 * (1f + tb * 14f) / Rate;
                    d[start + j] += amp * Mathf.Sin(phase) * Mathf.Exp(-tb * 60f);
                }
            }
            return Create("DragRumble", d);
        }

        /// <summary>ラストの重く沈む一撃。</summary>
        public static AudioClip FinalHit()
        {
            float seconds = 4.5f;
            int n = (int)(Rate * seconds);
            var d = new float[n];
            var rng = new System.Random(19);
            float phase = 0f, lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / Rate;
                phase += 2f * Mathf.PI * (24f + 22f * Mathf.Exp(-t * 3f)) / Rate;
                lp += (Noise(rng) - lp) * 0.05f;
                float body = Mathf.Sin(phase) * Mathf.Exp(-t * 0.8f) + lp * 1.5f * Mathf.Exp(-t * 6f);
                d[i] = (float)System.Math.Tanh(body * 1.8f) * 0.9f;
            }
            return Create("FinalHit", d);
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
