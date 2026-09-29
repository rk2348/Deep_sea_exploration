using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DeepSea
{
    /// <summary>
    /// スコアの計算と記録。展示運営向けの操作もここで扱う。
    ///
    /// ・タイトル画面でキーボード入力 → プレイヤー名 (Backspace で削除、空欄なら「プレイヤーNo.N」)
    /// ・プレイ中に Esc → 探査終了 (その時点のスコアで記録)
    /// ・タイトル画面で Ctrl+Shift+R → ランキングをリセット (記録はバックアップを残す)
    /// </summary>
    public class ScoreKeeper : MonoBehaviour
    {
        public GameManager game;
        public int maxNameLength = 12;

        [Header("得点")]
        [Tooltip("発見物の基本点")] public int basePoints = 500;
        [Tooltip("深度 1m あたりの加点 (深いほど高得点)")] public float pointsPerMeter = 5f;
        public int clearBonus = 3000;
        [Tooltip("この秒数より早くクリアした分だけタイムボーナス")] public float parTime = 900f;
        public int timeBonusPerSecond = 5;
        [Tooltip("クリア時の船体耐久 100% あたりのボーナス")] public int hullBonus = 1000;

        public ScoreBoard Board { get; private set; }
        public string PlayerName { get; private set; } = "";
        public int Score { get; private set; }
        public float MaxDepth { get; private set; }
        public ScoreRecord LastRecord { get; private set; }
        public int LastRank { get; private set; }
        public string LastBreakdown { get; private set; } = "";
        public string OperatorNotice { get; private set; } = "";

        Keyboard subscribed;
        float noticeTime = -100f;

        public bool NoticeVisible => Time.unscaledTime - noticeTime < 4f;

        void Awake() => Board = new ScoreBoard();

        void OnDisable() => Unsubscribe();

        void Unsubscribe()
        {
            if (subscribed != null) subscribed.onTextInput -= OnTextInput;
            subscribed = null;
        }

        void Update()
        {
            // キーボードが後から接続されても名前入力できるように
            var kb = Keyboard.current;
            if (kb != subscribed)
            {
                Unsubscribe();
                if (kb != null)
                {
                    kb.onTextInput += OnTextInput;
                    kb.SetIMEEnabled(true);
                    subscribed = kb;
                }
            }

            if (game.Playing) MaxDepth = Mathf.Max(MaxDepth, game.sub.Depth);

            if (kb == null) return;
            bool ctrlShift = kb.ctrlKey.isPressed && kb.shiftKey.isPressed;
            if (game.Current == GameManager.State.Intro && ctrlShift && kb.rKey.wasPressedThisFrame)
            {
                Board.ResetWithBackup();
                Notice("ランキングをリセットしました (以前の記録はバックアップ済み)");
            }
            if (game.Playing && kb.escapeKey.wasPressedThisFrame)
                game.EndEarly();
        }

        void OnTextInput(char c)
        {
            if (game.Current != GameManager.State.Intro) return;
            if (c == '\b')
            {
                if (PlayerName.Length > 0) PlayerName = PlayerName.Substring(0, PlayerName.Length - 1);
                return;
            }
            if (char.IsControl(c) || PlayerName.Length >= maxNameLength) return;
            if (c == ' ' && PlayerName.Length == 0) return;
            // リッチテキストのタグとして解釈されないように
            if (c == '<') c = '＜';
            if (c == '>') c = '＞';
            PlayerName += c;
        }

        void Notice(string text)
        {
            OperatorNotice = text;
            noticeTime = Time.unscaledTime;
        }

        /// <summary>表示・記録に使う名前 (未入力ならプレイ番号)。</summary>
        public string DisplayName => string.IsNullOrWhiteSpace(PlayerName) ? $"プレイヤーNo.{Board.NextPlayNumber}" : PlayerName.Trim();

        public int PointsFor(ScanTarget target)
        {
            float depth = Mathf.Max(0f, -target.Position.y);
            return basePoints + Mathf.RoundToInt(depth * pointsPerMeter / 50f) * 50;
        }

        public int AddDiscovery(ScanTarget target)
        {
            int points = PointsFor(target);
            Score += points;
            return points;
        }

        /// <summary>ゲーム終了時に呼ぶ。ボーナスを加算して記録を保存する。</summary>
        public void Record(GameManager.State state, string result)
        {
            var sb = new StringBuilder();
            sb.Append($"発見ポイント  {Score:N0}");
            if (state == GameManager.State.Won)
            {
                int time = Mathf.Max(0, Mathf.RoundToInt((parTime - game.ElapsedTime) * timeBonusPerSecond));
                int hull = Mathf.RoundToInt(game.Hull * hullBonus);
                Score += clearBonus + time + hull;
                sb.Append($"\nクリアボーナス  {clearBonus:N0}　タイム  {time:N0}　船体  {hull:N0}");
            }
            LastBreakdown = sb.ToString();

            LastRecord = Board.Add(new ScoreRecord
            {
                playerName = DisplayName,
                score = Score,
                discovered = game.DiscoveredCount,
                total = game.TotalTargets,
                seconds = game.ElapsedTime,
                result = result,
                maxDepth = MaxDepth,
                vr = VRRig.IsVR,
            });
            LastRank = Board.RankOf(LastRecord);
            Debug.Log($"[ScoreBoard] No.{LastRecord.playNumber} {LastRecord.playerName}: {Score}点 ({result}) 第{LastRank}位");
        }
    }
}
