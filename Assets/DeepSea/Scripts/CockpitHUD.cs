using UnityEngine;
using UnityEngine.UI;

namespace DeepSea
{
    /// <summary>
    /// 操縦席の計器パネル (ダッシュボード上) と、正面に出る案内パネル (開始・クリア・ゲームオーバー)。
    /// UI は実行時にコードで組み立てる。
    /// </summary>
    public class CockpitHUD : MonoBehaviour
    {
        public GameManager game;
        public SubmarineController sub;
        public Scanner scanner;
        public Sonar sonar;
        [Tooltip("計器パネルの位置 (ダッシュボード上)")] public Transform dashboardAnchor;
        [Tooltip("メッセージ・スキャン表示の位置 (正面やや下)")] public Transform messageAnchor;
        [Tooltip("案内パネルの位置 (正面)")] public Transform viewAnchor;

        static readonly Color Cyan = new Color(0.45f, 0.95f, 1f);
        static readonly Color Warn = new Color(1f, 0.35f, 0.25f);
        static readonly Color PanelBack = new Color(0.01f, 0.05f, 0.08f, 0.85f);

        Text depthText, speedText, headingText, oxygenText, hullText, foundText, statusText, sonarText;
        Text messageText, scanText;
        RectTransform oxygenFill, hullFill, scanFill;
        Image oxygenImage, hullImage;
        GameObject scanGroup;
        GameObject viewPanel, rankingPanel;
        Text viewTitle, viewBody, rankingText, rankingFooter;

        void Start()
        {
            BuildDashboard();
            BuildViewPanel();
        }

        void BuildDashboard()
        {
            var canvas = UIFactory.CreateWorldCanvas("DashboardHUD", dashboardAnchor, new Vector2(1000, 430), 0.0008f);
            Transform root = canvas.transform;
            UIFactory.Panel("Back", root, Vector2.zero, Vector2.one, PanelBack);
            UIFactory.Panel("Frame", root, new Vector2(0, 1), Vector2.one, Cyan, new Vector2(0, -4), Vector2.zero);

            // 左列: 深度・速度・針路
            depthText = UIFactory.Label("Depth", root, new Vector2(0.02f, 0.62f), new Vector2(0.36f, 0.97f), 64, TextAnchor.MiddleLeft, Cyan);
            speedText = UIFactory.Label("Speed", root, new Vector2(0.02f, 0.46f), new Vector2(0.36f, 0.62f), 30, TextAnchor.MiddleLeft, Cyan);
            headingText = UIFactory.Label("Heading", root, new Vector2(0.02f, 0.32f), new Vector2(0.36f, 0.46f), 30, TextAnchor.MiddleLeft, Cyan);

            // 右列: 酸素・船体・発見数
            oxygenText = UIFactory.Label("OxygenLabel", root, new Vector2(0.4f, 0.84f), new Vector2(0.98f, 0.97f), 28, TextAnchor.MiddleLeft, Cyan);
            oxygenFill = UIFactory.Bar("Oxygen", root, new Vector2(0.4f, 0.76f), new Vector2(0.98f, 0.84f), new Color(0, 0, 0, 0.6f), Cyan, out oxygenImage);
            hullText = UIFactory.Label("HullLabel", root, new Vector2(0.4f, 0.62f), new Vector2(0.98f, 0.75f), 28, TextAnchor.MiddleLeft, Cyan);
            hullFill = UIFactory.Bar("Hull", root, new Vector2(0.4f, 0.54f), new Vector2(0.98f, 0.62f), new Color(0, 0, 0, 0.6f), Cyan, out hullImage);
            foundText = UIFactory.Label("Found", root, new Vector2(0.4f, 0.34f), new Vector2(0.98f, 0.52f), 34, TextAnchor.MiddleLeft, Color.white);

            statusText = UIFactory.Label("Status", root, new Vector2(0.02f, 0.18f), new Vector2(0.98f, 0.32f), 24, TextAnchor.MiddleLeft, new Color(0.7f, 0.85f, 0.9f));
            sonarText = UIFactory.Label("Sonar", root, new Vector2(0.02f, 0.02f), new Vector2(0.98f, 0.18f), 26, TextAnchor.MiddleLeft, new Color(0.4f, 1f, 0.8f));

            // メッセージとスキャン進捗は正面やや下に浮かべる
            var msgCanvas = UIFactory.CreateWorldCanvas("MessageHUD", messageAnchor, new Vector2(1100, 260), 0.0008f);
            messageText = UIFactory.Label("Message", msgCanvas.transform, new Vector2(0, 0.35f), Vector2.one, 34, TextAnchor.LowerCenter, Color.white);
            messageText.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.9f);

