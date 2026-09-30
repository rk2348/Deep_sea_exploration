using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DeepSea.EditorTools
{
    /// <summary>30 秒のシネマティック「深淵」のシーン生成。</summary>
    public static partial class DeepSeaSetup
    {
        const string CinematicScenePath = Root + "/Scenes/SharkCinematic.unity";
        const float CinematicSubLength = 6f;

        /// <summary>撮影場所: 神殿へ続く海溝の手前。潜水艇は +Z (より深い方) へ進む。</summary>
        static readonly Vector2 CinematicXZ = new Vector2(17f, 200f);

        /// <summary>
        /// ゲームと同じ海底ワールドに、ミニ潜水艇・巨大ザメ・撮影用カメラ・監督 (SharkCinematic) を置いたシーンを作る。
        /// 再生すると 30 秒のシネマティックが流れる。ビルド設定には登録しない。
        /// バッチモード: -executeMethod DeepSea.EditorTools.DeepSeaSetup.BuildSharkCinematic
        /// </summary>
        [MenuItem("Deep Sea/4. サメ襲撃シネマティック (30秒) を生成", priority = 23)]
        public static void BuildSharkCinematic()
        {
            if (!EditorApplication.isPlaying && !Application.isBatchMode)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            }

            var scene = NewWorldScene(out Mats mats, out Light sun, out _);

            // 周回している他の生き物は画面に紛れ込むので片付ける
            foreach (var s in Object.FindObjectsByType<Swimmer>(FindObjectsSortMode.None))
                Object.DestroyImmediate(s.gameObject);

            // 深海の暗さ (光は潜水艇と逆光だけ)
            sun.enabled = false;
            Color fog = new Color(0.004f, 0.02f, 0.042f);
            RenderSettings.fogColor = fog;
            RenderSettings.fogDensity = 0.02f;
            RenderSettings.ambientLight = new Color(0.03f, 0.045f, 0.07f);

            var stage = new GameObject("Cinematic Stage").transform;
            stage.position = new Vector3(CinematicXZ.x, StageHeight(), CinematicXZ.y);

            var sub = CreateCinematicSub(stage);
            var sharkRoot = new GameObject("Giant Shark").transform;
            sharkRoot.position = stage.position + new Vector3(0f, -60f, 200f);
            var sharkPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GiantSharkPrefab);
            var sharkAnimator = sharkPrefab != null ? CreateGiantSharkModel(sharkPrefab, sharkRoot) : null;
            if (sharkAnimator == null) Debug.LogWarning("[DeepSea] 巨大ザメのプレハブが見つかりません: " + GiantSharkPrefab);

            var rim = new GameObject("Rim Light").AddComponent<Light>();
            rim.type = LightType.Spot;
            rim.color = new Color(0.45f, 0.62f, 0.85f);
            rim.range = 40f;
            rim.spotAngle = 60f;
            rim.innerSpotAngle = 25f;
            rim.intensity = 60f;
            rim.shadows = LightShadows.None;

            var cam = CreateCinematicCamera(fog);

            Material bubbleMat = mats.beam;
            var snow = LoadPrefab("Particles/Ambient Particles");
            if (snow != null)
            {
                var r = snow.GetComponentInChildren<ParticleSystemRenderer>();
                if (r != null && r.sharedMaterial != null) bubbleMat = r.sharedMaterial;
            }
            var burst = CreateBubbles("Bubble Burst", null, bubbleMat, true);
            var trail = CreateBubbles("Bubble Trail", sub, bubbleMat, false);

            var director = new GameObject("Cinematic Director").AddComponent<SharkCinematic>();
            director.stage = stage;
            director.cam = cam;
            director.shark = sharkRoot;
            director.sharkAnimator = sharkAnimator;
            director.sharkLength = GiantSharkLength;
            director.sub = sub;
            director.rimLight = rim;
            director.bubbleBurst = burst;
            director.bubbleTrail = trail;

            EditorSceneManager.SaveScene(scene, CinematicScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[DeepSea] Cinematic scene generated: " + CinematicScenePath);
        }

        /// <summary>撮影範囲の海底より十分上で、潜水艇が海底から 32m ほど浮いた高さ。</summary>
        static float StageHeight()
        {
            float here = Ground(CinematicXZ.x, CinematicXZ.y);
            float highest = here;
            for (float dz = -35f; dz <= 50f; dz += 5f)
                for (float dx = -30f; dx <= 30f; dx += 5f)
                    highest = Mathf.Max(highest, Ground(CinematicXZ.x + dx, CinematicXZ.y + dz));
            return Mathf.Max(here + 32f, highest + 12f);
        }

        /// <summary>ミニ潜水艇。ライトが +Z を照らすよう向きをそろえ、深海向けにライトを強くする。</summary>
        static Transform CreateCinematicSub(Transform stage)
        {
            var root = new GameObject("Mini Sub").transform;
            root.position = stage.position;
            var prefab = LoadPrefab("Submarines/Mini Sub");
            if (prefab == null) return root;

            var model = Place(prefab, root, root.position, 0f, CinematicSubLength, ground: false);
            Light spot = null;
            foreach (var l in model.GetComponentsInChildren<Light>())
                if (l.type == LightType.Spot) { spot = l; break; }
            if (spot != null)
            {
                Vector3 beam = spot.transform.forward;
                beam.y = 0f;
                if (beam.sqrMagnitude > 1e-4f)
                    model.transform.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(beam, root.forward, Vector3.up), Vector3.up) * model.transform.rotation;
            }
            if (TryGetBounds(model, out Bounds b)) model.transform.position += root.position - b.center;

            foreach (var l in model.GetComponentsInChildren<Light>())
            {
                l.shadows = LightShadows.None;
                if (l.type == LightType.Spot)
                {
                    l.range = 60f;
                    l.intensity = 120f;
                    l.spotAngle = 55f;
                    l.innerSpotAngle = 20f;
                    l.color = new Color(0.9f, 0.97f, 1f);
                }
                else
                {
                    l.range = 4f;
                    l.intensity = 2f;
                }
            }
            return root;
        }

        static Camera CreateCinematicCamera(Color background)
        {
            var go = new GameObject("Cinematic Camera");
            go.tag = "MainCamera";
            var cam = go.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 400f;
            cam.fieldOfView = 40f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = background;
            go.AddComponent<AudioListener>();
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            // カメラの周りに漂うマリンスノー (奥行きと水中らしさ)
            var snow = LoadPrefab("Particles/Ambient Particles");
            if (snow != null)
            {
                var p = (GameObject)PrefabUtility.InstantiatePrefab(snow, go.transform);
                p.transform.localPosition = new Vector3(0f, 0f, 6f);
                foreach (var ps in p.GetComponentsInChildren<ParticleSystem>())
                {
                    var main = ps.main;
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                }
            }
            return cam;
        }

        /// <summary>立ちのぼる泡。burst は Emit で一気に噴き出す用、そうでなければ監督が出す量を調整する。</summary>
        static ParticleSystem CreateBubbles(string name, Transform parent, Material mat, bool burst)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2f, 4.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, burst ? 5f : 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, burst ? 0.4f : 0.2f);
            main.startColor = new Color(0.8f, 0.92f, 1f, 0.75f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.12f;
            main.maxParticles = 1500;

            var emission = ps.emission;
            emission.rateOverTime = 0f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = burst ? 1.8f : 0.7f;

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.6f;
            noise.frequency = 0.8f;

            var colorOverLife = ps.colorOverLifetime;
            colorOverLife.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0f, 1f) });
            colorOverLife.color = gradient;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = mat;
            return ps;
        }
    }
}
