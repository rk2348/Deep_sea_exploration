using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeepSea
{
    /// <summary>
    /// アトラクションモードの進行役。潜水艇を決まったコースに沿って自動で運び、
    /// 場面ごとにナビゲーターの案内・BGM・演出を出す。乗客は見回して、気になるものをスキャンするだけでよい。
    ///
    /// コース (約 4 分): サンゴ礁 → 熱帯魚 → ケルプの森 → シュモクザメ → 沈没船と宝箱 → 沈没した潜水艦
    ///         → 深海 (ホホジロザメ・発光クラゲ) → 海底神殿と巨影 → 緊急浮上 → 海底基地へ帰還
    /// 巨大ザメ: 潜水艦のあとで影が横切り、深海・神殿からの帰り・浮上中の 3 回襲ってきて、最後にもう一度だけ横切って去る。
    ///
    /// コースの高さは出発時に地形と障害物から決めるので、シーンを作り直さなくても動く。
    ///
    /// 係員用のキーボード操作 (動作確認・調整用):
    /// ・Tab を押している間 → 早送り
    /// ・PageDown / PageUp → 次 / 前の見どころへジャンプ (スキャンの記録や船体のダメージは元に戻らない)
    /// </summary>
    public class RideDirector : MonoBehaviour
    {
        public GameManager game;
        [Tooltip("巨大ザメ (未設定ならシーンから探す)")] public SharkAttack shark;
        public RideMusic music;

        [Header("走行")]
        [Tooltip("全体の速さの倍率")] public float speedScale = 1f;
        [Tooltip("加減速のなめらかさ (m/s²)")] public float acceleration = 1.8f;
        [Tooltip("旋回の速さの上限 (度/秒)。VR 酔いを抑えるため控えめにする")] public float maxTurnRate = 35f;
        [Tooltip("海底や岩からの最低の高さ (m)")] public float clearance = 3.5f;
        [Tooltip("巨大ザメから逃げるときの速さ (m/s)")] public float escapeSpeed = 12f;
        [Tooltip("Tab を押している間の早送りの倍率")] public float fastForwardScale = 4f;

        /// <summary>コースの通過点。height は海底からの高さ、speed はそこを通るときの速さ (m/s)。</summary>
        readonly struct Stop
        {
            public readonly Vector2 xz;
            public readonly float height, speed;
            /// <summary>指定すると、この名前の発見物の高さ + height を通る (漂う群れなど、海底からの高さで決められないもの)。</summary>
            public readonly string anchor;

            public Stop(float x, float z, float height, float speed, string anchor = null)
            {
                xz = new Vector2(x, z);
                this.height = height;
                this.speed = speed;
                this.anchor = anchor;
            }
        }

        // 見どころでは遅く、移動区間では速く。座標は DeepSeaSetup の配置に合わせてある
        const int Reef = 1, BrainCoral = 2, FishSchool = 4, Kelp = 6, Descent = 7, Hammerhead = 8, Wreck = 9, Chest = 10,
                  SunkenSub = 12, Abyss = 13, GreatWhite = 14, Jellyfish = 16, TempleApproach = 17, Temple = 18, TurnBack = 19,
                  Ambush = 20, Escape = 21, Shaken = 22, LastScare = 23, Homecoming = 24, Docking = 25;

        static readonly Stop[] Stops =
        {
            new Stop(0f, -262f, 11f, 2.2f),      //  0 出発 (実際は艇の現在位置から始める)。あいさつの間はゆっくり
            new Stop(4f, -238f, 8f, 2.6f),       //  1 サンゴ礁
            new Stop(24f, -214f, 6f, 3f),        //  2 ブレインコーラル
            new Stop(-18f, -196f, 9f, 6.5f),
            new Stop(-52f, -182f, 10f, 4.5f),    //  4 熱帯魚の群れ
            new Stop(8f, -166f, 10f, 8.5f),
            new Stop(62f, -152f, 10f, 5f),       //  6 ケルプの森
            new Stop(62f, -100f, 13f, 8.5f),     //  7 潜航開始
            new Stop(30f, -68f, 15f, 5.5f),      //  8 シュモクザメ
            new Stop(-30f, -40f, 9f, 6f),        //  9 沈没船
            new Stop(-22f, -4f, 4.5f, 4f),       // 10 宝箱 (海底が見えるよう低く)
            new Stop(22f, 28f, 12f, 8f),
            new Stop(62f, 42f, 10f, 4.5f),       // 12 沈没した潜水艦 → 影が横切る
            new Stop(58f, 100f, 16f, 8f),        // 13 深海へ
            new Stop(-2f, 158f, 20f, 5.5f),      // 14 ホホジロザメ → 1 回目の襲撃
            new Stop(42f, 204f, 30f, 6.5f),
            new Stop(56f, 228f, -2f, 3.5f, "発光クラゲの群れ"), // 16
            new Stop(26f, 256f, 22f, 5.5f),      // 17 神殿が見えてくる
            new Stop(8f, 274f, 14f, 1.8f),       // 18 海底神殿 (ゆっくり通って見上げる)
            new Stop(-30f, 268f, 18f, 4.5f),     // 19 引き返す
            new Stop(-46f, 214f, 30f, 5f),       // 20 2 回目の襲撃
            new Stop(-70f, 150f, 36f, 7f),       // 21 緊急浮上
            new Stop(-98f, 20f, 30f, 12f),       // 22 → 3 回目の襲撃 (先回り)
            new Stop(-88f, -110f, 22f, 12f),     // 23 → 最後にもう一度横切る
            new Stop(-30f, -205f, 14f, 8f),      // 24 基地が見えてくる
            new Stop(-8f, -236f, 12f, 5f),
            new Stop(-22f, -258f, 11f, 1f),      // 26 到着
        };

        /// <summary>
        /// コースの通過点 (水平位置・海底からの高さ・速さ)。シーン生成時に、コース沿いへ生き物を置くのに使う。
        /// 発見物の高さを基準にする通過点は含めない。
        /// </summary>
        public static (Vector2 xz, float height, float speed)[] Course
        {
            get
            {
                var course = new List<(Vector2, float, float)>();
                foreach (Stop s in Stops)
                    if (s.anchor == null) course.Add((s.xz, s.height, s.speed));
                return course.ToArray();
            }
        }

        // 係員がジャンプできる見どころ。それぞれの通過点の少し手前 (案内が始まる前) から再開する
        static readonly (int stop, string name)[] Scenes =
        {
            (0, "出発"), (FishSchool, "熱帯魚の群れ"), (Kelp, "ケルプの森"), (Hammerhead, "シュモクザメ"), (Wreck, "沈没船"),
            (SunkenSub, "沈没した潜水艦"), (GreatWhite, "ホホジロザメ"), (Jellyfish, "発光クラゲ"), (Temple, "海底神殿"),
            (Ambush, "帰り道の襲撃"), (Shaken, "緊急浮上"), (Homecoming, "基地へ帰還"),
        };
        const float SceneLead = 45f;

        const int SamplesPerSegment = 16;

        // コース (折れ線に細分したもの) と、各点までの道のり
        Vector3[] points;
        float[] lengths;
        float[] stopDistance;
        float total;

        bool running, arrived;
        float distance, speed, yaw, yawVelocity;
        float escapeUntil = -1f;

        readonly List<(float distance, Action action)> cues = new List<(float, Action)>();
        int nextCue;

        // ナビゲーターの案内 (字幕)
        readonly Queue<string> lines = new Queue<string>();
        float lineStart = -100f, lineDuration;

        // 巨大ザメ
        float summonUntil, flybyUntil, nextSummon;
        bool attacking, bitten;
        string biteLine;
        int escapeToStop;
        RideMusic.Mood calmMood;
        SharkAttack.AlertLevel lastAlert;

        ParticleSystem sparkles;
        Light[] templeGlows;
        float[] templeGlowBase;
        readonly RaycastHit[] hits = new RaycastHit[16];

        /// <summary>いま表示する案内。</summary>
        public string Caption { get; private set; } = "";
        public float CaptionAlpha
        {
            get
            {
                float age = Time.time - lineStart;
                return Mathf.Clamp01(age / 0.4f) * Mathf.Clamp01((lineDuration - age) / 0.8f);
            }
        }
        /// <summary>コースの進み具合 (0..1)。</summary>
        public float Progress => total > 0f ? Mathf.Clamp01(distance / total) : 0f;
        /// <summary>係員が早送り中。</summary>
        public bool FastForward { get; private set; }

        void Awake()
        {
            if (music == null) music = GetComponent<RideMusic>();
            if (music == null) music = gameObject.AddComponent<RideMusic>();
        }

        /// <summary>出発。GameManager が開始時に呼ぶ。</summary>
        public void Begin()
        {
            if (running) return;
            if (shark == null) shark = FindAnyObjectByType<SharkAttack>();
            if (shark != null) shark.scripted = true;

            BuildTrack();
            BuildCues();
            BuildSparkles();

            yaw = game.sub.transform.eulerAngles.y;
            game.sub.EnterRails();
            running = true;
        }

        // ------------------------------------------------------------------ コース

        void BuildTrack()
        {
            var sub = game.sub;
            var self = sub.GetComponent<Rigidbody>();
            float top = sub.surfaceLimit - 3f;

            var control = new Vector3[Stops.Length];
            for (int i = 0; i < Stops.Length; i++)
            {
                Stop s = Stops[i];
                float y = GroundAt(s.xz.x, s.xz.y) + s.height;
                if (s.anchor != null)
                {
                    foreach (var t in ScanTarget.All)
                        if (t.displayName == s.anchor) y = t.Position.y + s.height;
                }
                control[i] = new Vector3(s.xz.x, Mathf.Min(y, top), s.xz.y);
            }
            control[0] = sub.transform.position;

            // 通過点をなめらかにつなぐ (Catmull-Rom)
            int last = Stops.Length - 1;
            int count = last * SamplesPerSegment + 1;
            points = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                int seg = Mathf.Min(i / SamplesPerSegment, last - 1);
                float t = (float)(i - seg * SamplesPerSegment) / SamplesPerSegment;
                points[i] = CatmullRom(control[Mathf.Max(seg - 1, 0)], control[seg], control[seg + 1], control[Mathf.Min(seg + 2, last)], t);
            }

            // 高さ: 海底や岩に近づきすぎるところだけ持ち上げる。持ち上げ量は前後に広げてならし、急な上下を避ける
            var floor = new float[count];
            var lift = new float[count];
            for (int i = 0; i < count; i++)
            {
                floor[i] = Mathf.Min(ObstacleTop(points[i], top, self) + clearance, top);
                lift[i] = Mathf.Max(0f, floor[i] - points[i].y);
            }
            lift = Smooth(Smooth(Spread(lift, 12), 6), 6);
            for (int i = 0; i < count; i++)
            {
                float y = Mathf.Min(Mathf.Max(points[i].y + lift[i], floor[i]), top);
                // 出発点は艇の現在位置からずれないようにする
                points[i].y = Mathf.Lerp(control[0].y, y, Mathf.Clamp01((float)i / SamplesPerSegment));
            }

            lengths = new float[count];
            for (int i = 1; i < count; i++)
                lengths[i] = lengths[i - 1] + Vector3.Distance(points[i - 1], points[i]);
            total = lengths[count - 1];

            stopDistance = new float[Stops.Length];
            for (int i = 0; i < Stops.Length; i++) stopDistance[i] = lengths[i * SamplesPerSegment];
        }

        static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
        }

        /// <summary>各点を、前後 window 個の中の最大値にする。</summary>
        static float[] Spread(float[] values, int window)
        {
            var result = new float[values.Length];
            for (int i = 0; i < values.Length; i++)
                for (int k = Mathf.Max(0, i - window); k <= Mathf.Min(values.Length - 1, i + window); k++)
                    result[i] = Mathf.Max(result[i], values[k]);
            return result;
        }

        static float[] Smooth(float[] values, int window)
        {
            var result = new float[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                float sum = 0f;
                int n = 0;
                for (int k = Mathf.Max(0, i - window); k <= Mathf.Min(values.Length - 1, i + window); k++, n++) sum += values[k];
                result[i] = sum / n;
            }
            return result;
        }

        static float GroundAt(float x, float z)
        {
            var terrain = Terrain.activeTerrain;
            if (terrain == null) return -300f;
            return terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y;
        }

        /// <summary>その地点の真下にある、いちばん高い海底・岩・建物の高さ。泳ぎ回る生き物と自分は数えない。</summary>
        float ObstacleTop(Vector3 p, float top, Rigidbody self)
        {
            float best = GroundAt(p.x, p.z);
            const float radius = 2.5f;
            int n = Physics.SphereCastNonAlloc(new Vector3(p.x, top, p.z), radius, Vector3.down, hits, top - best, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.distance <= 0f || hit.rigidbody == self && self != null) continue;
                if (hit.collider.GetComponentInParent<Swimmer>() != null || hit.collider.GetComponentInParent<SharkAttack>() != null) continue;
                best = Mathf.Max(best, hit.point.y);
            }
            return best;
        }

        Vector3 PointAt(float d)
        {
            d = Mathf.Clamp(d, 0f, total);
            int lo = 0, hi = lengths.Length - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (lengths[mid] <= d) lo = mid; else hi = mid;
            }
            float span = lengths[hi] - lengths[lo];
            return Vector3.Lerp(points[lo], points[hi], span > 1e-5f ? (d - lengths[lo]) / span : 0f);
        }

        float TargetSpeed(float d)
        {
            int k = 0;
            while (k < Stops.Length - 2 && stopDistance[k + 1] <= d) k++;
            float u = Mathf.InverseLerp(stopDistance[k], stopDistance[k + 1], d);
            float v = Mathf.Lerp(Stops[k].speed, Stops[k + 1].speed, Mathf.SmoothStep(0f, 1f, u));
            if (d < escapeUntil) v = Mathf.Max(v, escapeSpeed);
            // 終点の手前で止まってしまわないよう、最後まで少しだけ進み続ける
            return Mathf.Max(1f, v * speedScale);
        }

        void FixedUpdate()
        {
            if (!running) return;
            float dt = Time.fixedDeltaTime;

            bool moving = game.Playing && distance < total;
            float target = moving ? TargetSpeed(distance) : 0f;
            speed = Mathf.MoveTowards(speed, target, acceleration * (target < speed ? 2f : 1f) * dt);
            distance = Mathf.Min(total, distance + speed * dt);
            if (distance >= total) speed = 0f;

            Vector3 pos = PointAt(distance);
            Vector3 ahead = PointAt(distance + 6f) - pos;
            ahead.y = 0f;
            if (ahead.sqrMagnitude > 0.01f)
            {
                float targetYaw = Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg;
                yaw = Mathf.SmoothDampAngle(yaw, targetYaw, ref yawVelocity, 1.2f, maxTurnRate, dt);
            }
            // わずかな上下のゆらぎ (水中の浮遊感)
            pos.y += Mathf.Sin(Time.time * 0.7f) * 0.12f * Mathf.Clamp01(distance / 5f);
            game.sub.MoveOnRails(pos, Quaternion.Euler(0f, yaw, 0f), speed);
        }

        // ------------------------------------------------------------------ 演出

        void At(int stop, float offset, Action action) => cues.Add((stopDistance[stop] + offset, action));

        void BuildCues()
        {
            cues.Clear();
            nextCue = 0;
            string scanButton = VRRig.IsVR ? "右トリガー" : "左クリック";

            At(0, 0f, () =>
            {
                music.SetMood(RideMusic.Mood.Wonder);
                Say("ようこそ、深海探査艇アビスへ！ わたしはナビゲーターのマリンです。",
                    $"艇は自動で進みます。気になるものは、照準を合わせて{scanButton}長押しでスキャン！",
                    "まわりを泳ぐ魚たちも、スキャンした数が、そのまま点数になりますよ。");
            });
            // 海底のものは近づくと船体の陰に隠れるので、遠いうちに案内する
            At(Reef, -4f, () => Say("ためしに、前方の丸いサンゴ「ブレインコーラル」をスキャンしてみましょう！"));
            At(FishSchool, -22f, () => Say("前方に熱帯魚の群れです！ みんなで泳いで、身を守っているんですね。"));
            At(Kelp, -30f, () => Say("この先はジャイアントケルプの森。海の中にも森があるんです。"));
            At(Descent, -10f, () =>
            {
                game.sub.SetLights(true);
                game.sfx.PlayClick();
                Say("ここから少しずつ深くもぐります。ライトを点灯しますね。");
            });
            At(Hammerhead, -25f, () => Say("あっ、シュモクザメです！ おとなしいサメなので、ご安心を。"));
            At(Wreck, -30f, () => Say("前方に大きな影…… 沈没船です！ 数百年前の帆船のようですね。"));
            At(Chest, -24f, () => Say("左下で何かが光っています。もしかして…… 宝箱！？"));
            At(SunkenSub, -40f, () =>
            {
                music.SetMood(RideMusic.Mood.Mystery);
                Say("あれは…… 消息を絶った潜水艦。船体に、大きな傷あとが……。");
            });
            At(SunkenSub, -6f, () =>
            {
                StartCoroutine(FlickerLights(2f));
                Say("……おかしいですね。ライトの調子が。");
            });
            // 気配: ライトが戻った直後、目の前を巨大な影が横切る
            At(SunkenSub, 12f, () => Shadow("今…… 目の前を、何か大きな影が横切りませんでしたか？"));
            At(Abyss, -10f, () => Say("この先は、太陽の光がとどかない深海です。どうか席を立たずに。"));
            At(GreatWhite, -30f, () => Say("左前方にホホジロザメ！ 海の王者…… のはずですが、何かにおびえています。"));
            // 1 回目: 深海に入ったところで正面から
            At(GreatWhite, 5f, () => Attack("ソナーに巨大な反応！ ホホジロザメより、ずっと大きい……！",
                "船体に損傷！ このまま神殿の陰へ逃げこみます！", -1, RideMusic.Mood.Mystery));
            At(Jellyfish, -12f, () =>
            {
                Say("……行ったようです。見てください、発光クラゲの群れ。深海の星空みたいですね。");
                if (Find("発光クラゲの群れ", out Vector3 p))
                    Sparkle(p, 14f, 220, 0.25f, new Color(0.4f, 0.9f, 1f), new Color(1f, 0.6f, 0.95f));
            });
            At(TempleApproach, -8f, () =>
            {
                // 神殿の前で見上げるころに、巨影がちょうど頭上を通るようにしておく
                foreach (var t in ScanTarget.All)
                    if (t.displayName == "深海の巨影" && t.TryGetComponent(out Swimmer swimmer))
                        swimmer.ArriveNear(points[Temple * SamplesPerSegment], 14f);
                game.sfx.PlayPing();
                Say("ソナーに大きな建造物の反応……。こんな深さに、いったい何が？");
            });
            At(Temple, -16f, () =>
            {
                Say("海底神殿です……！ だれが、何のために築いたのでしょう。",
                    "上を見て！ 巨大な影が…… 神殿を守っているのでしょうか。");
                StartCoroutine(AwakenTemple(16f));
            });
            At(TurnBack, -6f, () => Say("そろそろ引き返しましょう。そっと、静かに……。"));
            // 2 回目: 神殿からの帰り道。噛まれたら全速で浮上する
            At(Ambush, -6f, () => Attack("待ってください。さっきの反応です！ まっすぐこちらへ……！",
                "緊急浮上！ 全速力で基地へ戻ります。しっかりつかまって！", Shaken, RideMusic.Mood.Danger));
            At(Escape, -20f, () =>
            {
                escapeUntil = stopDistance[Shaken];
                if (!bitten) Urgent("今のうちに浮上しましょう。全速力で基地へ戻ります！");
            });
            At(Shaken, 0f, () =>
            {
                music.SetMood(RideMusic.Mood.Mystery);
                Say("……反応が消えました。振り切った、でしょうか？");
            });
            // 3 回目: 逃げる先に回りこまれる
            At(Shaken, 45f, () => Attack("前方に反応！ 先回りされました！",
                "まだ追ってきます！ あと少しで浅瀬です、がんばって！", LastScare, RideMusic.Mood.Danger));
            // 最後のひと脅かし: 浅瀬の手前でもう一度だけ横切り、深みへ帰っていく
            At(LastScare, 50f, () => Shadow("まだいます！ 目の前を……！"));
            At(Homecoming, -8f, () =>
            {
                music.SetMood(RideMusic.Mood.Finale);
                Say("……深いほうへ帰っていきました。今度こそ、振り切りましたよ！");
            });
            At(Homecoming, 22f, () =>
            {
                Say("海底基地が見えてきました。夜光虫たちがお出迎えです！");
                StartCoroutine(Celebrate(18f));
            });
            At(Docking, 0f, () => Say("本日の深海ツアーはここまで。またのご乗艇をお待ちしています！"));

            cues.Sort((a, b) => a.distance.CompareTo(b.distance));
        }

        void Say(params string[] text)
        {
            foreach (string line in text) lines.Enqueue(line);
        }

        /// <summary>
        /// 待っている案内を捨てて、緊急の案内をすぐに出す。字幕の場所は巨大ザメの警告パネルが使うので、
        /// 視界の下のメッセージ欄に出す。
        /// </summary>
        void Urgent(string text)
        {
            lines.Clear();
            lineDuration = 0f;
            game.ShowMessage(text);
        }

        /// <summary>
        /// 巨大ザメに正面から襲わせる。噛まれたら onBite を案内し、escapeTo の通過点まで全速で逃げる (-1 なら速さはそのまま)。
        /// サメが去ったあとの BGM は after にする。
        /// </summary>
        void Attack(string warning, string onBite, int escapeTo, RideMusic.Mood after)
        {
            if (shark == null) return;
            music.SetMood(RideMusic.Mood.Danger);
            game.sfx.PlayPing();
            Urgent(warning);
            biteLine = onBite;
            escapeToStop = escapeTo;
            calmMood = after;
            attacking = true;
            bitten = false;
            summonUntil = Time.time + 10f;
        }

        /// <summary>巨大ザメに目の前を横切らせる (襲ってはこない)。</summary>
        void Shadow(string line)
        {
            if (shark == null) return;
            Urgent(line);
            flybyUntil = Time.time + 4f;
        }

        void Update()
        {
            if (!running) return;
            UpdateOperatorKeys();

            while (nextCue < cues.Count && cues[nextCue].distance <= distance)
                cues[nextCue++].action();

            if (lines.Count > 0 && Time.time - lineStart >= lineDuration)
            {
                Caption = lines.Dequeue();
                lineStart = Time.time;
                lineDuration = Mathf.Clamp(2.5f + Caption.Length * 0.11f, 4.5f, 9f);
            }

            UpdateShark();

            if (!arrived && distance >= total && game.Playing)
            {
                arrived = true;
                StartCoroutine(Arrive());
            }
        }

        // ------------------------------------------------------------------ 係員の操作

        void UpdateOperatorKeys()
        {
            var kb = Keyboard.current;
            bool fast = kb != null && game.Playing && kb.tabKey.isPressed;
            if (fast != FastForward)
            {
                FastForward = fast;
                Time.timeScale = fast ? fastForwardScale : 1f;
            }
            if (kb == null || !game.Playing) return;

            if (kb.pageDownKey.wasPressedThisFrame)
            {
                foreach (var (stop, name) in Scenes)
                {
                    if (SceneStart(stop) <= distance + 1f) continue;
                    JumpTo(SceneStart(stop), name);
                    break;
                }
            }
            else if (kb.pageUpKey.wasPressedThisFrame)
            {
                // 場面に入ってすぐなら 1 つ前へ、しばらく進んでいたらその場面の頭へ戻る
                for (int i = Scenes.Length - 1; i >= 0; i--)
                {
                    if (i > 0 && SceneStart(Scenes[i].stop) >= distance - 15f) continue;
                    JumpTo(SceneStart(Scenes[i].stop), Scenes[i].name);
                    break;
                }
            }
        }

        float SceneStart(int stop) => Mathf.Max(0f, stopDistance[stop] - SceneLead);

        /// <summary>
        /// コース上の道のり d へ飛び、そこから演出をやり直す。進行中の演出と巨大ザメは打ち切り、
        /// ライトと BGM はその地点に合った状態にする。スキャンの記録や船体のダメージはそのまま。
        /// </summary>
        void JumpTo(float d, string sceneName)
        {
            StopAllCoroutines();
            ResetTempleGlows();
            if (shark != null) shark.Dismiss();
            attacking = bitten = arrived = false;
            summonUntil = flybyUntil = 0f;
            escapeUntil = -1f;
            lastAlert = SharkAttack.AlertLevel.None;
            lines.Clear();
            lineDuration = 0f;

            distance = d;
            speed = TargetSpeed(d);
            Vector3 pos = PointAt(d);
            Vector3 ahead = PointAt(d + 6f) - pos;
            yaw = Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg;
            yawVelocity = 0f;
            game.sub.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            nextCue = 0;
            while (nextCue < cues.Count && cues[nextCue].distance < d) nextCue++;

            game.sub.SetLights(d > stopDistance[Descent] - 10f);
            music.SetMood(d <= stopDistance[SunkenSub] - 40f ? RideMusic.Mood.Wonder
                        : d <= stopDistance[Homecoming] - 8f ? RideMusic.Mood.Mystery
                        : RideMusic.Mood.Finale);
            game.ShowMessage($"係員操作: 「{sceneName}」へ移動");
        }

        void OnDisable()
        {
            // 早送りのままシーンを読み直しても、速さが残らないようにする
            if (FastForward) Time.timeScale = 1f;
            FastForward = false;
        }

        // ------------------------------------------------------------------ 巨大ザメ

        void UpdateShark()
        {
            if (shark == null || !game.Playing) return;

            // 前の出番が終わっていなかったり、正面が地形でふさがっていたりすると出てこられないので、進みながら少しずつ試す
            if (!shark.Active && Time.time >= nextSummon)
            {
                if (Time.time < flybyUntil)
                {
                    nextSummon = Time.time + 0.5f;
                    if (shark.Flyby()) flybyUntil = 0f;
                }
                else if (Time.time < summonUntil)
                {
                    nextSummon = Time.time + 1f;
                    if (shark.Summon()) summonUntil = 0f;
                }
            }

            var alert = shark.Alert;
            if (alert == SharkAttack.AlertLevel.Impact && lastAlert != alert)
            {
                bitten = true;
                if (escapeToStop >= 0) escapeUntil = stopDistance[escapeToStop];
                Urgent(biteLine);
            }
            lastAlert = alert;

            // 襲撃が終わったら (または出てこられないまま時間切れになったら) BGM を戻す
            if (attacking && !shark.Active && Time.time >= summonUntil)
            {
                attacking = false;
                music.SetMood(calmMood);
            }
        }

        IEnumerator FlickerLights(float seconds)
        {
            var sub = game.sub;
            float end = Time.time + seconds;
            while (Time.time < end && game.Playing)
            {
                sub.SetLights(!sub.LightsOn);
                yield return new WaitForSeconds(UnityEngine.Random.Range(0.05f, 0.25f));
            }
            sub.SetLights(true);
        }

        /// <summary>神殿の明かりがゆっくり脈打ち、光の粒が立ちのぼる。</summary>
        IEnumerator AwakenTemple(float seconds)
        {
            if (templeGlows == null)
            {
                var found = new List<Light>();
                foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.name == "Temple Glow") found.Add(l);
                templeGlows = found.ToArray();
                templeGlowBase = new float[templeGlows.Length];
                for (int i = 0; i < templeGlows.Length; i++) templeGlowBase[i] = templeGlows[i].intensity;
            }
            var glows = templeGlows;
            var baseIntensity = templeGlowBase;

            bool hasCenter = Find("海底神殿", out Vector3 center);
            float start = Time.time, nextBurst = 0f;
            while (Time.time - start < seconds)
            {
                float t = Time.time - start;
                float swell = Mathf.Sin(Mathf.PI * t / seconds);
                float pulse = 0.5f - 0.5f * Mathf.Cos(t * 1.6f);
                for (int i = 0; i < glows.Length; i++)
                    if (glows[i] != null) glows[i].intensity = baseIntensity[i] * (1f + swell * (0.6f + 1.8f * pulse));
                if (hasCenter && t >= nextBurst)
                {
                    nextBurst = t + 1.5f;
                    Sparkle(center, 26f, 90, 0.5f, new Color(0.3f, 0.9f, 1f), new Color(0.7f, 1f, 0.8f));
                }
                yield return null;
            }
            ResetTempleGlows();
        }

        void ResetTempleGlows()
        {
            if (templeGlows == null) return;
            for (int i = 0; i < templeGlows.Length; i++)
                if (templeGlows[i] != null) templeGlows[i].intensity = templeGlowBase[i];
        }

        /// <summary>フィナーレ: 艇の進む先に、色とりどりの光の粒を次々に咲かせる。</summary>
        IEnumerator Celebrate(float seconds)
        {
            Color[] palette =
            {
                new Color(1f, 0.85f, 0.3f), new Color(0.4f, 1f, 0.9f), new Color(1f, 0.5f, 0.8f), new Color(0.6f, 0.7f, 1f),
            };
            float end = Time.time + seconds;
            int k = 0;
            while (Time.time < end && game.Playing)
            {
                Transform sub = game.sub.transform;
                Vector3 center = sub.position + sub.forward * UnityEngine.Random.Range(8f, 16f)
                               + sub.right * UnityEngine.Random.Range(-9f, 9f) + Vector3.up * UnityEngine.Random.Range(0f, 5f);
                Sparkle(center, 3.5f, 70, 0.14f, palette[k % palette.Length], palette[(k + 1) % palette.Length]);
                k++;
                yield return new WaitForSeconds(0.55f);
            }
        }

        IEnumerator Arrive()
        {
            yield return new WaitForSeconds(3f);
            music.SetMood(RideMusic.Mood.Wonder);
            game.CompleteRide();
        }

        bool Find(string displayName, out Vector3 position)
        {
            foreach (var t in ScanTarget.All)
            {
                if (t.displayName != displayName) continue;
                position = t.Position;
                return true;
            }
            position = default;
            return false;
        }

        // ------------------------------------------------------------------ 光の粒

        void BuildSparkles()
        {
            if (sparkles != null) return;
            var scanner = game.sub.GetComponent<Scanner>();
            if (scanner == null || scanner.beamMaterial == null) return;

            var go = new GameObject("Ride Sparkles");
            go.transform.SetParent(transform, false);
            sparkles = go.AddComponent<ParticleSystem>();

            var main = sparkles.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 6.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 1.2f);
            main.gravityModifier = -0.03f; // ゆっくり立ちのぼる
            main.maxParticles = 2500;

            var emission = sparkles.emission;
            emission.enabled = false; // Sparkle() でまとめて出す
            var shape = sparkles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;

            var fade = sparkles.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            // スキャナーのビームと同じシェーダーを使い、丸くぼかした点を貼る
            var material = new Material(scanner.beamMaterial) { name = "Ride Sparkle" };
            material.SetTexture("_BaseMap", SoftDot());
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        static Texture2D SoftDot()
        {
            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float r = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), Vector2.one * size * 0.5f) / (size * 0.5f);
                float a = Mathf.Clamp01(1f - r);
                pixels[y * size + x] = new Color(1f, 1f, 1f, a * a);
            }
            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        /// <summary>center のまわり radius の範囲に、a〜b の色の光の粒を count 個出す。</summary>
        void Sparkle(Vector3 center, float radius, int count, float size, Color a, Color b)
        {
            if (sparkles == null) return;
            sparkles.transform.position = center;
            var shape = sparkles.shape;
            shape.radius = radius;
            var main = sparkles.main;
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size * 1.5f);
            sparkles.Emit(count);
        }
    }
}
