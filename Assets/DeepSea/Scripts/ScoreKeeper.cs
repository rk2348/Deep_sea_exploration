using UnityEngine;
using UnityEngine.InputSystem;

namespace DeepSea
{
    /// <summary>
    /// スコア (スキャンした数) の記録。展示運営向けの操作もここで扱う。
    ///
    /// ・タイトル画面でキーボード入力 → プレイヤー名 (Backspace で削除、空欄なら「プレイヤーNo.N」)
    /// ・プレイ中に Esc → 探査終了 (その時点のスコアで記録)
    /// ・ライド中に Tab 長押し → 早送り、PageDown / PageUp → 見どころへジャンプ (RideDirector)
    /// ・タイトル画面で Ctrl+Shift+R → ランキングをリセット (記録はバックアップを残す)
    /// </summary>
    public class ScoreKeeper : MonoBehaviour
    {
        public GameManager game;
        public int maxNameLength = 12;

        public ScoreBoard Board { get; private set; }
        public string PlayerName { get; private set; } = "";
        /// <summary>点数 = スキャンした数 (発見物と生き物の合計)。</summary>
        public int Score => game.DiscoveredCount + game.CreatureCount;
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

        /// <summary>ゲーム終了時に呼ぶ。記録を保存する。</summary>
        public void Record(GameManager.State state, string result)
        {
            LastBreakdown = $"発見物  {game.DiscoveredCount}";
            if (game.TotalCreatures > 0) LastBreakdown += $"　生き物  {game.CreatureCount}";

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
