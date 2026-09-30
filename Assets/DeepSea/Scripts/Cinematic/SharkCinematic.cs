using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace DeepSea
{
    /// <summary>
    /// 30 秒のシネマティック「深淵」。深海の海溝を進む潜水艇が巨大ザメに狙われ、噛みつかれて闇の底へ引きずり込まれる。
    /// カメラワーク・サメと潜水艇の動き・ライト・ポストエフェクト・字幕・効果音をすべて再生時刻 t の関数として制御するので、
    /// 何度再生しても同じ映像になる。位置は stage のローカル座標 (+Z が潜水艇の進行方向) で考える。
    ///
    ///  0.0- 4.0  1. 潜航        海底すれすれから見上げる。光の筋を引いて潜水艇が近づいてくる
    ///  4.0- 8.0  2. 気配        潜水艇の肩越し。ライトの先の闇を、巨大な影が横切る
    ///  8.0-11.0  3. 動揺        潜水艇のアップ。ライトが明滅し、船体がきしみ、警報が鳴り出す
    /// 11.0-13.2  4. 旋回        斜め上からの俯瞰。潜水艇の周りをサメが円を描いて回る
    /// 13.2-15.2  5. 接近        潜水艇のすぐ横から。回ってきた巨体が目の前を横切る
    /// 15.2-17.0  6. 静寂        操縦席からの視点。何もいない。心音が止まる
    /// 17.0-20.6  7. 突進        同じ視点。闇の中から巨大な口が真正面に迫る
    /// 20.6-23.3  8. 衝撃        横から。噛みつかれた潜水艇が振り回される
    /// 23.3-27.2  9. 引きずり込み 下から見上げる。明滅するライトとともに深みへ
    /// 27.2-30.0 10. 深淵        最後の光が闇に消え、タイトル
    /// </summary>
    public class SharkCinematic : MonoBehaviour
    {
        [Header("出演")]
        [Tooltip("撮影の基準点。+Z が潜水艇の進行方向")] public Transform stage;
        public Camera cam;
        public Transform shark;
        public Animator sharkAnimator;
        public float sharkLength = 16f;
        public Transform sub;
        [Tooltip("サメの輪郭を浮かび上がらせる逆光")] public Light rimLight;
        [Tooltip("噛みつかれた瞬間に噴き出す泡")] public ParticleSystem bubbleBurst;
        [Tooltip("引きずり込まれる間、潜水艇から漏れ続ける泡")] public ParticleSystem bubbleTrail;

        [Header("明るさ")]
        [Tooltip("環境光。上げるほど暗部が見やすくなる")] public Color ambient = new Color(0.13f, 0.18f, 0.25f);
        [Tooltip("霧 (背景) の色。真っ黒より少し明るくすると、影が背景から浮き上がる")] public Color fogColor = new Color(0.02f, 0.075f, 0.12f);
        [Tooltip("霧の濃さ。下げるほど遠くまで見える")] public float fogDensity = 0.011f;
        [Tooltip("全体の露出補正")] public float brightness = 0.7f;
        public float headlightIntensity = 300f;
        public float headlightRange = 80f;
        [Tooltip("サメの輪郭を浮かび上がらせる逆光の強さ")] public float rimIntensity = 250f;
        [Tooltip("サメを上から照らす補助光の強さ")] public float sharkFillIntensity = 60f;
        [Tooltip("潜水艇を上から照らす補助光の強さ")] public float subFillIntensity = 12f;

        [Header("再生")]
        public bool playOnStart = true;
        [Tooltip("終わったら少し間をおいて最初から再生し直す")] public bool loop = true;
        public float loopDelay = 4f;

        public const float Duration = 30f;
        const float TBite = 20.6f;
        static readonly float[] Cuts = { 0f, 4f, 8f, 11f, 13.2f, 15.2f, 17f, TBite, 23.3f, 27.2f };

        // 旋回: 潜水艇を中心に、この半径・角速度で回る
        const float CircleRadius = 16f;
        const float CircleDepth = -3f;
        const float ClosePassTime = 14.5f;
        static float CircleAngle(float time) => (200f + 35f * (time - 11f)) * Mathf.Deg2Rad;

        float startTime;
        bool playing;
        float t;
        int shot = -1;

        // 出演者の状態
        Renderer[] sharkRenderers;
        Light[] subSpots, subPoints;
        float[] subSpotBase, subPointBase;
        Color[] subPointColor;
        Renderer[] subCones;
        string animState;
        float rimBase;
        Light sharkFill, subFill;
        Vector3 smoothLook;
        float subFront = 3f, subTop = 1.2f;

        // 噛みついた瞬間の状態 (以後の動きの基準)
        Vector3 biteSharkPos, biteSubPos, biteFwd;

        // ポストエフェクト
        VolumeProfile profile;
        Vignette vignette;
        FilmGrain grain;
        ChromaticAberration chroma;
        LensDistortion lens;
        ColorAdjustments color;
        DepthOfField dof;
        Bloom bloom;
        MotionBlur motionBlur;

        // 画面の上に重ねる表示
        RectTransform topBar, bottomBar, subtitleRect, stampRect;
        Image fade, redFlash, whiteFlash;
        Text subtitle, stamp, title, titleSub, titleNote;

        // 音
        AudioSource drone, alarm, sfx, heart;
        AudioClip clipHeart, clipPing, clipPingNear, clipBraam, clipBraamLow, clipWhoosh, clipCreak, clipScreech,
                  clipRush, clipImpact, clipSparks, clipSparksBig, clipDrag, clipFinal;
        float nextBeat, lastBeat = -10f;

        readonly List<(float time, Action action)> events = new List<(float, Action)>();
        int nextEvent;

        static readonly (float from, float to, string line)[] Subtitles =
        {
            (4.6f, 7.4f, "……ソナーに反応。かなり大きい"),
            (8.4f, 10.7f, "今のは……何だ？"),
            (12.0f, 14.9f, "周りを……回ってる……"),
            (15.6f, 16.9f, "……消えた？"),
            (17.5f, 19.8f, "正面だッ！！"),
            (21.1f, 23.1f, "メーデー！ メーデー！ 船体が――"),
            (24.2f, 26.4f, "……引きずり込まれる……！"),
        };

        // ------------------------------------------------------------------ 準備

        void Start()
        {
            sharkRenderers = shark.GetComponentsInChildren<Renderer>();
            MeasureSub();
            CollectSubLights();
            ApplyLighting();
            BuildPostEffects();
            BuildOverlay();
            BuildAudio();
            BuildEvents();
            if (playOnStart) Play();
            else SetFrame(0f);
        }

        /// <summary>潜水艇の鼻先と上面の位置 (潜水艇のローカル座標) を測る。視点カメラと噛みつく位置に使う。</summary>
        void MeasureSub()
        {
            bool any = false;
            float front = 0f, top = 0f;
            foreach (var r in sub.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || r.name.Contains("Light Cone")) continue;
                Bounds b = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 local = sub.InverseTransformPoint(corner);
                    front = any ? Mathf.Max(front, local.z) : local.z;
                    top = any ? Mathf.Max(top, local.y) : local.y;
                    any = true;
                }
            }
            if (!any) return;
            subFront = front;
            subTop = top;
        }

        /// <summary>
        /// 深海の雰囲気は残しつつ、何が起きているか分かる明るさにする。
        /// 環境光と霧を少し持ち上げ、サメと潜水艇には上からの補助光を当てる。
        /// </summary>
        void ApplyLighting()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = ambient;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogDensity = fogDensity;
            cam.backgroundColor = fogColor;

            for (int i = 0; i < subSpots.Length; i++)
            {
                subSpotBase[i] = headlightIntensity;
                subSpots[i].range = headlightRange;
            }
            if (rimLight != null)
            {
                rimBase = rimIntensity;
                rimLight.range = 60f;
            }

            sharkFill = NewFillLight("Shark Fill", transform, new Color(0.55f, 0.72f, 0.9f), 38f);
            subFill = NewFillLight("Sub Fill", sub, new Color(0.7f, 0.82f, 0.95f), 16f);
            subFill.transform.localPosition = new Vector3(0f, subTop + 4f, 0f);
        }

        static Light NewFillLight(string name, Transform parent, Color color, float range)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(parent, false);
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.shadows = LightShadows.None;
            return l;
        }

        void CollectSubLights()
        {
            var spots = new List<Light>();
            var points = new List<Light>();
            foreach (var l in sub.GetComponentsInChildren<Light>())
                (l.type == LightType.Spot ? spots : points).Add(l);
            subSpots = spots.ToArray();
            subPoints = points.ToArray();
            subSpotBase = Array.ConvertAll(subSpots, l => l.intensity);
            subPointBase = Array.ConvertAll(subPoints, l => l.intensity);
            subPointColor = Array.ConvertAll(subPoints, l => l.color);
            var cones = new List<Renderer>();
            foreach (var r in sub.GetComponentsInChildren<Renderer>())
                if (r.name.Contains("Light Cone")) cones.Add(r);
            subCones = cones.ToArray();
        }

        /// <summary>最初から再生する。</summary>
        [ContextMenu("最初から再生")]
        public void Play()
        {
            startTime = Time.time;
            playing = true;
            shot = -1;
            nextEvent = 0;
            nextBeat = 2.5f;
            lastBeat = -10f;
            animState = null;
            sharkAnimator.Play("swim", 0, 0f);
            sharkAnimator.speed = 1f;
            if (bubbleBurst != null) bubbleBurst.Clear();
            if (bubbleTrail != null) bubbleTrail.Clear();
            sfx.Stop();
            heart.Stop();
            drone.volume = 0f;
            alarm.volume = 0f;
        }

        void Update()
        {
            if (!playing) return;
            float now = Time.time - startTime;
            if (now > Duration + loopDelay && loop) { Play(); now = 0f; }
            SetFrame(Mathf.Min(now, Duration));
            FireEvents(now);
            UpdateAudio(now);
        }

        /// <summary>時刻 time の画を組み立てる。</summary>
        void SetFrame(float time)
        {
            t = time;
            int s = 0;
            for (int i = 0; i < Cuts.Length; i++) if (t >= Cuts[i]) s = i;
            bool cut = s != shot;
            shot = s;

            PoseActors();
            PoseCamera(cut);
            UpdateLights();
            UpdatePostEffects();
            UpdateOverlay();
        }

        // ------------------------------------------------------------------ 出演者の動き

        Vector3 W(Vector3 local) => stage.TransformPoint(local);
        Vector3 WD(Vector3 local) => stage.TransformDirection(local);
        Quaternion WR(Quaternion local) => stage.rotation * local;

        static float Smooth01(float x) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(x));

        /// <summary>噛みつかれる前の潜水艇 (ステージ座標)。ゆっくり進みながら、わずかに揺れる。</summary>
        static Vector3 SubPosL(float time) =>
            new Vector3(0.6f * Mathf.Sin(time * 0.21f), 0.35f * Mathf.Sin(time * 0.6f), -10f + 1.1f * time);

        static Quaternion SubRotL(float time)
        {
            // 影を見て、思わず舵を左へ切る
            float yaw = 3f * Mathf.Sin(time * 0.23f) - 9f * Smooth01((time - 8.3f) / 1.5f);
            return Quaternion.Euler(1.5f * Mathf.Sin(time * 0.5f), yaw, 2f * Mathf.Sin(time * 0.4f));
        }

        /// <summary>突進中のサメ (ステージ座標)。u = 0 で闇の中、u = 1 で口先が潜水艇の鼻先に届く。</summary>
        void ChargePoseL(float time, out Vector3 pos, out Quaternion rot)
        {
            float u = Mathf.Clamp01((time - 17f) / (TBite - 17f));
            float s = 0.3f * u + 0.7f * Mathf.Pow(u, 2.6f);
            Vector3 f = SubRotL(time) * Vector3.forward;
            Vector3 right = SubRotL(time) * Vector3.right;
            float mouthDist = Mathf.Lerp(58f, subFront + 0.2f, s);
            Vector3 mouth = SubPosL(time) + f * mouthDist + Vector3.up * (0.3f + 1.2f * (1f - u))
                          + right * Mathf.Sin(u * 5f) * 1.5f * (1f - u);
            pos = mouth + f * (sharkLength * 0.5f);
            rot = Quaternion.LookRotation(-f, Vector3.up);
        }

        /// <summary>
        /// 噛みついてからの位置と進行方向 (ステージ座標)。獲物をくわえたまま大きく U ターンし、深みへ潜っていく。
        /// 速さが時間で変わるので、細かく刻んで積分する。
        /// </summary>
        void DragL(float tau, out Vector3 pos, out Vector3 dir)
        {
            pos = biteSharkPos;
            float yaw0 = Mathf.Atan2(biteFwd.x, biteFwd.z) * Mathf.Rad2Deg;
            dir = biteFwd;
            int steps = Mathf.Max(1, Mathf.CeilToInt(tau / 0.02f));
            float h = tau / steps;
            for (int i = 0; i < steps; i++)
            {
                float ti = (i + 0.5f) * h;
                dir = DragDir(ti, yaw0);
                float speed = 6.5f + 8f * Mathf.Exp(-4f * ti);
                pos += dir * speed * h;
            }
            if (tau <= 0f) dir = DragDir(0f, yaw0);
        }

        static Vector3 DragDir(float tau, float yaw0)
        {
            float yaw = yaw0 + 180f * Smooth01(tau / 2.8f);
            float down = Mathf.Lerp(0.12f, 0.5f, Smooth01((tau - 1.5f) / 2.5f));
            return (Quaternion.Euler(0f, yaw, 0f) * Vector3.forward + Vector3.down * down).normalized;
        }

        void PoseActors()
        {
            Vector3 subPos, sharkPos;
            Quaternion subRot, sharkRot;
            bool sharkVisible = true;

            if (t < TBite)
            {
                subPos = SubPosL(t);
                subRot = SubRotL(t);

                if (t >= 4.5f && t < 9f)
                {
                    // 遠くの闇を横切る
                    Vector3 a = new Vector3(-22f, 2.5f, 32f), b = new Vector3(22f, -1f, 28f);
                    float u = (t - 4.5f) / 4.5f;
                    sharkPos = Vector3.Lerp(a, b, u) + Vector3.up * Mathf.Sin(u * Mathf.PI) * 1.5f;
                    sharkRot = Quaternion.LookRotation(b - a);
                    SetAnim("swim", 1.3f);
                }
                else if (t >= 11f && t < 15.2f)
                {
                    // 潜水艇を中心に円を描いて回る (内側へ体を傾ける)
                    float theta = CircleAngle(t);
                    sharkPos = subPos + new Vector3(CircleRadius * Mathf.Cos(theta), CircleDepth + 0.8f * Mathf.Sin(t * 0.5f), CircleRadius * Mathf.Sin(theta));
                    sharkRot = Quaternion.LookRotation(new Vector3(-Mathf.Sin(theta), 0f, Mathf.Cos(theta))) * Quaternion.Euler(0f, 0f, 14f);
                    SetAnim("swim", 0.9f);
                }
                else if (t >= 17f)
                {
                    ChargePoseL(t, out sharkPos, out sharkRot);
                    if (t > TBite - 0.85f) SetAnim("attack", 1.1f, 0.08f);
                    else SetAnim("fastswim", 1.5f);
                }
                else
                {
                    sharkPos = new Vector3(0f, -60f, 200f);
                    sharkRot = Quaternion.identity;
                    sharkVisible = false;
                }

                // 噛みつく瞬間の状態を覚えておく (巻き戻し再生でも同じ値になる)
                ChargePoseL(TBite, out biteSharkPos, out Quaternion biteRot);
                biteFwd = biteRot * Vector3.forward;
                biteSubPos = SubPosL(TBite);
            }
            else
            {
                float tau = t - TBite;
                DragL(tau, out sharkPos, out Vector3 dir);

                // 獲物をくわえたまま激しく首を振る
                float yawOff = 26f * Mathf.Sin(2f * Mathf.PI * 2f * tau) * Mathf.Exp(-0.16f * tau) + 6f * Mathf.Sin(2f * Mathf.PI * 0.7f * tau);
                float rollOff = 16f * Mathf.Sin(2f * Mathf.PI * 1.6f * tau + 1f) * Mathf.Exp(-0.2f * tau);
                float pitchOff = 8f * Mathf.Sin(2f * Mathf.PI * 1.1f * tau) * Mathf.Exp(-0.25f * tau);
                sharkRot = Quaternion.LookRotation(dir) * Quaternion.Euler(pitchOff, yawOff, rollOff);
                SetAnim(tau < 0.45f ? "attack" : "fastswim", tau < 0.45f ? 1.1f : Mathf.Lerp(2.4f, 1.3f, tau / 6f), 0.15f);

                // 海底にはめり込ませない
                sharkPos = ClampAboveGround(sharkPos);

                Vector3 fwd = sharkRot * Vector3.forward, up = sharkRot * Vector3.up;
                Vector3 mouth = sharkPos + fwd * (sharkLength * 0.5f);
                // 潜水艇の鼻先を 0.8m ほど口の中にくわえ込む
                subPos = mouth + fwd * (subFront - 0.8f);
                subRot = Quaternion.LookRotation(-fwd, up) * Quaternion.Euler(10f * Mathf.Sin(tau * 3.1f), 0f, 15f + 25f * Mathf.Sin(tau * 2.3f));
            }

            sub.SetPositionAndRotation(W(subPos), WR(subRot));
            shark.SetPositionAndRotation(W(sharkPos), WR(sharkRot));
            foreach (var r in sharkRenderers) r.enabled = sharkVisible;
            KeepLoopAnimation();
        }

        Vector3 ClampAboveGround(Vector3 local)
        {
            var terrain = Terrain.activeTerrain;
            if (terrain == null) return local;
            Vector3 w = W(local);
            float floor = terrain.SampleHeight(w) + terrain.transform.position.y + 5f;
            if (w.y < floor) w.y = floor;
            return stage.InverseTransformPoint(w);
        }

        void SetAnim(string state, float speed, float fade = 0.3f)
        {
            sharkAnimator.speed = speed;
            if (animState == state) return;
            animState = state;
            sharkAnimator.CrossFadeInFixedTime(state, fade);
        }

        /// <summary>アニメーターの自動遷移で別の状態に移っても、泳ぎのループに戻す。</summary>
        void KeepLoopAnimation()
        {
            if (animState == null || animState == "attack" || sharkAnimator.IsInTransition(0)) return;
            if (!sharkAnimator.GetCurrentAnimatorStateInfo(0).IsName(animState))
                sharkAnimator.CrossFadeInFixedTime(animState, 0.25f);
        }

        // ------------------------------------------------------------------ カメラ

        void PoseCamera(bool cut)
        {
            Vector3 subL = stage.InverseTransformPoint(sub.position);
            Quaternion subR = Quaternion.Inverse(stage.rotation) * sub.rotation;
            Vector3 sharkL = stage.InverseTransformPoint(shark.position);
            Quaternion sharkR = Quaternion.Inverse(stage.rotation) * shark.rotation;
            Vector3 sharkF = sharkR * Vector3.forward;
            Vector3 mouthL = sharkL + sharkF * (sharkLength * 0.5f);

            Vector3 pos, look, focus;
            float fov, drift, shake;
            float u = Mathf.InverseLerp(Cuts[shot], shot + 1 < Cuts.Length ? Cuts[shot + 1] : Duration, t);
            bool smooth = false;

            switch (shot)
            {
                case 0: // 潜航: 海底すれすれから見上げる
                    pos = new Vector3(-8.5f + 1.5f * u, -7.5f + 1.2f * u, 12f - u);
                    look = subL + subR * new Vector3(0f, 0.3f, 1.5f);
                    focus = subL; fov = 36f; drift = 0.25f; shake = 0f;
                    break;
                case 1: // 気配: 肩越しに闇を見る
                    pos = subL + subR * new Vector3(-2.4f, 1.5f, -7.5f + 2f * u);
                    look = subL + subR * new Vector3(0.8f, -0.2f, 30f);
                    focus = t > 5.3f ? sharkL : subL + subR * new Vector3(0f, 0f, 30f);
                    fov = 40f; drift = 0.35f; shake = 0f;
                    break;
                case 2: // 動揺: 潜水艇のアップ
                    pos = subL + subR * new Vector3(3.6f, 0.5f, 4.2f - 0.6f * u);
                    look = subL + subR * new Vector3(0f, 0.2f, 0.8f);
                    focus = subL; fov = 34f; drift = 0.9f; shake = t > 8.3f && t < 9.4f ? 0.25f : 0.05f;
                    break;
                case 3: // 旋回: 斜め上から見下ろし、円を描くサメと中央の潜水艇を一緒に収める
                {
                    // カメラもサメと逆向きにゆっくり回り込む
                    Vector3 offset = Quaternion.Euler(0f, -10f * (t - 11f), 0f) * new Vector3(0f, 24f, -15f);
                    pos = subL + offset;
                    look = subL + Vector3.down * 2f;
                    focus = subL; fov = 46f; drift = 0.3f; shake = 0f;
                    break;
                }
                case 4: // 接近: 潜水艇のすぐ横、円の内側から。回ってきた巨体が目の前を横切る
                {
                    float thetaPass = CircleAngle(ClosePassTime);
                    Vector3 radial = new Vector3(Mathf.Cos(thetaPass), 0f, Mathf.Sin(thetaPass));
                    Vector3 passPoint = SubPosL(ClosePassTime) + radial * CircleRadius + Vector3.up * CircleDepth;
                    pos = subL + radial * 8.5f + Vector3.down * 1.5f;
                    look = passPoint;
                    focus = sharkL; fov = 50f; drift = 0.5f; shake = 0.12f;
                    break;
                }
                case 5: // 静寂: 操縦席からの視点
                case 6: // 突進
                {
                    // 船体の上、鼻先の少し手前から前を見る (画面の下に船体が映り込む)
                    pos = subL + subR * new Vector3(0f, subTop + 0.35f, subFront - 1.4f);
                    look = pos + subR * new Vector3(0f, -0.08f, 1f);
                    bool charge = shot == 6;
                    float c = charge ? Mathf.Pow(u, 3f) : 0f;
                    focus = charge ? mouthL : pos + subR * Vector3.forward * 25f;
                    fov = charge ? Mathf.Lerp(44f, 60f, c) : 46f;
                    drift = 0.6f;
                    shake = charge ? 0.1f + 3.5f * c : (t > 15.4f && t < 16.2f ? 0.15f : 0.05f);
                    break;
                }
                case 7: // 衝撃: 横から
                {
                    float tau = t - TBite;
                    Vector3 f0 = SubRotL(TBite) * Vector3.forward;
                    Vector3 r0 = SubRotL(TBite) * Vector3.right;
                    pos = biteSubPos + r0 * 11f + Vector3.up * 1.5f - f0 * 5f;
                    look = Vector3.Lerp(subL, sharkL, 0.35f);
                    focus = subL; fov = 50f; drift = 0.8f; shake = 0.4f + 3.5f * Mathf.Exp(-1.5f * tau);
                    smooth = true;
                    break;
                }
                case 8: // 引きずり込み: 通り道の下から見上げる
                {
                    DragL(6.3f, out Vector3 ahead, out Vector3 dirAhead);
                    Vector3 side = Vector3.Cross(Vector3.up, dirAhead).normalized;
                    pos = ahead - side * 7f + Vector3.down * 5f;
                    look = Vector3.Lerp(subL, sharkL, 0.4f);
                    focus = subL; fov = 52f; drift = 0.7f; shake = 0.35f;
                    smooth = true;
                    break;
                }
                default: // 深淵: 上から、闇へ沈んでいくのを見送る
                {
                    DragL(27.2f - TBite, out Vector3 from, out Vector3 dirFrom);
                    pos = from + Vector3.up * 15f - dirFrom * 3f + Vector3.Cross(Vector3.up, dirFrom).normalized * 3f;
                    look = subL;
                    focus = subL; fov = 40f; drift = 0.3f; shake = 0.05f;
                    smooth = true;
                    break;
                }
            }

            pos = ClampAboveGround(pos);

            // 追いかけるショットは視線を少し遅らせて、手持ちカメラらしくする
            if (cut || !smooth) smoothLook = look;
            else smoothLook = Vector3.Lerp(smoothLook, look, 1f - Mathf.Exp(-6f * Time.deltaTime));

            Vector3 wPos = W(pos);
            Quaternion rot = Quaternion.LookRotation(W(smoothLook) - wPos, Vector3.up);
            rot *= Handheld(drift, shake);
            wPos += rot * ShakeOffset(shake);
            cam.transform.SetPositionAndRotation(wPos, rot);
            cam.fieldOfView = fov;
            dof.focusDistance.value = Mathf.Max(0.5f, Vector3.Distance(wPos, W(focus)));
        }

        Quaternion Handheld(float drift, float shake)
        {
            float time = t;
            float dx = (Mathf.PerlinNoise(time * 0.35f, 1.3f) - 0.5f) * 2f * drift;
            float dy = (Mathf.PerlinNoise(time * 0.3f, 7.1f) - 0.5f) * 2f * drift;
            float sx = (Mathf.PerlinNoise(time * 17f, 3.7f) - 0.5f) * 2f * shake;
            float sy = (Mathf.PerlinNoise(time * 19f, 9.2f) - 0.5f) * 2f * shake;
            float sz = (Mathf.PerlinNoise(time * 13f, 5.5f) - 0.5f) * 2f * shake * 0.6f;
            return Quaternion.Euler(dx + sx, dy + sy, sz);
        }

        Vector3 ShakeOffset(float shake)
        {
            float a = shake * 0.03f;
            return new Vector3((Mathf.PerlinNoise(t * 21f, 2.2f) - 0.5f) * a, (Mathf.PerlinNoise(t * 23f, 8.8f) - 0.5f) * a, 0f);
        }

        // ------------------------------------------------------------------ ライト

        /// <summary>潜水艇のライトの強さ (0..1)。異変のたびに明滅し、最後は消える。</summary>
        float HeadlightLevel()
        {
            float flick(float speed, float threshold) => Mathf.PerlinNoise(t * speed, 4.2f) > threshold ? 1f : 0.08f;
            if (t >= 8.3f && t < 9.3f) return flick(22f, 0.38f);
            if (t >= 15.4f && t < 16.2f) return flick(26f, 0.42f);
            if (t >= TBite && t < 26.4f) return flick(30f, 0.3f + 0.25f * (t - TBite) / (26.4f - TBite)) * Mathf.Lerp(1f, 0.6f, (t - TBite) / 6f);
            if (t >= 26.4f) return 0f;
            return 1f;
        }

        void UpdateLights()
        {
            float level = HeadlightLevel();
            for (int i = 0; i < subSpots.Length; i++) subSpots[i].intensity = subSpotBase[i] * level;
            foreach (var cone in subCones) cone.enabled = level > 0.3f;

            // 船内灯: 警報が鳴ったら赤く脈打ち、最後に消える
            bool alarmOn = t >= 9.6f && t < 27.6f;
            float redPulse = 0.5f + 0.5f * Mathf.Sin(t * Mathf.PI * 4f);
            float inner = t < 26.4f ? 1f : Mathf.Clamp01(1f - (t - 26.4f) / 1.8f) * (Mathf.PerlinNoise(t * 20f, 1f) > 0.35f ? 1f : 0.2f);
            for (int i = 0; i < subPoints.Length; i++)
            {
                subPoints[i].color = alarmOn ? Color.Lerp(subPointColor[i], new Color(1f, 0.08f, 0.05f), 0.85f) : subPointColor[i];
                subPoints[i].intensity = subPointBase[i] * inner * (alarmOn ? 0.5f + 1.5f * redPulse : 1f);
            }

            // サメの輪郭を浮かび上がらせる逆光 (カメラから見てサメの向こう側・上から当てる)
            if (rimLight != null)
            {
                bool lit = shot == 1 || shot == 3 || shot == 4 || shot >= 6;
                Vector3 target = shark.position;
                rimLight.transform.position = target + Vector3.up * 10f + cam.transform.forward * 8f;
                rimLight.transform.rotation = Quaternion.LookRotation(target - rimLight.transform.position);
                float fadeOut = t > 27.2f ? Mathf.Clamp01(1f - (t - 27.2f) / 1.2f) : 1f;
                rimLight.intensity = lit ? rimBase * fadeOut : 0f;
            }

            // 補助光: サメは姿が見えている間だけ、潜水艇はライトが消えるまで
            float endFade = t > 27.2f ? Mathf.Clamp01(1f - (t - 27.2f) / 1.2f) : 1f;
            bool sharkShown = sharkRenderers.Length > 0 && sharkRenderers[0].enabled;
            sharkFill.transform.position = shark.position + Vector3.up * 9f;
            sharkFill.intensity = sharkShown ? sharkFillIntensity * endFade : 0f;
            subFill.intensity = subFillIntensity * Mathf.Min(endFade, t < 26.4f ? 1f : Mathf.Clamp01(1f - (t - 26.4f) / 1.5f));

            // 噛みついてからは潜水艇から泡が漏れ続ける
            if (bubbleTrail != null)
            {
                var em = bubbleTrail.emission;
                em.rateOverTime = t >= TBite && t < 28.5f ? 45f : 0f;
            }
        }

        // ------------------------------------------------------------------ ポストエフェクト

        void BuildPostEffects()
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            vignette = profile.Add<Vignette>(true);
            vignette.smoothness.value = 0.45f;
            grain = profile.Add<FilmGrain>(true);
            grain.type.value = FilmGrainLookup.Medium3;
            grain.response.value = 0.8f;
            chroma = profile.Add<ChromaticAberration>(true);
            lens = profile.Add<LensDistortion>(true);
            lens.scale.value = 1f;
            color = profile.Add<ColorAdjustments>(true);
            color.saturation.value = -15f;
            dof = profile.Add<DepthOfField>(true);
            dof.mode.value = DepthOfFieldMode.Bokeh;
            dof.focalLength.value = 55f;
            dof.aperture.value = 2.8f;
            bloom = profile.Add<Bloom>(true);
            bloom.threshold.value = 0.85f;
            bloom.scatter.value = 0.75f;
            motionBlur = profile.Add<MotionBlur>(true);
            motionBlur.quality.value = MotionBlurQuality.Medium;
            motionBlur.intensity.value = 0.35f;

            var volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 50f;
            volume.sharedProfile = profile;
        }

        void UpdatePostEffects()
        {
            float tau = t - TBite;
            bool after = tau >= 0f;
            float charge = shot == 6 ? Mathf.Pow(Mathf.InverseLerp(17f, TBite, t), 2f) : 0f;
            float hit = after ? Mathf.Exp(-3f * tau) : 0f;
            float beat = Mathf.Exp(-(t - lastBeat) * 7f);

            // 冒頭は闇から浮かび上がり、噛みつきで一瞬白飛びする
            float exposure = Mathf.Lerp(-6f, brightness, Smooth01(t / 1.6f)) + (after ? 2.2f * Mathf.Exp(-14f * tau) : 0f);
            color.postExposure.value = exposure;
            color.contrast.value = 10f + 12f * charge;
            Color cold = new Color(0.78f, 0.9f, 1f);
            Color red = new Color(1f, 0.42f, 0.38f);
            bool alarmOn = t >= 9.6f && t < 27.6f;
            float alarmTint = alarmOn ? 0.12f * (0.5f + 0.5f * Mathf.Sin(t * Mathf.PI * 4f)) : 0f;
            color.colorFilter.value = Color.Lerp(Color.Lerp(cold, red, alarmTint), red, hit * 0.9f);

            vignette.intensity.value = 0.3f + 0.07f * beat + 0.18f * charge + (after ? 0.08f : 0f);
            vignette.color.value = Color.Lerp(Color.black, new Color(0.35f, 0f, 0f), hit);
            chroma.intensity.value = 0.08f + 0.9f * charge + (after ? 0.35f + 0.65f * hit : 0f);
            lens.intensity.value = -0.45f * Mathf.Pow(charge, 1.5f) + (after ? 0.3f * Mathf.Exp(-6f * tau) * Mathf.Cos(20f * tau) : 0f);
            grain.intensity.value = t > 26f ? 0.65f : 0.4f;
            bloom.intensity.value = 1.1f + (after ? 1.5f * hit : 0f);
        }

        // ------------------------------------------------------------------ 字幕・レターボックス

        void BuildOverlay()
        {
            var canvasGo = new GameObject("Cinematic Overlay", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            Transform root = canvasGo.transform;

            redFlash = UIFactory.Panel("Red Flash", root, Vector2.zero, Vector2.one, new Color(0.8f, 0f, 0f, 0f));
            whiteFlash = UIFactory.Panel("White Flash", root, Vector2.zero, Vector2.one, new Color(1f, 1f, 1f, 0f));

            // シネマスコープ (2.39:1) の黒帯
            topBar = UIFactory.Panel("Letterbox Top", root, new Vector2(0f, 0.88f), Vector2.one, Color.black).rectTransform;
            bottomBar = UIFactory.Panel("Letterbox Bottom", root, Vector2.zero, new Vector2(1f, 0.12f), Color.black).rectTransform;

            stamp = UIFactory.Label("Stamp", root, Vector2.zero, Vector2.one, 26, TextAnchor.LowerLeft, new Color(0.85f, 0.92f, 0.95f, 0.85f));
            stampRect = stamp.rectTransform;
            subtitle = UIFactory.Label("Subtitle", root, Vector2.zero, Vector2.one, 42, TextAnchor.MiddleCenter, new Color(0.93f, 0.95f, 1f));
            subtitle.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f);
            subtitleRect = subtitle.rectTransform;

            fade = UIFactory.Panel("Fade", root, Vector2.zero, Vector2.one, Color.black);
            title = UIFactory.Label("Title", root, new Vector2(0f, 0.46f), new Vector2(1f, 0.66f), 170, TextAnchor.MiddleCenter, new Color(0.85f, 0.9f, 0.95f));
            titleSub = UIFactory.Label("Title Sub", root, new Vector2(0f, 0.38f), new Vector2(1f, 0.46f), 40, TextAnchor.MiddleCenter, new Color(0.55f, 0.65f, 0.72f));
            titleNote = UIFactory.Label("Title Note", root, new Vector2(0f, 0.3f), new Vector2(1f, 0.37f), 28, TextAnchor.MiddleCenter, new Color(0.8f, 0.25f, 0.2f));
            title.text = "深　淵";
            titleSub.text = "T H E   A B Y S S";
            titleNote.text = "―― 通信途絶 ――";
        }

        void UpdateOverlay()
        {
            // 画面の縦横比から黒帯の太さを決める
            float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f;
            float bar = Mathf.Max(0.06f, (1f - aspect / 2.39f) * 0.5f);
            topBar.anchorMin = new Vector2(0f, 1f - bar);
            bottomBar.anchorMax = new Vector2(1f, bar);
            subtitleRect.anchorMin = new Vector2(0.05f, 0f);
            subtitleRect.anchorMax = new Vector2(0.95f, bar);
            stampRect.anchorMin = new Vector2(0.03f, bar + 0.015f);
            stampRect.anchorMax = new Vector2(0.7f, bar + 0.09f);

            float tau = t - TBite;
            float fadeIn = 1f - Smooth01(t / 1.8f);
            float fadeOut = Smooth01((t - 28.1f) / 0.6f);
            SetAlpha(fade, Mathf.Max(fadeIn, fadeOut));
            SetAlpha(whiteFlash, tau >= 0f && tau < 0.07f ? 0.85f : 0f);
            SetAlpha(redFlash, tau >= 0f ? 0.5f * Mathf.Exp(-5f * tau) : 0f);

            // 記録映像風の刻印
            float stampAlpha = Mathf.Clamp01((t - 0.8f) / 0.6f) * Mathf.Clamp01((8f - t) / 0.6f);
            stamp.color = new Color(0.85f, 0.92f, 0.95f, 0.85f * stampAlpha);
            float depth = -sub.position.y;
            stamp.text = $"DSV-7 アビス   深度 {depth:0} m   水温 1.8℃   03:14:{(int)(t + 12f):00}";

            // 字幕 (噛みつかれてからは無線が乱れる)
            string line = "";
            foreach (var s in Subtitles)
                if (t >= s.from && t < s.to) line = s.line;
            subtitle.text = t >= TBite ? Garble(line, 0.18f + 0.3f * Mathf.Clamp01(tau / 6f)) : line;

            float titleA = Smooth01((t - 28.5f) / 0.9f);
            SetAlpha(title, titleA);
            SetAlpha(titleSub, Smooth01((t - 28.9f) / 0.8f));
            SetAlpha(titleNote, Smooth01((t - 29.3f) / 0.5f) * (Mathf.Repeat(t, 0.9f) < 0.65f ? 1f : 0.35f));
        }

        string Garble(string line, float amount)
        {
            if (line.Length == 0) return line;
            var rng = new System.Random(Mathf.FloorToInt(t * 14f));
            var chars = line.ToCharArray();
            const string noise = "▒░▓#*/";
            for (int i = 0; i < chars.Length; i++)
                if (rng.NextDouble() < amount) chars[i] = noise[rng.Next(noise.Length)];
            return new string(chars);
        }

        static void SetAlpha(Graphic g, float a)
        {
            var c = g.color;
            c.a = a;
            g.color = c;
        }

        // ------------------------------------------------------------------ 音

        void BuildAudio()
        {
            drone = NewSource("Drone", true);
            alarm = NewSource("Alarm", true);
            sfx = NewSource("SFX", false);
            heart = NewSource("Heart", false);

            drone.clip = CinematicAudio.Drone();
            alarm.clip = CinematicAudio.Alarm();
            drone.Play();
            alarm.Play();

            clipHeart = CinematicAudio.Heartbeat();
            clipPing = CinematicAudio.Ping(false);
            clipPingNear = CinematicAudio.Ping(true);
            clipBraam = CinematicAudio.Braam(43.65f, 3.2f);
            clipBraamLow = CinematicAudio.Braam(36.7f, 4f);
            clipWhoosh = CinematicAudio.Whoosh(2.6f);
            clipCreak = CinematicAudio.Creak(1.8f);
            clipScreech = CinematicAudio.Screech(TBite - 17f);
            clipRush = CinematicAudio.Rush(TBite - 17.2f);
            clipImpact = CinematicAudio.Impact();
            clipSparks = CinematicAudio.Sparks(0.6f, 21);
            clipSparksBig = CinematicAudio.Sparks(1.2f, 22);
            clipDrag = CinematicAudio.DragRumble(6.5f);
            clipFinal = CinematicAudio.FinalHit();
        }

        AudioSource NewSource(string name, bool loop)
        {
            var src = new GameObject(name).AddComponent<AudioSource>();
            src.transform.SetParent(transform, false);
            src.loop = loop;
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.volume = loop ? 0f : 1f;
            return src;
        }

        void BuildEvents()
        {
            void At(float time, Action a) => events.Add((time, a));
            void Sfx(float time, Func<AudioClip> clip, float volume) => At(time, () => sfx.PlayOneShot(clip(), volume));

            Sfx(0.2f, () => clipBraamLow, 0.7f);
            Sfx(1.2f, () => clipPing, 0.45f);
            Sfx(3.6f, () => clipPing, 0.45f);
            Sfx(5.0f, () => clipPing, 0.55f);
            Sfx(5.4f, () => clipWhoosh, 0.8f);
            Sfx(8.3f, () => clipCreak, 0.8f);
            Sfx(8.5f, () => clipSparks, 0.35f);
            Sfx(11.1f, () => clipBraamLow, 0.6f);
            Sfx(11.6f, () => clipWhoosh, 0.5f);
            Sfx(13.9f, () => clipWhoosh, 1f);
            Sfx(15.4f, () => clipPingNear, 0.6f);
            Sfx(15.5f, () => clipSparks, 0.3f);
            Sfx(17.0f, () => clipScreech, 0.55f);
            Sfx(17.2f, () => clipRush, 1f);
            Sfx(TBite, () => clipImpact, 1f);
            Sfx(TBite, () => clipBraam, 0.9f);
            At(TBite, () => { if (bubbleBurst != null) { bubbleBurst.transform.position = Vector3.Lerp(sub.position, shark.position, 0.3f); bubbleBurst.Emit(220); } });
            Sfx(TBite + 0.3f, () => clipSparks, 0.6f);
            Sfx(TBite + 1.2f, () => clipCreak, 0.9f);
            Sfx(22.6f, () => clipSparks, 0.5f);
            Sfx(23.3f, () => clipDrag, 0.9f);
            Sfx(24.8f, () => clipCreak, 0.8f);
            Sfx(25.6f, () => clipSparks, 0.6f);
            Sfx(26.35f, () => clipSparksBig, 0.8f);
            At(26.4f, () => { if (bubbleBurst != null) { bubbleBurst.transform.position = sub.position; bubbleBurst.Emit(90); } });
            Sfx(28.45f, () => clipFinal, 1f);
            events.Sort((a, b) => a.time.CompareTo(b.time));
        }

        void FireEvents(float now)
        {
            while (nextEvent < events.Count && events[nextEvent].time <= now)
            {
                events[nextEvent].action();
                nextEvent++;
            }
        }

        void UpdateAudio(float now)
        {
            float dt = Time.deltaTime;

            // うなり: 静寂の直前でふっと消え、突進から一気に高まる
            float droneTarget = now < 16.3f ? Mathf.Lerp(0.35f, 0.7f, Smooth01((now - 10f) / 5f))
                              : now < 17f ? 0.08f
                              : now < 28.4f ? 0.9f : 0f;
            droneTarget *= Smooth01(now / 2f);
            drone.volume = Mathf.MoveTowards(drone.volume, droneTarget, dt * (now > 16.2f && now < 16.6f ? 3f : 0.8f));
            drone.pitch = Mathf.Lerp(1f, 0.82f, Smooth01((now - TBite) / 8f));

            // 警報: 噛まれてからは途切れ途切れになり、ライトと一緒に止まる
            float alarmTarget = now >= 9.6f && now < 16.3f ? 0.2f
                              : now >= 17f && now < TBite ? 0.28f
                              : now >= TBite && now < 26.4f ? (Mathf.PerlinNoise(now * 9f, 2f) > 0.4f ? 0.3f : 0.02f)
                              : 0f;
            alarm.volume = Mathf.MoveTowards(alarm.volume, alarmTarget, dt * 2.5f);
            alarm.pitch = now >= TBite ? 0.94f : 1f;

            // 心音: だんだん速くなり、静寂の瞬間に止まる。噛まれてからは早鐘を打つ
            bool beating = (now >= 2.5f && now < 16.3f) || (now >= TBite + 0.8f && now < 27.8f);
            if (beating && now >= nextBeat)
            {
                float period = now < TBite ? Mathf.Lerp(1.05f, 0.5f, Smooth01((now - 2.5f) / 13.8f)) : 0.4f;
                float vol = now < TBite ? Mathf.Lerp(0.35f, 0.8f, Smooth01((now - 2.5f) / 13.8f)) : 0.7f;
                heart.PlayOneShot(clipHeart, vol);
                lastBeat = now;
                nextBeat = now + period;
            }
            else if (!beating && now >= nextBeat) nextBeat = now;
        }
    }
}
