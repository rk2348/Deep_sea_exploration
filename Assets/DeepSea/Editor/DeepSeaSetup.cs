using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;

namespace DeepSea.EditorTools
{
    /// <summary>
    /// メニュー「Deep Sea」から VR 設定とゲームシーンの自動生成を行う。
    /// バッチモード: -executeMethod DeepSea.EditorTools.DeepSeaSetup.SetupAll
    /// </summary>
    public static class DeepSeaSetup
    {
        const string Root = "Assets/DeepSea";
        const string Pack = "Assets/Distant Lands/Thalassophobia - Low Poly Oceans";
        const string PrefabRoot = Pack + "/Contents/Prefabs";
        const string ScenePath = Root + "/Scenes/DeepSea.unity";
        const string SharkTestScenePath = Root + "/Scenes/SharkAttackTest.unity";
        const string GiantSharkPrefab = "Assets/Animal pack deluxe/Prefabs/Great_white_shark_prefab.prefab";
        const string GiantSharkMaterial = "Assets/Animal pack deluxe/Materials/great_white_shark_mat.mat";
        const float GiantSharkLength = 16f;
        const string QuestApkPath = "Builds/Quest/DeepSea.apk";
        const string QuestPackageName = "com.DefaultCompany.DeepSeaExploration";

        // 地形: 800m 四方、y = -330 〜 -10
        const float TerrainSize = 800f;
        const float TerrainBottom = -330f;
        const float TerrainHeight = 320f;

        static readonly Vector2 SpawnXZ = new Vector2(0f, -262f);
        static readonly Vector2 BasePos = new Vector2(-40f, -274f);
        static readonly Vector2 KelpForestPos = new Vector2(85f, -150f);
        static readonly Vector2 BrainCoralPos = new Vector2(32f, -205f);
        static readonly Vector2 WreckPos = new Vector2(-60f, -20f);
        static readonly Vector2 SunkenSubPos = new Vector2(95f, 55f);
        static readonly Vector2 TemplePos = new Vector2(0f, 318f);

        static Terrain terrain;
        static System.Random rng;
        static readonly List<(Vector2 center, float radius)> keepClear = new List<(Vector2, float)>();

        // ------------------------------------------------------------------ menu

        [MenuItem("Deep Sea/すべてセットアップ (VR設定 + シーン生成)", priority = 0)]
        public static void SetupAll()
        {
            ConfigureXR();
            BuildScene();
            Debug.Log("[DeepSea] セットアップ完了: " + ScenePath);
        }

        [MenuItem("Deep Sea/1. VR (OpenXR) を設定", priority = 20)]
        public static void ConfigureXR()
        {
            EnsureFolder("Assets/XR");
            EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perTarget);
            if (perTarget == null)
            {
                perTarget = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>("Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                if (perTarget == null)
                {
                    perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                    AssetDatabase.CreateAsset(perTarget, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                }
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, perTarget, true);
            }

            var profiles = new HashSet<string>
            {
                "OculusTouchControllerProfile", "MetaQuestTouchPlusControllerProfile", "MetaQuestTouchProControllerProfile",
                "ValveIndexControllerProfile", "HTCViveControllerProfile", "KHRSimpleControllerProfile",
                "MicrosoftMotionControllerProfile", "HPReverbG2ControllerProfile",
            };

            foreach (var group in new[] { BuildTargetGroup.Standalone, BuildTargetGroup.Android })
            {
                if (!perTarget.HasSettingsForBuildTarget(group)) perTarget.CreateDefaultSettingsForBuildTarget(group);
                if (!perTarget.HasManagerSettingsForBuildTarget(group)) perTarget.CreateDefaultManagerSettingsForBuildTarget(group);
                var general = perTarget.SettingsForBuildTarget(group);
                general.InitManagerOnStart = true;
                EditorUtility.SetDirty(general);

                bool assigned = XRPackageMetadataStore.AssignLoader(general.AssignedSettings, "UnityEngine.XR.OpenXR.OpenXRLoader", group);
                Debug.Log($"[DeepSea] OpenXR loader ({group}): {(assigned ? "assigned" : "already assigned or failed")}");

                FeatureHelpers.RefreshFeatures(group);
                var openxr = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
                if (openxr == null)
                {
                    Debug.LogWarning($"[DeepSea] OpenXR settings for {group} not found yet. Run the menu again after the editor finishes importing.");
                    continue;
                }
                foreach (var feature in openxr.GetFeatures())
                {
                    string typeName = feature.GetType().Name;
                    bool enable = profiles.Contains(typeName) || (group == BuildTargetGroup.Android && typeName == "MetaQuestFeature");
                    if (enable && !feature.enabled)
                    {
                        feature.enabled = true;
                        EditorUtility.SetDirty(feature);
                        Debug.Log($"[DeepSea] OpenXR feature enabled ({group}): {typeName}");
                    }
                }
                EditorUtility.SetDirty(openxr);
            }

            // Quest (Android) 単体ビルド用の推奨設定
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            if (PlayerSettings.Android.minSdkVersion < AndroidSdkVersions.AndroidApiLevel32)
                PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
            // テンプレートのままのパッケージ名だと、他のテンプレート製アプリと衝突して上書きインストールされる
            if (PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android).Contains("com.unity.template"))
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, QuestPackageName);

            // Quest で使われる品質レベルの URP 設定
            var mobileAssets = new List<RenderPipelineAsset>();
            QualitySettings.GetAllRenderPipelineAssetsForPlatform("Android", ref mobileAssets);
            foreach (var asset in mobileAssets)
            {
                if (!(asset is UniversalRenderPipelineAsset mobile)) continue;
                mobile.renderScale = 1f;                 // 縮小するとレンズ越しにぼやけて文字が読みにくい
                mobile.supportsHDR = false;              // 中間バッファを使わず直接描画する (ポストプロセスは VRRig が切る)
                mobile.supportsCameraDepthTexture = true; // 光の筋などのソフトパーティクルが参照する
                EditorUtility.SetDirty(mobile);
            }

