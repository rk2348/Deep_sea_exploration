using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DeepSea.EditorTools
{
    /// <summary>シネマティック「深淵」の MP4 書き出し。</summary>
    public static partial class DeepSeaSetup
    {
        const string CinematicExportKey = "DeepSea.ExportCinematic";
        const string CinematicVideoPath = "Recordings/SharkCinematic.mp4";
        const int CinematicExportWidth = 1920, CinematicExportHeight = 1080, CinematicExportFps = 30;

        /// <summary>
        /// シネマティックのシーンを開いて再生し、30 秒ぶんを 1920x1080 / 30fps の MP4 (音声つき) に書き出す。
        /// 書き出し先はプロジェクト直下の Recordings/SharkCinematic.mp4。終わると再生を止めてフォルダを開く。
        /// </summary>
        [MenuItem("Deep Sea/5. サメ襲撃シネマティックを MP4 で書き出す", priority = 24)]
        public static void ExportSharkCinematic()
        {
            if (EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog("Deep Sea", "再生を止めてから実行してください。", "OK");
                return;
            }
            if (!File.Exists(CinematicScenePath))
            {
                EditorUtility.DisplayDialog("Deep Sea",
                    "シネマティックのシーンがありません。先に「4. サメ襲撃シネマティック (30秒) を生成」を実行してください。", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            EditorSceneManager.OpenScene(CinematicScenePath);
            PlayModeWindow.SetViewType(PlayModeWindow.PlayModeViewTypes.GameView);
            PlayModeWindow.SetCustomRenderingResolution(CinematicExportWidth, CinematicExportHeight, "Cinematic 1080p");
            SessionState.SetBool(CinematicExportKey, true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void RegisterCinematicExport()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChangedForExport;
        }

        static void OnPlayModeChangedForExport(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(CinematicExportKey, false)) return;
            SessionState.EraseBool(CinematicExportKey);

            var director = Object.FindFirstObjectByType<SharkCinematic>();
            if (director == null)
            {
                Debug.LogError("[DeepSea] SharkCinematic が見つからないため書き出せません");
                EditorApplication.ExitPlaymode();
                return;
            }

            string path = Path.GetFullPath(CinematicVideoPath);
            var recorder = new GameObject("Cinematic Recorder").AddComponent<CinematicRecorder>();
            recorder.director = director;
            recorder.outputPath = path;
            recorder.frameRate = CinematicExportFps;
            recorder.onFinished = ok =>
            {
                EditorApplication.ExitPlaymode();
                if (!ok)
                {
                    Debug.LogWarning("[DeepSea] シネマティックの書き出しを中止しました");
                    return;
                }
                Debug.Log("[DeepSea] シネマティックを書き出しました: " + path);
                EditorApplication.delayCall += () => EditorUtility.RevealInFinder(path);
            };
        }
    }
}