            scanGroup = UIFactory.Rect("Scan", msgCanvas.transform, new Vector2(0.25f, 0f), new Vector2(0.75f, 0.32f)).gameObject;
            UIFactory.Panel("Back", scanGroup.transform, Vector2.zero, Vector2.one, PanelBack);
            scanText = UIFactory.Label("ScanText", scanGroup.transform, new Vector2(0.03f, 0.45f), new Vector2(0.97f, 1f), 28, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.3f));
            scanFill = UIFactory.Bar("ScanBar", scanGroup.transform, new Vector2(0.05f, 0.12f), new Vector2(0.95f, 0.4f), new Color(0, 0, 0, 0.6f), new Color(1f, 0.85f, 0.3f), out _);
        }

        void BuildViewPanel()
        {
            var canvas = UIFactory.CreateWorldCanvas("ViewPanel", viewAnchor, new Vector2(1300, 820), 0.0007f);
            canvas.transform.localPosition = new Vector3(0f, 0.1f, 0f); // ダッシュボードに隠れないよう少し上へ
            viewPanel = canvas.gameObject;
            Transform root = canvas.transform;
            UIFactory.Panel("Back", root, Vector2.zero, Vector2.one, new Color(0.01f, 0.04f, 0.07f, 0.88f));
            UIFactory.Panel("Line", root, new Vector2(0.05f, 0.8f), new Vector2(0.95f, 0.8f), Cyan, new Vector2(0, -2), new Vector2(0, 2));
            viewTitle = UIFactory.Label("Title", root, new Vector2(0.05f, 0.81f), new Vector2(0.95f, 0.98f), 64, TextAnchor.MiddleCenter, Cyan);
            viewBody = UIFactory.Label("Body", root, new Vector2(0.06f, 0.03f), new Vector2(0.94f, 0.78f), 30, TextAnchor.UpperLeft, Color.white);
            viewBody.lineSpacing = 1.15f;

            // ランキング: 案内パネルの右側に、こちらへ少し向けて置く
            var board = UIFactory.CreateWorldCanvas("RankingPanel", viewAnchor, new Vector2(560, 760), 0.0007f);
            board.transform.localPosition = new Vector3(0.64f, 0.03f, -0.12f);
            board.transform.localRotation = Quaternion.Euler(0f, 35f, 0f);
            rankingPanel = board.gameObject;
            UIFactory.Panel("Back", board.transform, Vector2.zero, Vector2.one, new Color(0.01f, 0.04f, 0.07f, 0.88f));
            UIFactory.Label("Title", board.transform, new Vector2(0.05f, 0.88f), new Vector2(0.95f, 0.98f), 40, TextAnchor.MiddleCenter, Cyan).text = "ランキング TOP10";
            UIFactory.Panel("Line", board.transform, new Vector2(0.05f, 0.875f), new Vector2(0.95f, 0.875f), Cyan, new Vector2(0, -2), new Vector2(0, 2));
            rankingText = UIFactory.Label("List", board.transform, new Vector2(0.05f, 0.1f), new Vector2(0.97f, 0.86f), 26, TextAnchor.UpperLeft, Color.white);
            rankingText.lineSpacing = 1.2f;
            rankingFooter = UIFactory.Label("Footer", board.transform, new Vector2(0.05f, 0.01f), new Vector2(0.95f, 0.09f), 22, TextAnchor.MiddleCenter, new Color(0.6f, 0.75f, 0.8f));
        }

        void UpdateRanking()
        {
            var keeper = game.scores;
            var ranked = keeper.Board.Ranked();
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < Mathf.Min(10, ranked.Count); i++)
            {
                var r = ranked[i];
                string line = $"{i + 1,2}. {Truncate(r.playerName, 10)}\n     {r.score:N0}点  {r.discovered}/{r.total}  {(int)(r.seconds / 60f)}:{(int)(r.seconds % 60f):00}";
                sb.Append(r == keeper.LastRecord ? $"<color=#ff9>{line}</color>" : line).Append('\n');
            }
            if (ranked.Count == 0) sb.Append("\nまだ記録がありません。\n最初の探査者になろう！");
            rankingText.text = sb.ToString();
            rankingFooter.text = $"これまでの挑戦者 {ranked.Count} 人";
        }

        static string Truncate(string s, int max) => s.Length <= max ? s : s.Substring(0, max - 1) + "…";

        void Update()
        {
            if (depthText == null) return;
            UpdateDashboard();
            UpdateViewPanel();
        }

        void UpdateDashboard()
        {
            depthText.text = $"深度 {sub.Depth:0.0}<size=34> m</size>";
            speedText.text = $"速度 {sub.Speed:0.0} m/s";
            headingText.text = $"針路 {sub.Heading:000}° {CompassName(sub.Heading)}";

            bool lowO2 = game.Oxygen < 0.25f;
            bool lowHull = game.Hull < 0.25f;
            bool blink = Mathf.Repeat(Time.time, 0.8f) < 0.4f;
            oxygenText.text = $"酸素  {game.Oxygen * 100f:0}%";
            oxygenText.color = oxygenImage.color = lowO2 && blink ? Warn : Cyan;
            UIFactory.SetBar(oxygenFill, game.Oxygen);
            hullText.text = $"船体  {game.Hull * 100f:0}%";
            hullText.color = hullImage.color = lowHull && blink ? Warn : Cyan;
            UIFactory.SetBar(hullFill, game.Hull);
            foundText.text = $"発見  {game.DiscoveredCount} / {game.TotalTargets}　<color=#ff9>{game.scores.Score:N0}点</color>";

            string status = $"ライト {(sub.LightsOn ? "ON" : "OFF")}";
            status += game.AtBase ? "   ◎ 基地エリア (補給中)" : "";
            float cd = sonar.CooldownRemaining;
            status += cd > 0f ? $"   ソナー充電 {cd:0.0}s" : "   ソナー準備OK";
            statusText.text = status;
            sonarText.text = sonar.LastReport;

            // メッセージ (数秒で消える)
            float age = game.MessageAge;
            bool showMessage = game.Playing && age < 7f;
            messageText.enabled = showMessage;
            if (showMessage)
            {
                messageText.text = game.Message;
                messageText.color = new Color(1f, 1f, 1f, Mathf.Clamp01((7f - age) / 1.5f));
            }

            // スキャン
            ScanTarget aimed = scanner.Aimed;
            scanGroup.SetActive(game.Playing && aimed != null);
            if (aimed != null)
            {
                if (aimed.Discovered)
                {
                    scanText.text = $"記録済み: {aimed.displayName}";
                    UIFactory.SetBar(scanFill, 1f);
                }
                else
                {
                    scanText.text = scanner.Scanning ? $"スキャン中… {scanner.Progress * 100f:0}%" : "未知の反応 — トリガー長押しでスキャン";
                    UIFactory.SetBar(scanFill, scanner.Progress);
                }
            }
        }

        void UpdateViewPanel()
        {
            viewPanel.SetActive(!game.Playing);
            rankingPanel.SetActive(!game.Playing);
            if (game.Playing) return;
            UpdateRanking();

            var keeper = game.scores;
            switch (game.Current)
            {
                case GameManager.State.Intro:
                    bool cursor = Mathf.Repeat(Time.unscaledTime, 1f) < 0.5f;
                    viewTitle.text = "深海探査艇 アビス";
                    viewBody.text =
                        $"探査者: <color=#ff9>{(keeper.PlayerName.Length > 0 ? keeper.PlayerName : "")}</color>{(cursor ? "_" : " ")}" +
                        (keeper.PlayerName.Length == 0 ? $"<size=24><color=#8aa>  (未入力なら「{keeper.DisplayName}」)</color></size>" : "") +
                        "\n<size=22><color=#8aa>係員の方: キーボードで名前を入力できます (Backspace で削除)</color></size>\n" +
                        (keeper.NoticeVisible ? $"<size=24><color=#f96>{keeper.OperatorNotice}</color></size>\n" : "\n") +
                        $"海域のどこかに眠る <color=#7ff>{game.TotalTargets} の発見物</color> をスキャンして記録しよう。\n" +
                        "浅いサンゴ礁から、光の届かない深海の神殿まで。\n" +
                        "酸素が尽きる前に、左後方の <color=#7ff>海底基地</color> へ戻れば補給できる。\n\n" +
                        (VRRig.IsVR
                            ? "左スティック: 前後・左右移動　　右スティック: 旋回 / 上昇・下降\n" +
                              "右トリガー長押し: スキャン　　左トリガー: ソナー\n" +
                              "A: ライト　　X: 視点リセット\n\n" +
                              "<color=#ff9>— 右トリガーでスタート —</color>"
                            : "WASD: 移動　　Q / E: 旋回　　Space / Ctrl: 上昇・下降\n" +
                              "左クリック長押し: スキャン　　右ドラッグ: 見回す\n" +
                              "X: ソナー　　L: ライト\n\n" +
                              "<color=#ff9>— クリック または Enter でスタート —</color>");
                    break;
                default:
                    viewTitle.text = game.Current == GameManager.State.Won ? "探査完了！"
                                   : game.Current == GameManager.State.Lost ? "通信途絶" : "探査終了";
                    var rec = keeper.LastRecord;
                    string headline = game.Current == GameManager.State.Won
                        ? $"すべての発見物 ({game.TotalTargets}) を記録した！"
                        : game.Current == GameManager.State.Lost ? game.EndReason : "おつかれさまでした。";
                    viewBody.text =
                        $"{headline}\n" +
                        $"探査者: {rec?.playerName}\n" +
                        $"<size=64><color=#ff9>{keeper.Score:N0} 点</color></size>　　<size=44>第 {keeper.LastRank} 位</size><size=26> / {keeper.Board.Count} 人中</size>\n" +
                        $"<size=26><color=#9bb>{keeper.LastBreakdown}</color></size>\n" +
                        $"発見 {game.DiscoveredCount} / {game.TotalTargets}　　時間 {FormatTime(game.ElapsedTime)}　　最大深度 {keeper.MaxDepth:0} m\n\n" +
                        RestartHint() + $"<size=22><color=#8aa>  ({game.ResultCountdown:0} 秒後にタイトルへ戻ります)</color></size>";
                    break;
            }
        }

        static string RestartHint() =>
            VRRig.IsVR ? "<color=#ff9>— B ボタンで次の人へ —</color>" : "<color=#ff9>— Enter で次の人へ —</color>";

        static string FormatTime(float seconds) => $"{(int)(seconds / 60f)}分{(int)(seconds % 60f):00}秒";

        static string CompassName(float heading)
        {
            string[] names = { "北", "北東", "東", "南東", "南", "南西", "西", "北西" };
            return names[Mathf.RoundToInt(Mathf.Repeat(heading, 360f) / 45f) % 8];
        }
    }
}
