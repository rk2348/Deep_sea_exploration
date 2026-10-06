using UnityEngine;

namespace DeepSea
{
    /// <summary>
    /// ライドの BGM。SubAudio と同じく実行時に合成する (音声ファイル不要)。
    /// 場面の雰囲気ごとにループを用意し、切り替えはクロスフェードで行う。
    /// </summary>
    public class RideMusic : MonoBehaviour
    {
        public enum Mood { None, Wonder, Mystery, Danger, Finale }

        [Range(0f, 1f)] public float volume = 0.45f;
        [Tooltip("曲が入れ替わる速さ (音量/秒)")] public float fadeSpeed = 0.35f;

        const int Rate = 22050;

        // ド・ラ・ファ・ソ… の周波数 (Hz)
        const float C3 = 130.81f, D3 = 146.83f, E3 = 164.81f, F3 = 174.61f, G3 = 196f, A3 = 220f, Bb3 = 233.08f, B3 = 246.94f;
        const float C4 = 261.63f, Cs4 = 277.18f, E4 = 329.63f;

        AudioSource wonder, mystery, danger;
        Mood mood = Mood.None;

        void Awake()
        {
            // 明るい浅瀬: C - Am - F - G の和音に、上っていく分散和音
            wonder = CreateSource("Wonder", MakeLoop("Wonder", new[]
            {
                new[] { C3, G3, C4, E4 }, new[] { A3 / 2f, E3, A3, C4 },
                new[] { F3 / 2f, C3, F3, A3 }, new[] { G3 / 2f, D3, G3, B3 },
            }, 4f, 0.25f, 0.11f, 0.16f, 5f, 2f));

            // 光の届かない深海: 低い短調の和音に、まばらな鈴の音
            mystery = CreateSource("Mystery", MakeLoop("Mystery", new[]
            {
                new[] { D3 / 2f, A3 / 2f, D3, F3 }, new[] { Bb3 / 4f, F3 / 2f, Bb3 / 2f, D3 },
                new[] { G3 / 4f, D3 / 2f, G3 / 2f, Bb3 / 2f }, new[] { A3 / 4f, E3 / 2f, A3 / 2f, Cs4 / 2f },
            }, 6f, 1.5f, 0.16f, 0.1f, 1.6f, 8f));

            // 巨大ザメ: 速く刻む低音
            danger = CreateSource("Danger", MakeLoop("Danger", new[]
            {
                new[] { D3 / 2f, D3, F3, A3 }, new[] { D3 / 2f, D3, F3, A3 },
                new[] { Bb3 / 4f, Bb3 / 2f, D3, F3 }, new[] { A3 / 4f, A3 / 2f, Cs4 / 2f, E3 },
            }, 2f, 0.125f, 0.1f, 0.3f, 14f, 1f));
        }

        AudioSource CreateSource(string name, AudioClip clip)
        {
            var src = new GameObject("Music " + name).AddComponent<AudioSource>();
            src.transform.SetParent(transform, false);
            src.clip = clip;
            src.loop = true;
            src.volume = 0f;
            src.spatialBlend = 0f;
            src.playOnAwake = false;
            src.Play();
            return src;
        }

        public void SetMood(Mood next) => mood = next;

        void Update()
        {
            float step = fadeSpeed * Time.unscaledDeltaTime;
            bool bright = mood == Mood.Wonder || mood == Mood.Finale;
            // フィナーレは同じ曲を 1 音高く、少し大きく鳴らす
            float finale = mood == Mood.Finale ? 1f : 0f;
            wonder.pitch = Mathf.MoveTowards(wonder.pitch, Mathf.Lerp(1f, 1.1225f, finale), Time.unscaledDeltaTime * 0.05f);
            wonder.volume = Mathf.MoveTowards(wonder.volume, bright ? volume * Mathf.Lerp(0.8f, 1f, finale) : 0f, step);
            mystery.volume = Mathf.MoveTowards(mystery.volume, mood == Mood.Mystery ? volume : 0f, step);
            danger.volume = Mathf.MoveTowards(danger.volume, mood == Mood.Danger ? volume : 0f, step * 3f);
        }

        /// <summary>
        /// 和音の列からループ曲を作る。各和音は「持続音 (パッド)」と、step 秒ごとに和音の音を順に鳴らす「分散和音」からなる。
        /// 音の余韻は曲の先頭へ回り込ませるので、ループの継ぎ目は聞こえない。
        /// </summary>
        static AudioClip MakeLoop(string name, float[][] chords, float chordSeconds, float step, float padGain,
            float pluckGain, float pluckDecay, float pluckOctave)
        {
            int chordSamples = (int)(Rate * chordSeconds);
            int n = chordSamples * chords.Length;
            var d = new float[n];
            const float TwoPi = Mathf.PI * 2f;

            for (int c = 0; c < chords.Length; c++)
            {
                float[] notes = chords[c];
                int start = c * chordSamples;

                // パッド: 次の和音と重なるよう、和音の長さの 1.5 倍かけてふくらんで消える
                int padLen = chordSamples * 3 / 2;
                foreach (float f in notes)
                {
                    for (int i = 0; i < padLen; i++)
                    {
                        float t = (float)i / Rate;
                        float env = Mathf.Sin(Mathf.PI * i / padLen);
                        d[(start + i) % n] += padGain * env * env * (Mathf.Sin(TwoPi * f * t) + 0.25f * Mathf.Sin(TwoPi * f * 2f * t + 1f));
                    }
                }

                // 分散和音: 和音の音を下から順に、最後の 1 音だけ 1 オクターブ上で
                int steps = Mathf.RoundToInt(chordSeconds / step);
                int pluckLen = Mathf.Min(n, (int)(Rate * Mathf.Max(0.3f, 6f / pluckDecay)));
                for (int s = 0; s < steps; s++)
                {
                    float f = notes[s % notes.Length] * pluckOctave * (s % 8 == 7 ? 2f : 1f);
                    int from = start + (int)(Rate * step * s);
                    for (int i = 0; i < pluckLen; i++)
                    {
                        float t = (float)i / Rate;
                        float env = Mathf.Exp(-t * pluckDecay) * Mathf.Min(1f, t * 250f);
                        d[(from + i) % n] += pluckGain * env * (Mathf.Sin(TwoPi * f * t) + 0.3f * Mathf.Sin(TwoPi * f * 2f * t));
                    }
                }
            }

            float peak = 0f;
            foreach (float v in d) peak = Mathf.Max(peak, Mathf.Abs(v));
            if (peak > 0f)
            {
                float gain = 0.8f / peak;
                for (int i = 0; i < n; i++) d[i] *= gain;
            }

            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(d, 0);
            return clip;
        }
    }
}
