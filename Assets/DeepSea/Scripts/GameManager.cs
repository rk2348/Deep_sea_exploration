using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeepSea
{
    /// <summary>
    /// ゲーム進行: 酸素・船体耐久・発見数の管理と、開始/クリア/ゲームオーバーの切り替え。
    /// 終了時に ScoreKeeper がスコアを記録する。
    /// アトラクションモードでは RideDirector が艇を自動で運び、酸素切れや沈没では終わらない。
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public enum State { Intro, Playing, Won, Lost, Finished }

        public SubmarineController sub;
        public SubInput input;
        public SubAudio sfx;
        public Transform homeBase;
        public ScoreKeeper scores;
        [Tooltip("決まったコースを自動で巡るライド形式にする。オフにすると自由に操縦する探査ゲームになる")] public bool attractionMode = true;
        public RideDirector ride;
        public float baseRadius = 30f;
        [Tooltip("結果画面からタイトルへ自動で戻るまでの秒数 (展示用)")] public float resultReturnTime = 60f;
        [Tooltip("タイトルを飛ばしてすぐ探査を始める (テスト用)")] public bool skipIntro;

        [Header("酸素")]
        [Tooltip("満タンから尽きるまでの秒数 (浅い場所)")] public float oxygenDuration = 540f;
        [Tooltip("深度 300m での消費倍率")] public float deepOxygenMultiplier = 1.6f;
        public float refillRate = 0.12f;

        [Header("船体")]
        public float safeImpactSpeed = 1.5f;
        public float damagePerSpeed = 0.06f;
        [Tooltip("アトラクションモードではこれより下がらない")] public float rideMinHull = 0.35f;

        public State Current { get; private set; } = State.Intro;
        public bool Playing => Current == State.Playing;
        public float Oxygen { get; private set; } = 1f;
        public float Hull { get; private set; } = 1f;
        public int DiscoveredCount { get; private set; }
        public int TotalTargets { get; private set; }
        /// <summary>スキャンした生き物 (おまけ) の数。発見数とは別に数える。</summary>
        public int CreatureCount { get; private set; }
        public int TotalCreatures { get; private set; }
        public float ElapsedTime { get; private set; }
        public bool AtBase { get; private set; }
        public string Message { get; private set; } = "";
        public float MessageAge => Time.time - messageTime;
        public ScanTarget LastDiscovery { get; private set; }
        public string EndReason { get; private set; } = "";
        /// <summary>ライドを最後まで乗り終えた (途中終了ではない)。</summary>
        public bool RideCompleted { get; private set; }
        public float ResultCountdown => Mathf.Max(0f, resultReturnTime - (Time.unscaledTime - endTime));

        float messageTime = -100f;
        float endTime;
        float warnTimer;
        bool lightHintShown;
        string hullFailReason = DefaultHullFailReason;

        const string DefaultHullFailReason = "船体が水圧に耐えきれなかった…";

        void Awake()
        {
            if (scores == null) scores = GetComponent<ScoreKeeper>();
            if (scores == null) scores = gameObject.AddComponent<ScoreKeeper>();
            scores.game = this;

            if (attractionMode)
            {
                if (ride == null) ride = GetComponent<RideDirector>();
                if (ride == null) ride = gameObject.AddComponent<RideDirector>();
                ride.game = this;
            }
        }

        void Start()
        {
            foreach (var t in ScanTarget.All)
            {
                if (t.bonus) TotalCreatures++;
                else TotalTargets++;
            }
            sub.Collided += OnCollided;
            sub.controlsEnabled = false;
            if (skipIntro) Begin();
        }

        public void ShowMessage(string text)
        {
            Message = text;
            messageTime = Time.time;
        }

        void Update()
        {
            switch (Current)
            {
                case State.Intro:
                    if (input.ConfirmPressed || input.ScanPressed) Begin();
                    break;
                case State.Playing:
                    UpdatePlaying();
                    break;
                default:
                    // 終了直後の誤操作を防ぐため少し待ってから受け付け、放置されたら自動でタイトルへ戻る
                    float since = Time.unscaledTime - endTime;
                    if ((since > 2f && input.ConfirmPressed) || since > resultReturnTime)
                        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
                    break;
            }
        }

        void Begin()
        {
            Current = State.Playing;
            if (attractionMode)
            {
                ride.Begin();
                return;
            }
            sub.controlsEnabled = true;
            ShowMessage("探査開始！ ソナーで反応を探そう");
        }

        void UpdatePlaying()
        {
            float dt = Time.deltaTime;
            ElapsedTime += dt;

            if (input.LightsPressed)
            {
                sub.ToggleLights();
                sfx.PlayClick();
            }

            AtBase = homeBase != null && Vector3.Distance(sub.transform.position, homeBase.position) < baseRadius;
            if (AtBase)
            {
                bool wasLow = Oxygen < 0.99f || Hull < 0.99f;
                Oxygen = Mathf.Min(1f, Oxygen + refillRate * dt);
                Hull = Mathf.Min(1f, Hull + refillRate * 0.5f * dt);
                if (wasLow && MessageAge > 3f) ShowMessage("海底基地: 酸素補給・船体修理中…");
            }
            else if (!attractionMode)
            {
                float depthFactor = Mathf.Lerp(1f, deepOxygenMultiplier, Mathf.Clamp01(sub.Depth / 300f));
                Oxygen -= depthFactor / oxygenDuration * dt;
            }

            // ライドでは乗客は操縦しないので、以下の注意・警告・ゲームオーバーは出さない
            if (attractionMode) return;

            if (!lightHintShown && sub.Depth > 70f && !sub.LightsOn)
            {
                lightHintShown = true;
                ShowMessage("暗くなってきた。ライトを点灯しよう (A / L)");
            }

            if (sub.OutOfBounds && MessageAge > 4f)
                ShowMessage("探査区域外です。引き返してください");

            // 残量警告
            if (Oxygen < 0.25f || Hull < 0.25f)
            {
                warnTimer -= dt;
                if (warnTimer <= 0f)
                {
                    warnTimer = Oxygen < 0.1f ? 1.2f : 3f;
                    sfx.PlayWarning();
                    if (MessageAge > 6f)
                        ShowMessage(Oxygen < 0.25f ? "警告: 酸素残量わずか！ 基地へ戻れ" : "警告: 船体損傷！ 基地で修理しよう");
                }
            }

            if (Oxygen <= 0f) Lose("酸素が尽きた…");
            else if (Hull <= 0f) Lose(hullFailReason);
        }

        void OnCollided(float impactSpeed)
        {
            if (!Playing) return;
            sfx.PlayImpact(Mathf.Clamp01(impactSpeed / 6f));
            if (impactSpeed <= safeImpactSpeed) return;
            Hull = Mathf.Max(0f, Hull - (impactSpeed - safeImpactSpeed) * damagePerSpeed);
            hullFailReason = DefaultHullFailReason;
            ShowMessage($"衝突！ 船体耐久 {Hull * 100f:0}%");
        }

        /// <summary>巨大ザメに噛みつかれた。</summary>
        public void SharkBite(float damage)
        {
            if (!Playing) return;
            Hull = Mathf.Max(attractionMode ? rideMinHull : 0f, Hull - damage);
            hullFailReason = "巨大ザメに船体を食い破られた…";
            sfx.PlaySharkBite();
            ShowMessage($"巨大ザメに噛みつかれた！ 船体耐久 {Hull * 100f:0}%");
        }

        public void Discover(ScanTarget target)
        {
            if (!Playing || target.Discovered) return;
            target.MarkDiscovered();
            if (target.bonus)
            {
                CreatureCount++;
                sfx.PlayDiscover();
                ShowMessage($"スキャン成功！【{target.displayName}】\n{target.description}");
                return;
            }
            LastDiscovery = target;
            DiscoveredCount++;
            sfx.PlayDiscover();
            ShowMessage($"新発見！【{target.displayName}】\n{target.description}");

            if (DiscoveredCount < TotalTargets) return;
            if (attractionMode) ShowMessage($"【{target.displayName}】\nすべての発見物を記録した！ あとは無事に帰るだけ");
            else Win();
        }

        /// <summary>ライドが基地に帰り着いた。全部見つけていればクリア扱い。</summary>
        public void CompleteRide()
        {
            if (!Playing) return;
            RideCompleted = true;
            bool all = DiscoveredCount >= TotalTargets;
            End(all ? State.Won : State.Finished, all ? "クリア" : "帰還");
            sfx.PlayDiscover();
        }

        void Win()
        {
            End(State.Won, "クリア");
            sfx.PlayDiscover();
        }

        void Lose(string reason)
        {
            Oxygen = Mathf.Max(0f, Oxygen);
            ShowMessage(reason);
            End(State.Lost, reason);
            sfx.PlayImpact(1f);
        }

        /// <summary>係員の操作 (Esc) で探査を途中で終える。その時点のスコアで記録する。</summary>
        public void EndEarly()
        {
            if (!Playing) return;
            End(State.Finished, "途中終了");
            sfx.PlayClick();
        }

        void End(State state, string reason)
        {
            Current = state;
            EndReason = reason;
            endTime = Time.unscaledTime;
            sub.controlsEnabled = false;
            scores.Record(state, reason);
        }

        void OnDestroy()
        {
            if (sub != null) sub.Collided -= OnCollided;
        }
    }
}