            // VR ではアンチエイリアスが重要
            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.msaaSampleCount = 4;
                EditorUtility.SetDirty(urp);
            }
            for (int i = 0; i < QualitySettings.count; i++)
            {
                if (QualitySettings.GetRenderPipelineAssetAt(i) is UniversalRenderPipelineAsset q)
                {
                    q.msaaSampleCount = 4;
                    EditorUtility.SetDirty(q);
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[DeepSea] VR (OpenXR) configuration done.");
        }

        /// <summary>
        /// Meta Quest 単体で動く APK を作る。出力先: Builds/Quest/DeepSea.apk
        /// バッチモード: -buildTarget Android -executeMethod DeepSea.EditorTools.DeepSeaSetup.BuildQuest
        /// </summary>
        [MenuItem("Deep Sea/4. Quest 用 APK をビルド", priority = 23)]
        public static void BuildQuest()
        {
            ConfigureXR();
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(QuestApkPath));
            EditorUserBuildSettings.buildAppBundle = false;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = QuestApkPath,
                targetGroup = BuildTargetGroup.Android,
                target = BuildTarget.Android,
            });
            bool ok = report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded;
            if (ok) Debug.Log($"[DeepSea] Quest ビルド完了: {QuestApkPath} ({report.summary.totalSize / (1024 * 1024)} MB)");
            else Debug.LogError($"[DeepSea] Quest ビルド失敗: {report.summary.result} (エラー {report.summary.totalErrors} 件)");
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
            else if (ok) EditorUtility.RevealInFinder(QuestApkPath);
        }

        [MenuItem("Deep Sea/スコアの保存フォルダを開く", priority = 40)]
        public static void OpenScoreFolder()
        {
            System.IO.Directory.CreateDirectory(ScoreBoard.Folder);
            EditorUtility.RevealInFinder(System.IO.File.Exists(ScoreBoard.JsonPath) ? ScoreBoard.JsonPath : ScoreBoard.Folder);
        }

        [MenuItem("Deep Sea/スコアをリセット (バックアップあり)", priority = 41)]
        public static void ResetScores()
        {
            if (!Application.isBatchMode &&
                !EditorUtility.DisplayDialog("スコアのリセット", "ランキングを空にします。現在の記録はバックアップとして残ります。", "リセット", "キャンセル"))
                return;
            new ScoreBoard().ResetWithBackup();
        }

        [MenuItem("Deep Sea/2. ゲームシーンを生成", priority = 21)]
        public static void BuildScene()
        {
            if (!EditorApplication.isPlaying && !Application.isBatchMode)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            }
            GenerateScene(ScenePath, sharkTest: false);
        }

        /// <summary>
        /// 巨大ザメの襲撃を確認するためのテストシーン。本編と同じ海で、タイトルを飛ばしてすぐ探査が始まり、
        /// 数秒でサメが襲ってきて以後も短い間隔で繰り返す。ビルド設定には登録しない。
        /// バッチモード: -executeMethod DeepSea.EditorTools.DeepSeaSetup.BuildSharkTestScene
        /// </summary>
        [MenuItem("Deep Sea/3. サメ襲撃テストシーンを生成", priority = 22)]
        public static void BuildSharkTestScene()
        {
            if (!EditorApplication.isPlaying && !Application.isBatchMode)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            }
            GenerateScene(SharkTestScenePath, sharkTest: true);
        }

        static void GenerateScene(string scenePath, bool sharkTest)
        {

            EnsureFolder(Root + "/Scenes");
            EnsureFolder(Root + "/Materials");
            EnsureFolder(Root + "/Generated");

            rng = new System.Random(20260930);
            keepClear.Clear();
            keepClear.Add((SpawnXZ, 14f));
            keepClear.Add((BasePos, 24f));
            keepClear.Add((KelpForestPos, 16f));
            keepClear.Add((BrainCoralPos, 6f));
            keepClear.Add((WreckPos, 30f));
            keepClear.Add((SunkenSubPos, 22f));
            keepClear.Add((TemplePos, 42f));

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var mats = new Mats();

            var sun = CreateLighting();
            terrain = CreateTerrain();
            CreateOceanDressing();

            var env = new GameObject("Environment").transform;
            DecorateReef(env);
            DecorateTwilight(env);
            DecorateMidnight(env);
            DecorateWalls(env);

            var targets = new GameObject("Discoveries").transform;
            Transform homeBase = CreateHomeBase(mats);
            CreateDiscoveries(targets, mats);
            CreateSeaLife(targets, mats);

            var sub = CreateSubmarine(mats, out Camera cam);

            var systems = new GameObject("GameSystems");
            var game = systems.AddComponent<GameManager>();
            game.sub = sub.GetComponent<SubmarineController>();
            game.input = sub.GetComponent<SubInput>();
            game.sfx = sub.GetComponent<SubAudio>();
            game.homeBase = homeBase;
            game.scores = systems.AddComponent<ScoreKeeper>();
            game.scores.game = game;
            // アトラクションモード: 決まったコースを自動で巡る。テストシーンは自由に操縦して確かめたいのでオフ
            game.attractionMode = !sharkTest;
            if (game.attractionMode)
            {
                game.ride = systems.AddComponent<RideDirector>();
                game.ride.game = game;
                game.ride.music = systems.AddComponent<RideMusic>();
            }
            var depthEnv = systems.AddComponent<DepthEnvironment>();
            depthEnv.viewer = cam.transform;
            depthEnv.viewCamera = cam;
            depthEnv.sun = sun;

            sub.GetComponent<Scanner>().game = game;
            sub.GetComponent<Sonar>().game = game;
            sub.GetComponent<CockpitHUD>().game = game;
            var shark = CreateGiantShark(game, cam.transform);
            if (game.ride != null) game.ride.shark = shark;

            if (sharkTest)
            {
                game.skipIntro = true;
                if (shark != null)
                {
                    shark.firstAttackDelay = 3f;
                    shark.attackInterval = new Vector2(8f, 12f);
                    shark.minDepth = 0f;
                }
            }

            EditorSceneManager.SaveScene(scene, scenePath);
            if (!sharkTest)
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(scenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[DeepSea] Scene generated: " + scenePath);
        }

        // ------------------------------------------------------------------ lighting & ocean

        static Light CreateLighting()
        {
            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(0.72f, 0.95f, 1f);
            sun.intensity = 1.2f;
            sun.shadows = LightShadows.None;
            sunGo.transform.rotation = Quaternion.Euler(68f, -25f, 0f);

            RenderSettings.skybox = null;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.42f, 0.58f, 0.62f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.1f, 0.42f, 0.52f);
            RenderSettings.fogDensity = 0.016f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;

            var lighting = new LightingSettings { bakedGI = false, realtimeGI = false };
            string path = Root + "/Generated/DeepSeaLighting.lighting";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(lighting, path);
            Lightmapping.lightingSettings = lighting;

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(Pack + "/PostFX/Deep Sea Profile URP.asset");
            if (profile != null)
            {
                var vol = new GameObject("Post Processing").AddComponent<Volume>();
                vol.isGlobal = true;
                vol.sharedProfile = profile;
            }
            return sun;
        }

        static void CreateOceanDressing()
        {
            var surface = LoadPrefab("Water Surface");
            if (surface != null)
            {
                var go = Place(surface, null, new Vector3(0f, 0f, 0f), 0f, 1400f, ground: false);
                foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            }
            var shafts = LoadPrefab("Particles/Sunshafts (Area)");
            if (shafts != null)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(shafts);
                go.transform.position = new Vector3(0f, -4f, -215f);
            }
        }

        // ------------------------------------------------------------------ terrain

        static readonly AnimationCurve DepthProfile = new AnimationCurve(
            new Keyframe(-400f, -26f), new Keyframe(-160f, -48f), new Keyframe(-95f, -92f),
            new Keyframe(70f, -128f), new Keyframe(150f, -228f), new Keyframe(235f, -290f), new Keyframe(400f, -300f));

        static float FloorHeight(float x, float z)
        {
            float y = DepthProfile.Evaluate(z);
            float deepT = Mathf.InverseLerp(-26f, -300f, y);

            // 起伏
            float n = Fbm(x * 0.011f + 13.1f, z * 0.011f + 7.7f) - 0.5f;
            float detail = Mathf.PerlinNoise(x * 0.05f + 3f, z * 0.05f + 9f) - 0.5f;
            y += n * Mathf.Lerp(14f, 30f, deepT) + detail * 3f;

            // 深海に向かう海溝
            float channelX = Mathf.Sin(z * 0.012f) * 45f;
            y -= 22f * Mathf.Exp(-Mathf.Pow((x - channelX) / 75f, 2f)) * Mathf.InverseLerp(40f, 200f, z);

            // 外周の崖 (探査区域の壁)
            float edgeDist = TerrainSize * 0.5f - Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
            float wall = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(90f, 12f, edgeDist));
            float wallTop = -14f + (Mathf.PerlinNoise(x * 0.03f, z * 0.03f) - 0.5f) * 16f;
            y = Mathf.Lerp(y, wallTop, wall);

            return Mathf.Clamp(y, TerrainBottom + 2f, TerrainBottom + TerrainHeight - 2f);
        }

        static float Fbm(float x, float z)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int i = 0; i < 4; i++)
            {
                sum += Mathf.PerlinNoise(x, z) * amp;
                norm += amp;
                x *= 2.03f; z *= 2.03f; amp *= 0.5f;
            }
            return sum / norm;
        }

        static Terrain CreateTerrain()
        {
            const int res = 513;
            var data = new TerrainData { heightmapResolution = res };
            data.size = new Vector3(TerrainSize, TerrainHeight, TerrainSize);

            var heights = new float[res, res];
            for (int iz = 0; iz < res; iz++)
            for (int ix = 0; ix < res; ix++)
            {
                float x = -TerrainSize * 0.5f + TerrainSize * ix / (res - 1);
                float z = -TerrainSize * 0.5f + TerrainSize * iz / (res - 1);
                heights[iz, ix] = (FloorHeight(x, z) - TerrainBottom) / TerrainHeight;
            }
            data.SetHeights(0, 0, heights);

            // テクスチャ: 砂・岩・海草
            string layerDir = Pack + "/Scenes/Terrain/";
            var sand = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerDir + "Stylized Sand.terrainlayer");
            var rock = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerDir + "Stylized Rock.terrainlayer");
            var grass = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerDir + "Stylized Green Grass.terrainlayer");
            if (sand != null && rock != null && grass != null)
            {
                data.terrainLayers = new[] { sand, rock, grass };
                const int ares = 256;
                data.alphamapResolution = ares;
                var alpha = new float[ares, ares, 3];
                for (int iz = 0; iz < ares; iz++)
                for (int ix = 0; ix < ares; ix++)
                {
                    float nx = (float)ix / (ares - 1), nz = (float)iz / (ares - 1);
                    float steep = data.GetSteepness(nx, nz);
                    float y = data.GetInterpolatedHeight(nx, nz) + TerrainBottom;
                    float r = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(18f, 34f, steep));
                    r = Mathf.Max(r, Mathf.InverseLerp(-150f, -260f, y) * 0.55f);
                    float patch = Mathf.PerlinNoise(nx * 18f, nz * 18f);
                    float g = (1f - r) * Mathf.InverseLerp(-90f, -40f, y) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.7f, patch));
                    float s = Mathf.Max(0f, 1f - r - g);
                    alpha[iz, ix, 0] = s;
                    alpha[iz, ix, 1] = r;
                    alpha[iz, ix, 2] = g;
                }
                data.SetAlphamaps(0, 0, alpha);
            }

            string path = Root + "/Generated/SeaFloor.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(data, path);

            var go = Terrain.CreateTerrainGameObject(data);
            go.name = "Sea Floor";
            go.transform.position = new Vector3(-TerrainSize * 0.5f, TerrainBottom, -TerrainSize * 0.5f);
            var t = go.GetComponent<Terrain>();
            t.heightmapPixelError = 6f;
            t.drawInstanced = true;
            t.shadowCastingMode = ShadowCastingMode.Off;
            var rp = GraphicsSettings.defaultRenderPipeline;
            if (rp != null && rp.defaultTerrainMaterial != null) t.materialTemplate = rp.defaultTerrainMaterial;
            return t;
        }

        static float Ground(float x, float z) => terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y;

        static Vector3 GroundNormal(float x, float z)
        {
            Vector3 p = terrain.transform.position;
            return terrain.terrainData.GetInterpolatedNormal((x - p.x) / TerrainSize, (z - p.z) / TerrainSize);
        }

        static float Steepness(float x, float z)
        {
            Vector3 p = terrain.transform.position;
            return terrain.terrainData.GetSteepness((x - p.x) / TerrainSize, (z - p.z) / TerrainSize);
        }

        static Vector3 OnGround(Vector2 xz, float offset = 0f) => new Vector3(xz.x, Ground(xz.x, xz.y) + offset, xz.y);

        // ------------------------------------------------------------------ decoration

        static void DecorateReef(Transform env)
        {
            var parent = Group(env, "Sunlit Reef");
            var area = new Rect(-320f, -310f, 640f, 200f);

            // サンゴ礁のかたまり (スタート地点の正面にも配置)
            var patches = new List<Vector2> { new Vector2(0f, -232f), new Vector2(-22f, -214f), new Vector2(26f, -222f), new Vector2(-8f, -190f) };
            while (patches.Count < 40)
            {
                Vector2 c = RandomPointIn(area);
                if (!IsReserved(c)) patches.Add(c);
            }
            System.Func<Vector2> inPatch = () => patches[rng.Next(patches.Count)] + Random2(13f);
            System.Func<Vector2> anywhere = () => RandomPointIn(area);

            Scatter(parent, LoadFolder("Environment/Coral/Hard Coral"), 340, inPatch, 1.5f, 6f, 0f, 75f, 30f, 0.1f, true, false);
            Scatter(parent, LoadFolder("Environment/Coral/Soft Corals"), 240, inPatch, 1f, 4f, 0f, 75f, 30f, 0.05f, true, false);
            Scatter(parent, LoadMany("Environment/Coral/Anemone", "Environment/Coral/Barnacle 1", "Environment/Coral/Barnacle 2",
                "Environment/Coral/Barnacle 3", "Environment/Coral/Shell 1", "Environment/Coral/Brain Coral"), 90, inPatch, 0.5f, 2f, 0f, 75f, 30f, 0.05f, true, false);
            var green = LoadFolder("Environment/Seagrass").Where(p => p.name.StartsWith("Green")).ToArray();
            Scatter(parent, green, 150, inPatch, 1f, 2.5f, 0f, 70f, 25f, 0f, true, false);
            Scatter(parent, green, 120, anywhere, 1f, 2.5f, 0f, 70f, 25f, 0f, true, false);
            Scatter(parent, LoadMany("Environment/Kelp/Kelp 1", "Environment/Kelp/Short Seagrass"), 70, inPatch, 5f, 12f, 0f, 60f, 22f, 0f, false, false);
            Scatter(parent, LoadFolder("Environment/Rocks/Round Rocks").Where(p => p.name.StartsWith("Rock") || p.name.StartsWith("Large")).ToArray(),
                45, anywhere, 3f, 10f, 0f, 90f, 40f, 0.25f, false, true);

            var school = LoadPrefab("Animals/Fish School");
            if (school != null)
            {
                for (int i = 0; i < 6; i++)
                {
                    Vector2 xz = i == 0 ? new Vector2(10f, -228f) : patches[rng.Next(patches.Count)];
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(school, parent);
                    go.transform.position = OnGround(xz, 6f + (float)rng.NextDouble() * 5f);
                }
            }
        }

        static void DecorateTwilight(Transform env)
        {
            var parent = Group(env, "Twilight Zone");
            var area = new Rect(-340f, -150f, 680f, 280f);
            Scatter(parent, LoadFolder("Environment/Rocks/Sharp Rocks").Where(p => p.name.StartsWith("Rock")).ToArray(), 70, area, 3f, 14f, 40f, 200f, 45f, 0.25f, false, true);
            Scatter(parent, LoadFolder("Environment/Rocks/Round Rocks"), 30, area, 5f, 16f, 40f, 200f, 35f, 0.2f, false, true);
            Scatter(parent, LoadFolder("Environment/Kelp").Where(p => p.name.StartsWith("Deep")).ToArray(), 55, area, 8f, 18f, 40f, 170f, 25f, 0f, false, false);
            Scatter(parent, LoadFolder("Environment/Seagrass").Where(p => p.name.StartsWith("Red")).ToArray(), 90, area, 1f, 2.5f, 40f, 170f, 25f, 0f, true, false);
            Scatter(parent, LoadFolder("Environment/Coral/Soft Corals"), 30, area, 1f, 3f, 40f, 140f, 25f, 0.05f, true, false);
            Scatter(parent, LoadFolder("Environment/Debris"), 50, area, 0.4f, 2f, 40f, 220f, 30f, 0.1f, true, false);

            var school = LoadPrefab("Animals/Fish School");
            if (school != null)
            {
                for (int i = 0; i < 2; i++)
                {
                    Vector2 xz = RandomPointIn(new Rect(-200f, -120f, 400f, 150f));
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(school, parent);
                    go.transform.position = OnGround(xz, 10f);
                }
            }
        }

        static void DecorateMidnight(Transform env)
        {
            var parent = Group(env, "Midnight Zone");
            var area = new Rect(-340f, 110f, 680f, 280f);
            Scatter(parent, LoadFolder("Environment/Rocks/Sharp Rocks"), 55, area, 6f, 26f, 150f, 330f, 50f, 0.25f, false, true);
            Scatter(parent, LoadFolder("Environment/Rocks/Round Rocks"), 35, area, 4f, 14f, 150f, 330f, 40f, 0.2f, false, true);
            Scatter(parent, LoadFolder("Environment/Debris"), 40, area, 0.4f, 2.5f, 150f, 330f, 30f, 0.1f, true, false);
            Scatter(parent, LoadFolder("Environment/Kelp").Where(p => p.name.StartsWith("Deep")).ToArray(), 12, area, 10f, 20f, 150f, 330f, 25f, 0f, false, false);

            // 漂う発光クラゲ (環境演出、スキャン対象ではない)
            var mats = new Mats();
            for (int i = 0; i < 14; i++)
            {
                Vector2 xz = RandomPointIn(new Rect(-250f, 120f, 500f, 250f));
                float g = Ground(xz.x, xz.y);
                var pos = new Vector3(xz.x, Mathf.Min(-140f, g + 15f + (float)rng.NextDouble() * 40f), xz.y);
                CreateJellyfish(parent, pos, mats, i % 3 == 0 ? mats.jellyPink : mats.jellyBlue, false);
            }
        }

        static void DecorateWalls(Transform env)
        {
            var parent = Group(env, "Canyon Walls");
            var cliffs = LoadFolder("Environment/Rocks/Sharp Rocks").Where(p => p.name.Contains("Cliff")).ToArray();
            if (cliffs.Length == 0) return;
            float half = TerrainSize * 0.5f;
            for (int i = 0; i < 48; i++)
            {
                float t = (float)i / 48f;
                float perimeter = t * 4f;
                int side = (int)perimeter;
                float s = (perimeter - side) * 2f - 1f;
                float inset = half - 55f - (float)rng.NextDouble() * 20f;
                Vector2 xz = side switch
                {
                    0 => new Vector2(s * inset, -inset),
                    1 => new Vector2(inset, s * inset),
                    2 => new Vector2(-s * inset, inset),
                    _ => new Vector2(-inset, -s * inset),
                };
                var go = Place(cliffs[rng.Next(cliffs.Length)], parent, OnGround(xz), (float)rng.NextDouble() * 360f,
                    30f + (float)rng.NextDouble() * 30f, sink: 0.3f);
                EnsureCollider(go);
            }
        }

        static void Scatter(Transform parent, GameObject[] prefabs, int count, Rect area, float minSize, float maxSize,
            float minDepth, float maxDepth, float maxSlope, float sink, bool alignToGround, bool collider)
        {
            Scatter(parent, prefabs, count, () => RandomPointIn(area), minSize, maxSize, minDepth, maxDepth, maxSlope, sink, alignToGround, collider);
        }

        static void Scatter(Transform parent, GameObject[] prefabs, int count, System.Func<Vector2> sample, float minSize, float maxSize,
            float minDepth, float maxDepth, float maxSlope, float sink, bool alignToGround, bool collider)
        {
            if (prefabs == null || prefabs.Length == 0) return;
            int placed = 0;
            for (int tries = 0; placed < count && tries < count * 25; tries++)
            {
                Vector2 xz = sample();
                if (IsReserved(xz) || Mathf.Abs(xz.x) > 340f || Mathf.Abs(xz.y) > 340f) continue;
                float y = Ground(xz.x, xz.y);
                if (-y < minDepth || -y > maxDepth) continue;
                if (Steepness(xz.x, xz.y) > maxSlope) continue;

                float size = Mathf.Lerp(minSize, maxSize, Mathf.Pow((float)rng.NextDouble(), 1.6f));
                var go = Place(prefabs[rng.Next(prefabs.Length)], parent, new Vector3(xz.x, y, xz.y), (float)rng.NextDouble() * 360f,
                    size, sink: sink, up: alignToGround ? GroundNormal(xz.x, xz.y) : (Vector3?)null);
                if (collider) EnsureCollider(go);
                placed++;
            }
        }

        static bool IsReserved(Vector2 xz)
        {
            foreach (var (c, r) in keepClear)
                if ((xz - c).sqrMagnitude < r * r) return true;
            return false;
        }

        static Vector2 RandomPointIn(Rect r) =>
            new Vector2(r.xMin + (float)rng.NextDouble() * r.width, r.yMin + (float)rng.NextDouble() * r.height);

        // ------------------------------------------------------------------ base & discoveries

        static Transform CreateHomeBase(Mats mats)
        {
            var root = new GameObject("Home Base").transform;
            Vector3 ground = OnGround(BasePos);
            root.position = ground;

            var prefab = LoadPrefab("Bases/Reef Base 1") ?? LoadPrefab("Bases/Small Base");
            if (prefab != null)
            {
                var go = Place(prefab, root, ground, 40f, 30f, sink: 0.02f);
                EnsureCollider(go);
            }

            // 遠くからでも見える誘導灯
            var beacon = Prim(PrimitiveType.Cylinder, "Beacon", root, new Vector3(0f, 14f, 0f), Vector3.zero, new Vector3(0.35f, 14f, 0.35f), mats.beacon);
            beacon.transform.position = ground + new Vector3(0f, 14f, 0f);
            var lightGo = new GameObject("Beacon Light");
            lightGo.transform.SetParent(root, false);
            lightGo.transform.position = ground + new Vector3(0f, 26f, 0f);
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(0.35f, 1f, 0.55f);
            l.range = 40f;
            l.intensity = 6f;

            // 補給エリアの中心 (GameManager が距離判定に使う)
            var dock = new GameObject("Refill Point").transform;
            dock.SetParent(root, false);
            dock.position = ground + new Vector3(0f, 12f, 0f);
            return dock;
        }

        static void CreateDiscoveries(Transform parent, Mats mats)
        {
            // 1. ブレインコーラル
            var brain = LoadPrefab("Environment/Coral/Brain Coral");
            if (brain != null)
            {
                var go = Place(brain, parent, OnGround(BrainCoralPos), 0f, 4f, sink: 0.15f);
                AddTarget(go, "ブレインコーラル", "脳のようなしわを持つ硬いサンゴ。何百年もかけてゆっくり成長する。", 2.5f,
                    offset: Vector3.up * 1.5f);
            }

            // 2. 熱帯魚の群れ
            var school = LoadPrefab("Animals/Fish School");
            if (school != null)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(school, parent);
                go.transform.position = OnGround(new Vector2(-70f, -175f), 9f);
                var t = AddTarget(go, "熱帯魚の群れ", "色とりどりの小魚が群れで泳ぐ。群れることで外敵から身を守っている。", 7f);
                var center = go.transform.Find("Target");
                if (center != null) t.center = center;
            }

            // 3. ジャイアントケルプの森
            {
                var forest = new GameObject("Kelp Forest").transform;
                forest.SetParent(parent, false);
                forest.position = OnGround(KelpForestPos);
                var kelps = LoadMany("Environment/Kelp/Kelp 1", "Environment/Kelp/Deep Kelp 1", "Environment/Kelp/Deep Kelp 2");
                for (int i = 0; i < 22; i++)
                {
                    Vector2 xz = KelpForestPos + Random2(13f);
                    Place(kelps[rng.Next(kelps.Length)], forest, OnGround(xz), (float)rng.NextDouble() * 360f, 12f + (float)rng.NextDouble() * 10f, sink: 0f);
                }
                var marker = Marker(forest, "Scan Point", forest.position + Vector3.up * 8f);
                AddTarget(marker, "ジャイアントケルプの森", "海中に森を作る巨大な海藻。1日に50cm以上伸びることもある。", 12f);
            }

            // 4. シュモクザメ
            var hammer = LoadPrefab("Animals/Hammerhead Shark");
            if (hammer != null)
            {
                var pos = OnGround(new Vector2(45f, -45f), 16f);
                var go = CreateSwimmer(parent, hammer, pos, 4f, 24f, 3.2f);
                AddTarget(go, "シュモクザメ", "T字型の頭で、獲物が出す微弱な電気を感じ取る。", 3f);
            }

            // 5-6. 沈没船と宝箱
            {
                var wreck = new GameObject("Shipwreck").transform;
                wreck.SetParent(parent, false);
                wreck.position = OnGround(WreckPos);
                string[] big = { "Ship Piece 1", "Ship Piece 2", "Ship Piece 3", "Ship Piece 4", "Ship Bones 1", "Ship Bones 2", "Ship Bones 3" };
                string[] small = { "Ship Bones 4", "Ship Bones 5", "Mast Wreck 1", "Mast Wreck 2", "Mast Wreck 3", "Mast Wreck 4", "Mast", "Mast Part 1" };
                for (int i = 0; i < big.Length; i++)
                {
                    var p = LoadPrefab("Shipwrecks/Pieces/" + big[i]);
                    if (p == null) continue;
                    float a = i / (float)big.Length * Mathf.PI * 2f;
                    Vector2 xz = WreckPos + new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.5f) * (6f + i * 1.5f);
                    EnsureCollider(Place(p, wreck, OnGround(xz), -30f + i * 20f, 10f + (float)rng.NextDouble() * 8f, sink: 0.15f));
                }
                foreach (var name in small)
                {
                    var p = LoadPrefab("Shipwrecks/Pieces/" + name);
                    if (p == null) continue;
                    Vector2 xz = WreckPos + Random2(24f);
                    Place(p, wreck, OnGround(xz), (float)rng.NextDouble() * 360f, 5f + (float)rng.NextDouble() * 7f, sink: 0.1f,
                        up: Quaternion.Euler((float)rng.NextDouble() * 40f - 20f, 0f, (float)rng.NextDouble() * 40f - 20f) * Vector3.up);
                }
                var marker = Marker(wreck, "Scan Point", wreck.position + Vector3.up * 5f);
                AddTarget(marker, "沈没した帆船", "数百年前に沈んだ木造の帆船。船体は魚たちのすみかになっている。", 14f);

                var trunk = LoadPrefab("Shipwrecks/Trunk");
                Vector2 chestXZ = WreckPos + new Vector2(20f, 12f);
                if (trunk != null)
                {
                    var chest = Place(trunk, parent, OnGround(chestXZ), 200f, 1.6f, sink: 0.1f);
                    chest.name = "Treasure Chest";
                    AddTarget(chest, "古い宝箱", "沈没船の積み荷だろうか。中には金貨がぎっしり詰まっている。", 1.5f, offset: Vector3.up * 0.6f);
                    var glow = new GameObject("Glint").AddComponent<Light>();
                    glow.transform.SetParent(chest.transform, false);
                    glow.transform.position = chest.transform.position + Vector3.up * 1.5f;
                    glow.type = LightType.Point;
                    glow.color = new Color(1f, 0.8f, 0.3f);
                    glow.range = 8f;
                    glow.intensity = 3f;
                }
                var coin = LoadPrefab("Shipwrecks/Coin");
                var jewel = LoadPrefab("Shipwrecks/Jewel");
                for (int i = 0; i < 14; i++)
                {
                    var p = i % 5 == 0 ? jewel : coin;
                    if (p == null) continue;
                    Vector2 xz = chestXZ + Random2(3f);
                    Place(p, parent, OnGround(xz), (float)rng.NextDouble() * 360f, p == jewel ? 0.35f : 0.25f, sink: 0f,
                        up: Random.onUnitSphere + Vector3.up * 2f);
                }
            }

            // 7. 沈没した潜水艦
            var bigSub = LoadPrefab("Submarines/Large Submarine");
            if (bigSub != null)
            {
                var go = Place(bigSub, parent, OnGround(SunkenSubPos), 115f, 30f, sink: 0.22f,
                    up: Quaternion.Euler(0f, 0f, 18f) * Vector3.up);
                go.name = "Sunken Submarine";
                EnsureCollider(go);
                AddTarget(go, "沈没した潜水艦", "消息を絶った旧式の潜水艦。船体には深い傷跡が残っている…。", 13f, offset: Vector3.up * 3f);
            }

            // 8. ホホジロザメ
            var white = LoadPrefab("Animals/Great White Shark");
            if (white != null)
            {
                var pos = OnGround(new Vector2(-40f, 175f), 30f);
                var go = CreateSwimmer(parent, white, pos, 6f, 32f, 4f);
                AddTarget(go, "ホホジロザメ", "海の頂点捕食者。鋭い嗅覚で、遠く離れた血の匂いも嗅ぎ分ける。", 4f);
            }

            // 9. 発光クラゲの群れ
            {
                var swarm = new GameObject("Jellyfish Swarm").transform;
                swarm.SetParent(parent, false);
                Vector2 xz = new Vector2(70f, 235f);
                swarm.position = new Vector3(xz.x, Mathf.Max(Ground(xz.x, xz.y) + 28f, -250f), xz.y);
                for (int i = 0; i < 8; i++)
                {
                    Vector3 p = swarm.position + new Vector3((float)rng.NextDouble() * 16f - 8f, (float)rng.NextDouble() * 10f - 5f, (float)rng.NextDouble() * 16f - 8f);
                    CreateJellyfish(swarm, p, mats, i % 2 == 0 ? mats.jellyBlue : mats.jellyPink, i < 5);
                }
                AddTarget(swarm.gameObject, "発光クラゲの群れ", "光の届かない深海で、青白い光を放ちながら漂うクラゲたち。", 10f);
            }

            // 10. 海底神殿
            {
                var templeRoot = new GameObject("Deep Temple").transform;
                templeRoot.SetParent(parent, false);
                templeRoot.position = OnGround(TemplePos);
                var temple = LoadPrefab("Underwater Temple/Temple");
                if (temple != null) EnsureCollider(Place(temple, templeRoot, templeRoot.position, 180f, 42f, sink: 0.05f));

                string[] ruins = { "Tall Column", "Short Column", "Arch 1", "Arch 2", "Arch Small", "Half Cube 1", "Half Cube 2", "Wall", "Stairs 1" };
                for (int i = 0; i < 16; i++)
                {
                    var p = LoadPrefab("Underwater Temple/" + ruins[i % ruins.Length]);
                    if (p == null) continue;
                    float a = i / 16f * Mathf.PI * 2f;
                    Vector2 xz = TemplePos + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (30f + (float)rng.NextDouble() * 8f);
                    bool fallen = i % 4 == 1;
                    var go = Place(p, templeRoot, OnGround(xz), a * Mathf.Rad2Deg, 6f + (float)rng.NextDouble() * 6f, sink: 0.1f,
                        up: fallen ? Quaternion.Euler(75f, 0f, 0f) * Vector3.up : (Vector3?)null);
                    EnsureCollider(go);
                }
                foreach (var offset in new[] { new Vector3(-8f, 6f, 0f), new Vector3(8f, 6f, 0f), new Vector3(0f, 14f, 0f) })
                {
                    var lg = new GameObject("Temple Glow").AddComponent<Light>();
                    lg.transform.SetParent(templeRoot, false);
                    lg.transform.position = templeRoot.position + offset;
                    lg.type = LightType.Point;
                    lg.color = new Color(0.3f, 0.8f, 1f);
                    lg.range = 40f;
                    lg.intensity = 8f;
                }
                var marker = Marker(templeRoot, "Scan Point", templeRoot.position + Vector3.up * 10f);
                AddTarget(marker, "海底神殿", "誰が何のために築いたのか…。深海の底で静かに眠る古代の神殿。", 20f);
            }

            // 11. 深海の巨影
            {
                var pos = OnGround(TemplePos, 38f);
                var lev = CreateLeviathan(parent, mats, pos);
                AddTarget(lev, "深海の巨影", "全長20mを超える未知の巨大生物。神殿を守るように周回している…。", 10f);
            }
        }

        static ScanTarget AddTarget(GameObject go, string name, string description, float radius, Vector3 offset = default)
        {
            var t = go.AddComponent<ScanTarget>();
            t.displayName = name;
            t.description = description;
            t.radius = radius;
            if (offset != Vector3.zero)
            {
                var c = Marker(go.transform, "Scan Center", go.transform.position + offset);
                t.center = c.transform;
            }
            return t;
        }

        static GameObject Marker(Transform parent, string name, Vector3 position)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            return go;
        }

        static Vector2 Random2(float radius)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            float r = Mathf.Sqrt((float)rng.NextDouble()) * radius;
            return new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
        }

        // ------------------------------------------------------------------ creatures

        static GameObject CreateSwimmer(Transform parent, GameObject prefab, Vector3 center, float length, float radius, float speed)
        {
            var root = new GameObject(prefab.name);
            root.transform.SetParent(parent, false);
            root.transform.position = center;
            Place(prefab, root.transform, center, 0f, length, ground: false);
            var s = root.AddComponent<Swimmer>();
            s.radius = radius;
            s.speed = speed;
            s.verticalAmplitude = 3f;
            return root;
        }

        static GameObject CreateJellyfish(Transform parent, Vector3 pos, Mats mats, Material mat, bool withLight)
        {
            var root = new GameObject("Jellyfish");
            root.transform.SetParent(parent, false);
            root.transform.position = pos;
            float size = 0.8f + (float)rng.NextDouble() * 0.9f;
            root.transform.localScale = Vector3.one * size;

            var bell = Prim(PrimitiveType.Sphere, "Bell", root.transform, Vector3.zero, Vector3.zero, new Vector3(1.2f, 0.8f, 1.2f), mat);
            Prim(PrimitiveType.Sphere, "Core", bell.transform, new Vector3(0f, -0.05f, 0f), Vector3.zero, Vector3.one * 0.55f, mats.jellyCore);
            for (int i = 0; i < 6; i++)
            {
                float a = i / 6f * Mathf.PI * 2f;
                Prim(PrimitiveType.Cylinder, "Tentacle", root.transform, new Vector3(Mathf.Cos(a) * 0.35f, -1.2f, Mathf.Sin(a) * 0.35f),
                    new Vector3(Mathf.Sin(a) * 6f, 0f, Mathf.Cos(a) * 6f), new Vector3(0.05f, 0.9f + (i % 3) * 0.25f, 0.05f), mat);
            }

            var jelly = root.AddComponent<Jellyfish>();
            jelly.bell = bell.transform;
            jelly.driftRadius = 2f + (float)rng.NextDouble() * 3f;
            if (withLight)
            {
                var l = new GameObject("Glow").AddComponent<Light>();
                l.transform.SetParent(root.transform, false);
                l.type = LightType.Point;
                Color c = mat.GetColor("_BaseColor");
                l.color = new Color(c.r, c.g, c.b, 1f);
                l.range = 9f;
                l.intensity = 2.5f;
                jelly.glow = l;
            }
            return root;
        }

        /// <summary>
        /// コース沿いを泳ぐ生き物たち。スキャンすると点数になる。発見数とは別に数える。
        /// 乗客の目の高さに、コースの左右へ振り分けて置く。深さによって出てくる生き物が変わる。
        /// </summary>
        static void CreateSeaLife(Transform parent, Mats mats)
        {
            var root = Group(parent, "Sea Life");
            var fish = LoadFolder("Animals/Tropical Fish");
            var school = LoadPrefab("Animals/Fish School");
            var sharks = LoadMany("Animals/Hammerhead Shark", "Animals/Great White Shark");
            if (fish.Length == 0) return;

            Physics.SyncTransforms();
            var course = RideDirector.Course;
            int side = 1;
            float d = 30f; // 出発直後はあいさつの間なので少し空ける
            for (int i = 0; i + 1 < course.Length; i++)
            {
                var (a, b) = (course[i], course[i + 1]);
                float length = Vector2.Distance(a.xz, b.xz);
                Vector2 along = (b.xz - a.xz) / length;
                Vector2 across = new Vector2(along.y, -along.x);
                for (; d < length; side = -side)
                {
                    float u = d / length;
                    // 速く通り過ぎる区間はスキャンしにくいので、まばらにする
                    d += Mathf.Lerp(24f, 60f, Mathf.InverseLerp(4f, 12f, Mathf.Lerp(a.speed, b.speed, u))) * Range(0.8f, 1.2f);

                    Vector2 trackXZ = Vector2.Lerp(a.xz, b.xz, u);
                    float trackY = Ground(trackXZ.x, trackXZ.y) + Mathf.Lerp(a.height, b.height, u);
                    float orbit = Range(4f, 9f);
                    Vector2 xz = trackXZ + across * side * (orbit + Range(5f, 14f));
                    float y = Mathf.Min(Mathf.Max(trackY + Range(-3f, 4f), Ground(xz.x, xz.y) + 4f), -5f);
                    var pos = new Vector3(xz.x, y, xz.y);
                    // 岩や建物の中に埋もれる場所は避ける
                    if (Physics.CheckSphere(pos, 3f, ~0, QueryTriggerInteraction.Ignore)) continue;

                    float depth = -y;
                    float roll = Range(0f, 1f);
                    var prefab = fish[rng.Next(fish.Length)];
                    if (depth < 75f)
                    {
                        if (roll < 0.6f) AddCreature(CreateFish(root, prefab, pos, Range(0.9f, 1.5f), orbit), "熱帯魚", "サンゴ礁をすみかにする、あざやかな色の魚。", 1.5f);
                        else if (roll < 0.85f) CreateSchool(root, school, fish, pos, "小魚の群れ", "小さな魚たちが、ひとつの生き物のようにまとまって泳ぐ。");
                        else AddCreature(CreateFish(root, prefab, pos, Range(2.2f, 3f), orbit), "大きな熱帯魚", "サンゴ礁の主。体長は 2m を超える。", 2.5f);
                    }
                    else if (depth < 170f)
                    {
                        if (roll < 0.4f) AddCreature(CreateFish(root, prefab, pos, Range(1.2f, 2f), orbit), "回遊魚", "薄暗い海を、えさを求めて泳ぎ回る魚。", 2f);
                        else if (roll < 0.6f) CreateSchool(root, school, fish, pos, "回遊魚の群れ", "うす暗い海を、群れで移動していく魚たち。");
                        else if (roll < 0.8f && sharks.Length > 0) AddCreature(CreateSwimmer(root, sharks[rng.Next(sharks.Length)], pos, 2.4f, orbit + 3f, 2.6f), "子どものサメ", "まだ体長 2m ほどの若いサメ。好奇心が強い。", 2.5f);
                        else AddCreature(CreateJellyfish(root, pos, mats, mats.jellyPink, false), "クラゲ", "海流にのって、ふわふわと漂っている。", 2f);
                    }
                    else
                    {
                        if (roll < 0.5f)
                        {
                            // 暗闇でも見つけられるよう、体のそばに小さな明かりをともす
                            var go = CreateFish(root, prefab, pos, Range(1.2f, 2f), orbit);
                            var l = new GameObject("Glow").AddComponent<Light>();
                            l.transform.SetParent(go.transform, false);
                            l.type = LightType.Point;
                            l.color = Color.HSVToRGB(Range(0.4f, 0.6f), 0.7f, 1f);
                            l.range = 6f;
                            l.intensity = 2.5f;
                            AddCreature(go, "深海魚", "光のとどかない海で、自分の光をたよりに暮らす魚。", 2f);
                        }
                        else if (roll < 0.8f || sharks.Length == 0) AddCreature(CreateJellyfish(root, pos, mats, mats.jellyBlue, true), "発光クラゲ", "暗闇の中で、青白い光を放ちながら漂う。", 2f);
                        else AddCreature(CreateSwimmer(root, sharks[rng.Next(sharks.Length)], pos, 2.4f, orbit + 3f, 2.6f), "深海の子ザメ", "深い海までもぐってきた若いサメ。", 2.5f);
                    }
                }
                d -= length;
            }
        }

        static float Range(float min, float max) => Mathf.Lerp(min, max, (float)rng.NextDouble());

        /// <summary>1 匹で泳ぐ魚。群れ用の制御は使わず、Swimmer で小さく周回させる。</summary>
        static GameObject CreateFish(Transform parent, GameObject prefab, Vector3 center, float length, float orbit)
        {
            var go = CreateSwimmer(parent, prefab, center, length, orbit, Range(1.5f, 2.8f));
            foreach (var f in go.GetComponentsInChildren<DistantLands.Fish>()) f.enabled = false;
            var s = go.GetComponent<Swimmer>();
            s.verticalAmplitude = 1f;
            s.ellipse = Range(0.5f, 1f);
            s.clockwise = rng.Next(2) == 0;
            return go;
        }

        static void CreateSchool(Transform parent, GameObject school, GameObject[] fish, Vector3 pos, string name, string description)
        {
            if (school == null) return;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(school, parent);
            go.transform.position = pos;
            var flock = go.GetComponent<DistantLands.GlobalFlock>();
            if (flock != null)
            {
                flock.fishPrefabs = Enumerable.Range(0, 3).Select(_ => fish[rng.Next(fish.Length)]).ToArray();
                flock.numFish = 7;
                flock.wanderSize = 4f;
            }
            var t = AddCreature(go, name, description, 4f);
            var center = go.transform.Find("Target");
            if (center != null) t.center = center;
        }

        static ScanTarget AddCreature(GameObject go, string name, string description, float radius)
        {
            var t = AddTarget(go, name, description, radius);
            t.bonus = true;
            t.scanTime = 1.2f;
            return t;
        }

        /// <summary>正面から襲ってくる巨大ザメ (普段は非表示で、SharkAttack が出現させる)。</summary>
        static SharkAttack CreateGiantShark(GameManager game, Transform viewer)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(GiantSharkPrefab);
            if (prefab == null)
            {
                Debug.LogWarning("[DeepSea] Prefab not found: " + GiantSharkPrefab);
                return null;
            }

            var root = new GameObject("Giant Shark");
            root.transform.position = game.sub.transform.position + new Vector3(0f, 0f, 80f);
            var model = Place(prefab, root.transform, root.transform.position, 0f, GiantSharkLength, ground: false);
            AlignForward(model, root.transform, "Bone012", "Bone021");

            var animator = model.GetComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var urpMat = ConvertToUrpLit(AssetDatabase.LoadAssetAtPath<Material>(GiantSharkMaterial), "Giant Shark");
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                // 目の前まで迫るので、骨の動きで境界がずれてもカリングで消えないようにする
                smr.updateWhenOffscreen = true;
                if (urpMat != null) smr.sharedMaterial = urpMat;
            }

            var glow = new GameObject("Glow").AddComponent<Light>();
            glow.transform.SetParent(root.transform, false);
            glow.transform.localPosition = new Vector3(0f, 3f, GiantSharkLength * 0.35f);
            glow.type = LightType.Point;
            glow.color = new Color(0.55f, 0.75f, 0.85f);
            glow.range = 16f;
            glow.intensity = 1.5f;

            var attack = root.AddComponent<SharkAttack>();
            attack.game = game;
            attack.sub = game.sub;
            attack.viewer = viewer;
            attack.animator = animator;
            attack.glow = glow;
            attack.bodyLength = GiantSharkLength;
            return attack;
        }

        /// <summary>
        /// ビルトイン Standard シェーダーのマテリアル (URP ではピンク表示になる) を元に、
        /// 同じテクスチャを使う URP/Lit マテリアルを DeepSea/Materials に作る。元のアセットは変更しない。
        /// </summary>
        static Material ConvertToUrpLit(Material source, string name)
        {
            if (source == null)
            {
                Debug.LogWarning("[DeepSea] Material not found: " + name);
                return null;
            }
            string path = $"{Root}/Materials/{name}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            else m.shader = shader;

            m.SetTexture("_BaseMap", source.GetTexture("_MainTex"));
            m.SetColor("_BaseColor", source.GetColor("_Color"));
            m.SetFloat("_Metallic", source.GetFloat("_Metallic"));
            m.SetFloat("_Smoothness", source.GetFloat("_Glossiness"));

            var normal = source.GetTexture("_BumpMap");
            m.SetTexture("_BumpMap", normal);
            m.SetFloat("_BumpScale", source.GetFloat("_BumpScale"));
            if (normal != null) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");

            var occlusion = source.GetTexture("_OcclusionMap");
            m.SetTexture("_OcclusionMap", occlusion);
            m.SetFloat("_OcclusionStrength", source.GetFloat("_OcclusionStrength"));
            if (occlusion != null) m.EnableKeyword("_OCCLUSIONMAP"); else m.DisableKeyword("_OCCLUSIONMAP");

            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>頭と尾の骨の位置からモデルの向きを求め、頭が root の +Z を向くよう水平に回して中心をそろえる。</summary>
        static void AlignForward(GameObject model, Transform root, string headBone, string tailBone)
        {
            var bones = model.GetComponentsInChildren<Transform>();
            var head = bones.FirstOrDefault(b => b.name == headBone);
            var tail = bones.FirstOrDefault(b => b.name == tailBone);
            if (head == null || tail == null)
            {
                Debug.LogWarning($"[DeepSea] {model.name}: 骨 {headBone}/{tailBone} が見つからないため向きを補正できません");
                return;
            }
            Vector3 forward = head.position - tail.position;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-6f) return;
            float yaw = Vector3.SignedAngle(forward, root.forward, Vector3.up);
            model.transform.rotation = Quaternion.AngleAxis(yaw, Vector3.up) * model.transform.rotation;
            if (TryGetBounds(model, out Bounds b)) model.transform.position += root.position - b.center;
        }

        static GameObject CreateLeviathan(Transform parent, Mats mats, Vector3 center)
        {
            var root = new GameObject("Leviathan");
            root.transform.SetParent(parent, false);
            root.transform.position = center;
            var body = new GameObject("Body").transform;
            body.SetParent(root.transform, false);

            Prim(PrimitiveType.Capsule, "Torso", body, new Vector3(0f, 0f, 0f), new Vector3(90f, 0f, 0f), new Vector3(4.2f, 10f, 4.8f), mats.leviathan);
            Prim(PrimitiveType.Sphere, "Head", body, new Vector3(0f, 0.3f, 9.5f), Vector3.zero, new Vector3(4.6f, 3.8f, 6.5f), mats.leviathan);
            Prim(PrimitiveType.Sphere, "Jaw", body, new Vector3(0f, -1.1f, 10.5f), new Vector3(8f, 0f, 0f), new Vector3(3.8f, 1.6f, 5.4f), mats.leviathan);
            Prim(PrimitiveType.Capsule, "Tail", body, new Vector3(0f, 0.3f, -12.5f), new Vector3(88f, 0f, 0f), new Vector3(2.6f, 6f, 2.4f), mats.leviathan);
            Prim(PrimitiveType.Cube, "Tail Fin", body, new Vector3(0f, 0.5f, -18f), new Vector3(0f, 0f, 0f), new Vector3(9f, 0.35f, 3.2f), mats.leviathan);
            Prim(PrimitiveType.Cube, "Fin L", body, new Vector3(-3.8f, -0.8f, 3f), new Vector3(0f, -20f, 18f), new Vector3(6.5f, 0.3f, 3f), mats.leviathan);
            Prim(PrimitiveType.Cube, "Fin R", body, new Vector3(3.8f, -0.8f, 3f), new Vector3(0f, 20f, -18f), new Vector3(6.5f, 0.3f, 3f), mats.leviathan);
            Prim(PrimitiveType.Cube, "Dorsal", body, new Vector3(0f, 2.8f, 0f), new Vector3(-25f, 0f, 0f), new Vector3(0.3f, 3f, 4.5f), mats.leviathan);
            Prim(PrimitiveType.Sphere, "Eye L", body, new Vector3(-1.9f, 0.9f, 11.2f), Vector3.zero, Vector3.one * 0.55f, mats.leviathanEye);
            Prim(PrimitiveType.Sphere, "Eye R", body, new Vector3(1.9f, 0.9f, 11.2f), Vector3.zero, Vector3.one * 0.55f, mats.leviathanEye);
            for (int i = 0; i < 12; i++)
            {
                float z = 7f - i * 1.6f;
                float side = i % 2 == 0 ? 1f : -1f;
                Prim(PrimitiveType.Sphere, "Spot", body, new Vector3(side * 2.15f, -0.4f, z), Vector3.zero, Vector3.one * 0.35f, mats.leviathanSpots);
            }
            var l = new GameObject("Glow").AddComponent<Light>();
            l.transform.SetParent(root.transform, false);
            l.transform.localPosition = new Vector3(0f, -4f, 4f);
            l.type = LightType.Point;
            l.color = new Color(0.2f, 0.9f, 1f);
            l.range = 25f;
            l.intensity = 4f;

            var s = root.AddComponent<Swimmer>();
            s.radius = 58f;
            s.speed = 5f;
            s.verticalAmplitude = 6f;
            s.ellipse = 0.8f;
            s.clockwise = true;
            return root;
        }

        // ------------------------------------------------------------------ submarine

        static GameObject CreateSubmarine(Mats mats, out Camera cam)
        {
            var root = new GameObject("Submarine");
            root.transform.SetPositionAndRotation(OnGround(SpawnXZ, 11f), Quaternion.identity);

            var body = root.AddComponent<Rigidbody>();
            body.mass = 3000f;
            var col = root.AddComponent<SphereCollider>();
            col.radius = 1.5f;
            col.center = new Vector3(0f, -0.5f, 0f);

            var input = root.AddComponent<SubInput>();
            var controller = root.AddComponent<SubmarineController>();
            controller.input = input;

            // ---- 操縦席 (目の位置 = ルート原点)
            var cockpit = new GameObject("Cockpit").transform;
            cockpit.SetParent(root.transform, false);

            var hullMesh = SaveMesh(LatheMesh("SubHull", new[]
            {
                new Vector2(0f, -1.3f), new Vector2(0.55f, -1.27f), new Vector2(0.95f, -1.15f), new Vector2(1.22f, -0.92f),
                new Vector2(1.34f, -0.68f), new Vector2(1.34f, -0.5f), new Vector2(1.28f, -0.42f),
            }, 40, true));
            MeshObject("Hull", cockpit, hullMesh, mats.hull);

            var domeProfile = new List<Vector2>();
            for (int i = 0; i <= 12; i++)
            {
                float e = i / 12f * 90f * Mathf.Deg2Rad;
                domeProfile.Add(new Vector2(Mathf.Cos(e) * 1.27f, -0.44f + Mathf.Sin(e) * 1.27f));
            }
            var domeMesh = SaveMesh(LatheMesh("SubDome", domeProfile.ToArray(), 40, false, inward: true));
            MeshObject("Glass Dome", cockpit, domeMesh, mats.glass);

            // 縁のリングと骨組み
            Ring(cockpit, "Rim", new Vector3(0f, -0.44f, 0f), 1.3f, 32, 0.09f, mats.trim);
            Vector3 domeCenter = new Vector3(0f, -0.44f, 0f);
            foreach (float az in new[] { 45f, 135f, 225f, 315f })
            {
                Vector3 dir = Quaternion.Euler(0f, az, 0f) * Vector3.forward;
                var pts = new List<Vector3>();
                for (int i = 0; i <= 10; i++)
                {
                    float e = i / 10f * 90f * Mathf.Deg2Rad;
                    pts.Add(domeCenter + (dir * Mathf.Cos(e) + Vector3.up * Mathf.Sin(e)) * 1.29f);
                }
                Polyline(cockpit, "Rib", pts, 0.045f, mats.metal);
            }
            Prim(PrimitiveType.Cylinder, "Hatch", cockpit, domeCenter + Vector3.up * 1.28f, Vector3.zero, new Vector3(0.45f, 0.03f, 0.45f), mats.metal);

            Prim(PrimitiveType.Cylinder, "Floor", cockpit, new Vector3(0f, -1.05f, 0f), Vector3.zero, new Vector3(1.9f, 0.02f, 1.9f), mats.dark);
            Prim(PrimitiveType.Cube, "Seat", cockpit, new Vector3(0f, -0.68f, -0.2f), Vector3.zero, new Vector3(0.55f, 0.12f, 0.5f), mats.seat);
            Prim(PrimitiveType.Cube, "Seat Back", cockpit, new Vector3(0f, -0.28f, -0.5f), new Vector3(-8f, 0f, 0f), new Vector3(0.55f, 0.75f, 0.1f), mats.seat);
            Prim(PrimitiveType.Cube, "Console", cockpit, new Vector3(0f, -0.74f, 0.68f), Vector3.zero, new Vector3(1.3f, 0.5f, 0.55f), mats.dark);
            foreach (float side in new[] { -1f, 1f })
            {
                Prim(PrimitiveType.Cube, "Side Console", cockpit, new Vector3(side * 0.78f, -0.78f, 0.15f), new Vector3(0f, side * -12f, 0f), new Vector3(0.32f, 0.45f, 0.95f), mats.dark);
                Prim(PrimitiveType.Cube, "Glow Strip", cockpit, new Vector3(side * 0.62f, -0.55f, 0.15f), new Vector3(0f, side * -12f, 0f), new Vector3(0.015f, 0.015f, 0.85f), mats.glow);
                for (int i = 0; i < 4; i++)
                {
                    var btnMat = i % 2 == 0 ? mats.buttonGreen : mats.buttonRed;
                    Prim(PrimitiveType.Cube, "Button", cockpit, new Vector3(side * 0.78f, -0.55f, -0.15f + i * 0.14f), new Vector3(0f, side * -12f, 0f), new Vector3(0.06f, 0.02f, 0.06f), btnMat);
                }
            }

            // HUD の置き場所
            Vector3 dashPos = new Vector3(0f, -0.3f, 0.6f);
            var dashAnchor = Marker(cockpit, "Dashboard Anchor", root.transform.TransformPoint(dashPos)).transform;
            dashAnchor.localRotation = Quaternion.LookRotation(dashPos.normalized);
            var bezel = Prim(PrimitiveType.Cube, "Screen Bezel", dashAnchor, new Vector3(0f, 0f, 0.015f), Vector3.zero, new Vector3(0.86f, 0.4f, 0.02f), mats.dark);
            bezel.transform.localPosition = new Vector3(0f, 0f, 0.015f);
            Vector3 msgPos = new Vector3(0f, -0.1f, 0.95f);
            var msgAnchor = Marker(cockpit, "Message Anchor", root.transform.TransformPoint(msgPos)).transform;
            msgAnchor.localRotation = Quaternion.LookRotation(msgPos.normalized);
            var viewAnchor = Marker(cockpit, "View Panel Anchor", root.transform.TransformPoint(new Vector3(0f, 0.05f, 0.85f))).transform;

            // 外装: 推進器とライト
            foreach (float side in new[] { -1f, 1f })
            {
                Prim(PrimitiveType.Capsule, "Thruster", cockpit, new Vector3(side * 1.55f, -0.95f, -0.2f), new Vector3(90f, 0f, 0f), new Vector3(0.42f, 0.9f, 0.42f), mats.trim);
                Prim(PrimitiveType.Cylinder, "Propeller Ring", cockpit, new Vector3(side * 1.55f, -0.95f, -1.15f), new Vector3(90f, 0f, 0f), new Vector3(0.55f, 0.04f, 0.55f), mats.metal);
                Prim(PrimitiveType.Cylinder, "Lamp Housing", cockpit, new Vector3(side * 0.8f, -1.0f, 1.12f), new Vector3(90f, 0f, 0f), new Vector3(0.24f, 0.1f, 0.24f), mats.metal);
                Prim(PrimitiveType.Cylinder, "Lamp Lens", cockpit, new Vector3(side * 0.8f, -1.0f, 1.22f), new Vector3(90f, 0f, 0f), new Vector3(0.2f, 0.01f, 0.2f), mats.lamp);
            }

            var headlights = new List<Light>();
            foreach (float side in new[] { -1f, 1f })
            {
                var lg = new GameObject("Headlight");
                lg.transform.SetParent(root.transform, false);
                lg.transform.localPosition = new Vector3(side * 0.8f, -1.0f, 1.3f);
                lg.transform.localRotation = Quaternion.Euler(6f, side * 4f, 0f);
                var l = lg.AddComponent<Light>();
                l.type = LightType.Spot;
                l.color = new Color(0.9f, 0.97f, 1f);
                l.range = 75f;
                l.spotAngle = 60f;
                l.innerSpotAngle = 25f;
                l.intensity = 180f;
                l.shadows = LightShadows.None;
                headlights.Add(l);
            }
            controller.headlights = headlights.ToArray();

            var interior = new GameObject("Cabin Light").AddComponent<Light>();
            interior.transform.SetParent(root.transform, false);
            interior.transform.localPosition = new Vector3(0f, 0.35f, 0.1f);
            interior.type = LightType.Point;
            interior.color = new Color(1f, 0.8f, 0.6f);
            interior.range = 2.2f;
            interior.intensity = 0.5f;

            // マリンスノー
            var particles = LoadPrefab("Particles/Ambient Particles");
            if (particles != null)
            {
                var p = (GameObject)PrefabUtility.InstantiatePrefab(particles, root.transform);
                p.transform.localPosition = new Vector3(0f, 0f, 6f);
                foreach (var ps in p.GetComponentsInChildren<ParticleSystem>())
                {
                    var main = ps.main;
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                }
            }

            // ---- VR リグ
            var rigGo = new GameObject("VR Rig");
            rigGo.transform.SetParent(root.transform, false);
            var offset = new GameObject("Camera Offset").transform;
            offset.SetParent(rigGo.transform, false);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(offset, false);
            cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 450f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = RenderSettings.fogColor;
            cam.fieldOfView = 70f;
            camGo.AddComponent<AudioListener>();
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;

            var left = CreateHand("Left Hand", offset, mats, false);
            var right = CreateHand("Right Hand", offset, mats, true);
            left.gameObject.SetActive(false);   // VR 接続時に VRRig が表示する
            right.gameObject.SetActive(false);

            var rig = rigGo.AddComponent<VRRig>();
            rig.cameraOffset = offset;
            rig.headCamera = cam;
            rig.leftHand = left;
            rig.rightHand = right;
            rig.input = input;

            // ---- ゲームシステム (操縦席に付属)
            var sfx = root.AddComponent<SubAudio>();
            sfx.sub = controller;

            var reticle = Prim(PrimitiveType.Sphere, "Reticle", root.transform, new Vector3(0f, 0f, 3f), Vector3.zero, Vector3.one * 0.035f, mats.reticle);
            var scanner = root.AddComponent<Scanner>();
            scanner.rig = rig;
            scanner.input = input;
            scanner.sfx = sfx;
            scanner.beamMaterial = mats.beam;
            scanner.reticle = reticle.transform;
            scanner.reticleRenderer = reticle.GetComponent<Renderer>();

            var sonar = root.AddComponent<Sonar>();
            sonar.input = input;
            sonar.sfx = sfx;
            sonar.viewer = cam.transform;

            var hud = root.AddComponent<CockpitHUD>();
            hud.sub = controller;
            hud.scanner = scanner;
            hud.sonar = sonar;
            hud.dashboardAnchor = dashAnchor;
            hud.messageAnchor = msgAnchor;
            hud.viewAnchor = viewAnchor;

            return root;
        }

        static Transform CreateHand(string name, Transform parent, Mats mats, bool right)
        {
            var hand = new GameObject(name).transform;
            hand.SetParent(parent, false);
            Prim(PrimitiveType.Capsule, "Grip", hand, new Vector3(0f, -0.02f, -0.03f), new Vector3(60f, 0f, 0f), new Vector3(0.035f, 0.05f, 0.035f), mats.dark);
            Prim(PrimitiveType.Cylinder, "Ring", hand, new Vector3(0f, 0.01f, 0.02f), new Vector3(20f, 0f, 0f), new Vector3(0.07f, 0.004f, 0.07f), right ? mats.glow : mats.trim);
            if (right)
                Prim(PrimitiveType.Sphere, "Emitter", hand, new Vector3(0f, 0.005f, 0.045f), Vector3.zero, Vector3.one * 0.015f, mats.lamp);
            return hand;
        }

        // ------------------------------------------------------------------ mesh helpers

        /// <summary>profile (x = 半径, y = 高さ) を Y 軸まわりに回転させたメッシュ。</summary>
        static Mesh LatheMesh(string name, Vector2[] profile, int segments, bool doubleSided, bool inward = false)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            int rows = profile.Length;
            for (int s = 0; s <= segments; s++)
            {
                float a = s / (float)segments * Mathf.PI * 2f;
                float c = Mathf.Cos(a), sn = Mathf.Sin(a);
                foreach (var p in profile) verts.Add(new Vector3(p.x * c, p.y, p.x * sn));
            }
            void AddSide(bool flip)
            {
                for (int s = 0; s < segments; s++)
                for (int r = 0; r < rows - 1; r++)
                {
                    int i0 = s * rows + r, i1 = i0 + 1, i2 = i0 + rows, i3 = i2 + 1;
                    if (!flip) tris.AddRange(new[] { i0, i1, i2, i2, i1, i3 });
                    else tris.AddRange(new[] { i0, i2, i1, i2, i3, i1 });
                }
            }

            var mesh = new Mesh { name = name };
            if (doubleSided)
            {
                // 表裏で頂点を分けて法線を正しくする
                int n = verts.Count;
                verts.AddRange(verts.ToArray());
                AddSide(false);
                int start = tris.Count;
                AddSide(true);
                for (int i = start; i < tris.Count; i++) tris[i] += n;
            }
            else AddSide(inward);

            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh SaveMesh(Mesh mesh)
        {
            string path = $"{Root}/Generated/{mesh.name}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        static void Ring(Transform parent, string name, Vector3 center, float radius, int segments, float thickness, Material mat)
        {
            var pts = new List<Vector3>();
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                pts.Add(center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius);
            }
            Polyline(parent, name, pts, thickness, mat);
        }

        static void Polyline(Transform parent, string name, List<Vector3> pts, float thickness, Material mat)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);
            for (int i = 0; i < pts.Count - 1; i++)
            {
                Vector3 a = pts[i], b = pts[i + 1];
                var seg = Prim(PrimitiveType.Cube, "Segment", group, (a + b) * 0.5f, Vector3.zero,
                    new Vector3(thickness, thickness, Vector3.Distance(a, b) + thickness * 0.5f), mat);
                seg.transform.localRotation = Quaternion.LookRotation(b - a);
            }
        }

        static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 localEuler, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(localEuler);
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        // ------------------------------------------------------------------ prefab helpers

        static GameObject LoadPrefab(string relative)
        {
            var p = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/{relative}.prefab");
            if (p == null) Debug.LogWarning("[DeepSea] Prefab not found: " + relative);
            return p;
        }

        static GameObject[] LoadMany(params string[] names) => names.Select(LoadPrefab).Where(p => p != null).ToArray();

        static GameObject[] LoadFolder(string relative)
        {
            return AssetDatabase.FindAssets("t:Prefab", new[] { $"{PrefabRoot}/{relative}" })
                .Select(g => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(p => p != null).ToArray();
        }

        /// <summary>プレハブを配置し、最大寸法が size になるよう拡縮して地面に接地させる。</summary>
        static GameObject Place(GameObject prefab, Transform parent, Vector3 pos, float yaw, float size,
            float sink = 0.1f, bool ground = true, Vector3? up = null)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            Vector3 baseScale = prefab.transform.localScale;
            go.transform.localScale = baseScale;

            if (TryGetBounds(go, out Bounds b))
            {
                float max = Mathf.Max(b.size.x, b.size.y, b.size.z);
                if (max > 0.0001f) go.transform.localScale = baseScale * (size / max);
            }
            if (up.HasValue)
                go.transform.rotation = Quaternion.FromToRotation(Vector3.up, up.Value.normalized) * go.transform.rotation;
            if (ground && TryGetBounds(go, out b))
                go.transform.position += Vector3.up * (pos.y - b.min.y - sink * b.size.y);
            return go;
        }

        static bool TryGetBounds(GameObject go, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                if (r.name.Contains("Light Cone") || r.name.Contains("Sunshaft")) continue;
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return any;
        }

        static void EnsureCollider(GameObject go)
        {
            if (go.GetComponentInChildren<Collider>() != null) return;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            }
        }

        static Transform Group(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }

        // ------------------------------------------------------------------ materials

        class Mats
        {
            public readonly Material hull, trim, metal, dark, seat, glass, glow, lamp, buttonGreen, buttonRed, beacon;
            public readonly Material jellyBlue, jellyPink, jellyCore, leviathan, leviathanEye, leviathanSpots, beam, reticle;

            public Mats()
            {
                hull = Lit("Sub Hull", new Color(0.18f, 0.22f, 0.26f), 0.6f, 0.45f);
                trim = Lit("Sub Trim", new Color(0.95f, 0.68f, 0.12f), 0.3f, 0.5f);
                metal = Lit("Sub Metal", new Color(0.35f, 0.38f, 0.42f), 0.8f, 0.55f);
                dark = Lit("Console", new Color(0.06f, 0.07f, 0.09f), 0.3f, 0.35f);
                seat = Lit("Seat", new Color(0.12f, 0.1f, 0.1f), 0f, 0.25f);
                glass = Lit("Dome Glass", new Color(0.7f, 0.9f, 1f, 0.06f), 0f, 0.95f, transparent: true);
                glow = Lit("Cyan Glow", new Color(0.1f, 0.6f, 0.7f), 0f, 0.5f, emission: new Color(0.2f, 1.6f, 2f));
                lamp = Lit("Lamp Lens", Color.white, 0f, 0.9f, emission: new Color(4f, 4f, 3.6f));
                buttonGreen = Lit("Button Green", new Color(0.1f, 0.5f, 0.2f), 0f, 0.5f, emission: new Color(0.2f, 1.5f, 0.4f));
                buttonRed = Lit("Button Red", new Color(0.5f, 0.1f, 0.1f), 0f, 0.5f, emission: new Color(1.5f, 0.2f, 0.15f));
                beacon = Lit("Base Beacon", new Color(0.2f, 0.8f, 0.4f), 0f, 0.5f, emission: new Color(0.6f, 3f, 1.2f));
                jellyBlue = Lit("Jelly Blue", new Color(0.4f, 0.8f, 1f, 0.35f), 0f, 0.9f, emission: new Color(0.3f, 1.2f, 2f), transparent: true);
                jellyPink = Lit("Jelly Pink", new Color(1f, 0.5f, 0.9f, 0.35f), 0f, 0.9f, emission: new Color(1.8f, 0.5f, 1.6f), transparent: true);
                jellyCore = Lit("Jelly Core", new Color(0.8f, 1f, 1f), 0f, 0.5f, emission: new Color(1.5f, 2.5f, 3f));
                leviathan = Lit("Leviathan Skin", new Color(0.05f, 0.07f, 0.09f), 0.2f, 0.6f);
                leviathanEye = Lit("Leviathan Eye", new Color(0.8f, 1f, 0.3f), 0f, 0.8f, emission: new Color(4f, 5f, 1f));
                leviathanSpots = Lit("Leviathan Spots", new Color(0.2f, 0.8f, 1f), 0f, 0.5f, emission: new Color(0.4f, 2.5f, 3.5f));
                beam = Particle("Scan Beam");
                reticle = Unlit("Reticle", new Color(0.3f, 0.9f, 1f, 0.6f));
            }

            static Material GetOrCreate(string name, string shaderName)
            {
                string path = $"{Root}/Materials/{name}.mat";
                var shader = Shader.Find(shaderName);
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null)
                {
                    m = new Material(shader);
                    AssetDatabase.CreateAsset(m, path);
                }
                else m.shader = shader;
                return m;
            }

            static Material Lit(string name, Color color, float metallic, float smoothness, Color? emission = null, bool transparent = false)
            {
                var m = GetOrCreate(name, "Universal Render Pipeline/Lit");
                m.SetColor("_BaseColor", color);
                m.SetFloat("_Metallic", metallic);
                m.SetFloat("_Smoothness", smoothness);
                if (emission.HasValue)
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", emission.Value);
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                }
                if (transparent) MakeTransparent(m);
                EditorUtility.SetDirty(m);
                return m;
            }

            static Material Unlit(string name, Color color)
            {
                var m = GetOrCreate(name, "Universal Render Pipeline/Unlit");
                m.SetColor("_BaseColor", color);
                MakeTransparent(m);
                EditorUtility.SetDirty(m);
                return m;
            }

            static Material Particle(string name)
            {
                var m = GetOrCreate(name, "Universal Render Pipeline/Particles/Unlit");
                m.SetColor("_BaseColor", Color.white);
                MakeTransparent(m);
                EditorUtility.SetDirty(m);
                return m;
            }

            static void MakeTransparent(Material m)
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.DisableKeyword("_ALPHATEST_ON");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
        }
    }
}
