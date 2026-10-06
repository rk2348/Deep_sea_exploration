#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using Unity.Collections;
using UnityEditor;
using UnityEditor.Media;
using UnityEngine;

namespace DeepSea
{
    /// <summary>
    /// シネマティックを最初から最後まで再生し、画面と音を MP4 に書き出す (エディタ専用)。
    /// Time.captureFramerate で時間を固定刻みにし、音は AudioRenderer で同じ刻みに合わせて取り出すので、
    /// 書き出しに時間がかかっても映像と音はずれない。メニュー「Deep Sea/5. ～ MP4 で書き出す」から使う。
    /// </summary>
    public class CinematicRecorder : MonoBehaviour
    {
        public SharkCinematic director;
        public string outputPath;
        public int frameRate = 30;
        /// <summary>書き出しが終わったとき (成功したら true)。</summary>
        public Action<bool> onFinished;

        MediaEncoder encoder;
        Texture2D frame;
        bool audioStarted;

        IEnumerator Start()
        {
            // 監督の Start (音や字幕の準備) が済むのを待つ
            yield return null;

            director.loop = false;
            Time.captureFramerate = frameRate;
            audioStarted = AudioRenderer.Start();
            director.Play();

            int frames = Mathf.CeilToInt(SharkCinematic.Duration * frameRate);
            bool ok = true;
            for (int i = 0; i < frames; i++)
            {
                yield return null;
                yield return new WaitForEndOfFrame();
                if (!WriteFrame())
                {
                    ok = false;
                    break;
                }
                if (EditorUtility.DisplayCancelableProgressBar("シネマティックを書き出し中",
                        $"{i + 1} / {frames} フレーム", (i + 1f) / frames))
                {
                    ok = false;
                    break;
                }
            }

            Finish();
            if (!ok && File.Exists(outputPath)) File.Delete(outputPath);
            onFinished?.Invoke(ok);
        }

        bool WriteFrame()
        {
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            try
            {
                // H.264 は幅と高さが偶数でないと書き出せない
                int w = shot.width & ~1, h = shot.height & ~1;
                if (encoder == null && !OpenEncoder(w, h)) return false;
                if (w != frame.width || h != frame.height)
                {
                    Debug.LogError($"[DeepSea] 書き出し中にゲームビューの大きさが変わりました ({frame.width}x{frame.height} → {w}x{h})");
                    return false;
                }

                if (shot.format == TextureFormat.RGBA32 && shot.width == w && shot.height == h)
                    encoder.AddFrame(shot);
                else
                {
                    frame.SetPixels(shot.GetPixels(0, 0, w, h));
                    frame.Apply(false);
                    encoder.AddFrame(frame);
                }
            }
            finally
            {
                Destroy(shot);
            }

            if (audioStarted)
            {
                int samples = AudioRenderer.GetSampleCountForCaptureFrame();
                using (var buffer = new NativeArray<float>(samples * ChannelCount(), Allocator.Temp))
                {
                    AudioRenderer.Render(buffer);
                    encoder.AddSamples(buffer);
                }
            }
            return true;
        }

        bool OpenEncoder(int width, int height)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
            if (File.Exists(outputPath)) File.Delete(outputPath);

            var video = new VideoTrackAttributes
            {
                frameRate = new MediaRational(frameRate),
                width = (uint)width,
                height = (uint)height,
                includeAlpha = false,
                bitRateMode = VideoBitrateMode.High,
            };
            try
            {
                if (audioStarted)
                {
                    var audio = new AudioTrackAttributes
                    {
                        sampleRate = new MediaRational(AudioSettings.outputSampleRate),
                        channelCount = (ushort)ChannelCount(),
                        language = "ja",
                    };
                    encoder = new MediaEncoder(outputPath, video, audio);
                }
                else
                {
                    Debug.LogWarning("[DeepSea] 音を取り出せないため、映像だけを書き出します");
                    encoder = new MediaEncoder(outputPath, video);
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[DeepSea] MP4 の書き出しを開始できません: " + e.Message);
                return false;
            }
            frame = new Texture2D(width, height, TextureFormat.RGBA32, false);
            Debug.Log($"[DeepSea] {width}x{height} {frameRate}fps で書き出します: {outputPath}");
            return true;
        }

        static int ChannelCount()
        {
            switch (AudioSettings.speakerMode)
            {
                case AudioSpeakerMode.Mono: return 1;
                case AudioSpeakerMode.Quad: return 4;
                case AudioSpeakerMode.Surround: return 5;
                case AudioSpeakerMode.Mode5point1: return 6;
                case AudioSpeakerMode.Mode7point1: return 8;
                case AudioSpeakerMode.Prologic: return 2;
                default: return 2;
            }
        }

        void Finish()
        {
            EditorUtility.ClearProgressBar();
            encoder?.Dispose();
            encoder = null;
            if (audioStarted) AudioRenderer.Stop();
            audioStarted = false;
            Time.captureFramerate = 0;
            if (frame != null) Destroy(frame);
        }

        // 途中で再生を止められたときも、ファイルを閉じて後始末する
        void OnDestroy()
        {
            if (encoder != null) Finish();
        }
    }
}
#endif
