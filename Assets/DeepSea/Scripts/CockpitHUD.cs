using System.Collections.Generic;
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
        [Tooltip("巨大ザメ (未設定ならシーンから探す)")] public SharkAttack shark;
        [Tooltip("計器パネルの位置 (ダッシュボード上)")] public Transform dashboardAnchor;
        [Tooltip("メッセージ・スキャン表示の位置 (正面やや下)")] public Transform messageAnchor;
        [Tooltip("案内パネルの位置 (正面)")] public Transform viewAnchor;

        static readonly Color Cyan = new Color(0.45f, 0.95f, 1f);
        static readonly Color Warn = new Color(1f, 0.35f, 0.25f);
        static readonly Color PanelBack = new Color(0.01f, 0.05f, 0.08f, 0.85f);
        static readonly Color Alarm = new Color(1f, 0.12f, 0.08f);
        static readonly Color Amber = new Color(1f, 0.62f, 0.15f);

        Text depthText, speedText, headingText, oxygenText, hullText, foundText, statusText, sonarText;
        Text messageText, scanText;
        RectTransform oxygenFill, hullFill, scanFill;
        Image oxygenImage, hullImage;
        GameObject scanGroup;
        GameObject viewPanel, rankingPanel;
        Text viewTitle, viewBody, rankingText, rankingFooter;

        // 巨大ザメ警告
        GameObject alertCanvas, edgeCanvas;
        RectTransform alertPanel, alertFill;
        CanvasGroup alertGroup, edgeGroup;
        Image alertBack, alertFillImage;
        Image[] edgeGlows, stripes;
        Text alertTitle, alertSub, alertDistance, alertSpeed, alertHint;
        Light alertLight;
        float alertShow, pulsePhase, shakeTime;
        SharkAttack.AlertLevel lastAlert;

        // ナビゲーターの案内 (アトラクションモード)
        CanvasGroup captionGroup;
        Text captionText;

        void Start()
        {
            BuildDashboard();
            BuildViewPanel();
            BuildSharkAlert();
            BuildCaption();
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

        /// <summary>
        /// 巨大ザメ接近時の警告: 視界上部の警告パネル、視界の縁を染める赤い枠、操縦席の赤色灯。
        /// 視界の中央はサメが見えるよう空けておく。
        /// </summary>
        void BuildSharkAlert()
        {
            if (shark == null) shark = FindAnyObjectByType<SharkAttack>();
            if (shark == null) return;
            Transform cockpit = messageAnchor.parent;

            // 視界の縁の赤い枠 (周辺視野に入る位置)。外側は太くぼんやり、内側は細くくっきり
            var edge = UIFactory.CreateWorldCanvas("SharkAlertEdge", cockpit, new Vector2(2000, 1250), 0.0008f);
            edge.transform.localPosition = new Vector3(0f, 0.05f, 0.9f);
            edgeCanvas = edge.gameObject;
            edgeGroup = edgeCanvas.AddComponent<CanvasGroup>();
            var glows = new List<Image>();
            const float glowWidth = 110f, lineWidth = 6f;
            glows.Add(UIFactory.Panel("Glow Top", edge.transform, new Vector2(0, 1), Vector2.one, Faded(Alarm, 0.35f), new Vector2(0, -glowWidth), Vector2.zero));
            glows.Add(UIFactory.Panel("Glow Bottom", edge.transform, Vector2.zero, new Vector2(1, 0), Faded(Alarm, 0.35f), Vector2.zero, new Vector2(0, glowWidth)));
            glows.Add(UIFactory.Panel("Glow Left", edge.transform, Vector2.zero, new Vector2(0, 1), Faded(Alarm, 0.35f), Vector2.zero, new Vector2(glowWidth, 0)));
            glows.Add(UIFactory.Panel("Glow Right", edge.transform, new Vector2(1, 0), Vector2.one, Faded(Alarm, 0.35f), new Vector2(-glowWidth, 0), Vector2.zero));
            glows.Add(UIFactory.Panel("Line Top", edge.transform, new Vector2(0, 1), Vector2.one, Alarm, new Vector2(0, -glowWidth), new Vector2(0, -glowWidth + lineWidth)));
            glows.Add(UIFactory.Panel("Line Bottom", edge.transform, Vector2.zero, new Vector2(1, 0), Alarm, new Vector2(0, glowWidth - lineWidth), new Vector2(0, glowWidth)));
            glows.Add(UIFactory.Panel("Line Left", edge.transform, Vector2.zero, new Vector2(0, 1), Alarm, new Vector2(glowWidth - lineWidth, 0), new Vector2(glowWidth, 0)));
            glows.Add(UIFactory.Panel("Line Right", edge.transform, new Vector2(1, 0), Vector2.one, Alarm, new Vector2(-glowWidth, 0), new Vector2(-glowWidth + lineWidth, 0)));
            edgeGlows = glows.ToArray();

            // 警告パネル (視界上部)
            Vector3 panelPos = new Vector3(0f, 0.34f, 0.92f);
            var canvas = UIFactory.CreateWorldCanvas("SharkAlertPanel", cockpit, new Vector2(1000, 380), 0.0007f);
            canvas.transform.localPosition = panelPos;
            canvas.transform.localRotation = Quaternion.LookRotation(panelPos.normalized);
            alertCanvas = canvas.gameObject;
            alertGroup = alertCanvas.AddComponent<CanvasGroup>();
            alertPanel = UIFactory.Rect("Panel", canvas.transform, Vector2.zero, Vector2.one);
            Transform root = alertPanel;

            alertBack = UIFactory.Panel("Back", root, Vector2.zero, Vector2.one, new Color(0.12f, 0f, 0f, 0.9f));
            var bandStripes = new List<Image>();
            bandStripes.AddRange(HazardBand(root, new Vector2(0f, 0.91f), Vector2.one));
            bandStripes.AddRange(HazardBand(root, Vector2.zero, new Vector2(1f, 0.07f)));
            stripes = bandStripes.ToArray();

            alertTitle = UIFactory.Label("Title", root, new Vector2(0.02f, 0.62f), new Vector2(0.98f, 0.91f), 76, TextAnchor.MiddleCenter, Alarm);
            alertTitle.fontStyle = FontStyle.Bold;
            alertTitle.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.9f);
            alertSub = UIFactory.Label("Sub", root, new Vector2(0.02f, 0.53f), new Vector2(0.98f, 0.63f), 22, TextAnchor.MiddleCenter, new Color(1f, 0.55f, 0.5f));
            alertDistance = UIFactory.Label("Distance", root, new Vector2(0.04f, 0.3f), new Vector2(0.55f, 0.53f), 46, TextAnchor.MiddleLeft, Color.white);
            alertDistance.fontStyle = FontStyle.Bold;
            alertSpeed = UIFactory.Label("Speed", root, new Vector2(0.55f, 0.3f), new Vector2(0.96f, 0.53f), 30, TextAnchor.MiddleRight, Color.white);
            alertFill = UIFactory.Bar("Proximity", root, new Vector2(0.04f, 0.22f), new Vector2(0.96f, 0.29f), new Color(0f, 0f, 0f, 0.7f), Alarm, out alertFillImage);
            alertHint = UIFactory.Label("Hint", root, new Vector2(0.02f, 0.08f), new Vector2(0.98f, 0.21f), 28, TextAnchor.MiddleCenter, new Color(1f, 0.9f, 0.4f));

            // 操縦席を赤く照らす警告灯
            alertLight = new GameObject("Alert Light").AddComponent<Light>();
            alertLight.transform.SetParent(cockpit, false);
            alertLight.transform.localPosition = new Vector3(0f, 0.6f, 0.3f);
            alertLight.type = LightType.Point;
            alertLight.color = Alarm;
            alertLight.range = 3.5f;
            alertLight.intensity = 0f;

            alertCanvas.SetActive(false);
            edgeCanvas.SetActive(false);
            alertLight.enabled = false;
        }

        /// <summary>ナビゲーターの案内の字幕。景色をふさがないよう、視界の上のほうに出す。</summary>
        void BuildCaption()
        {
            if (!game.attractionMode) return;
            Vector3 pos = new Vector3(0f, 0.3f, 0.95f);
            var canvas = UIFactory.CreateWorldCanvas("NarrationCaption", messageAnchor.parent, new Vector2(1250, 190), 0.0007f);
            canvas.transform.localPosition = pos;
            canvas.transform.localRotation = Quaternion.LookRotation(pos.normalized);
            captionGroup = canvas.gameObject.AddComponent<CanvasGroup>();
            captionGroup.alpha = 0f;

            Transform root = canvas.transform;
            UIFactory.Panel("Back", root, Vector2.zero, Vector2.one, new Color(0.01f, 0.05f, 0.08f, 0.6f));
            UIFactory.Panel("Accent", root, Vector2.zero, new Vector2(0f, 1f), Cyan, Vector2.zero, new Vector2(6f, 0f));
            UIFactory.Label("Name", root, new Vector2(0.03f, 0.7f), new Vector2(0.97f, 0.97f), 22, TextAnchor.MiddleLeft, Cyan).text = "ナビゲーター  マリン";
            captionText = UIFactory.Label("Text", root, new Vector2(0.03f, 0.04f), new Vector2(0.97f, 0.72f), 32, TextAnchor.MiddleLeft, Color.white);
            captionText.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.9f);
        }

        void UpdateCaption()
        {
            if (captionGroup == null) return;
            // 巨大ザメの警告パネルと同じ場所なので、警告中はそちらを優先する
            float alpha = game.Playing && alertShow <= 0f ? game.ride.CaptionAlpha : 0f;
            captionGroup.alpha = alpha;
            if (alpha > 0f) captionText.text = game.ride.Caption;
        }

        const float StripePitch = 52f;

        /// <summary>斜めの縞模様 (警告色) の帯。</summary>
        static Image[] HazardBand(Transform parent, Vector2 anchorMin, Vector2 anchorMax)
        {
            var band = UIFactory.Panel("Hazard", parent, anchorMin, anchorMax, new Color(0.05f, 0f, 0f, 1f));
            band.gameObject.AddComponent<RectMask2D>();
            var list = new Image[22];
            for (int i = 0; i < list.Length; i++)
            {
                var stripe = UIFactory.Panel("Stripe", band.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Alarm);
                stripe.rectTransform.sizeDelta = new Vector2(24f, 140f);
                stripe.rectTransform.anchoredPosition = new Vector2(i * StripePitch, 0f);
                stripe.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -40f);
                list[i] = stripe;
            }
            return list;
        }

        static Color Faded(Color c, float a) => new Color(c.r, c.g, c.b, a);

        void UpdateSharkAlert()
        {
            if (alertCanvas == null) return;
            float dt = Time.deltaTime;
            var level = game.Playing ? shark.Alert : SharkAttack.AlertLevel.None;
            bool active = level != SharkAttack.AlertLevel.None;
            if (active && level != lastAlert)
            {
                if (level == SharkAttack.AlertLevel.Impact) shakeTime = 0.5f;
                if (lastAlert == SharkAttack.AlertLevel.None) alertShow = 0f;
                lastAlert = level;
            }

            // 消えていく間は最後の表示を残す
            alertShow = Mathf.MoveTowards(alertShow, active ? 1f : 0f, dt * (active ? 5f : 1.2f));
            if (!active && alertShow <= 0f) lastAlert = SharkAttack.AlertLevel.None;
            bool visible = alertShow > 0f;
            alertCanvas.SetActive(visible);
            edgeCanvas.SetActive(visible);
            alertLight.enabled = visible;
            if (!visible) return;

            // 近づくほど点滅が速くなる
            float proximity = shark.Proximity;
            bool leaving = lastAlert == SharkAttack.AlertLevel.Leaving;
            float freq = lastAlert == SharkAttack.AlertLevel.Approaching ? Mathf.Lerp(1.2f, 4.5f, proximity)
                       : lastAlert == SharkAttack.AlertLevel.Impact ? 7f : 0.8f;
            pulsePhase += dt * freq;
            float pulse = 0.5f + 0.5f * Mathf.Cos(pulsePhase * Mathf.PI * 2f);
            bool blinkOn = Mathf.Repeat(pulsePhase, 1f) < 0.55f;
            Color main = leaving ? Amber : Alarm;

            // 縞模様を流す
            float scroll = Mathf.Repeat(Time.time * 60f, StripePitch);
            for (int i = 0; i < stripes.Length; i++)
            {
                stripes[i].color = main;
                stripes[i].rectTransform.anchoredPosition = new Vector2((i % 22) * StripePitch - scroll, 0f);
            }

            switch (lastAlert)
            {
                case SharkAttack.AlertLevel.Approaching:
                    alertTitle.text = "▲ 警告 ▲  巨大生物 急接近";
                    alertTitle.color = blinkOn ? Alarm : Color.white;
                    alertSub.text = "WARNING : LARGE BIOLOGIC CONTACT — 衝突コース";
                    alertHint.text = proximity <= 0.55f ? "正面に巨大な反応。進路に注意"
                                   : game.attractionMode ? "衝撃に備えよ！ しっかりつかまって！" : "左右に舵を切って回避せよ！";
                    alertBack.color = Color.Lerp(new Color(0.1f, 0f, 0f, 0.9f), new Color(0.35f, 0f, 0f, 0.92f), pulse * proximity);
                    break;
                case SharkAttack.AlertLevel.Impact:
                    alertTitle.text = "!! 船体損傷 !!";
                    alertTitle.color = Color.white;
                    alertSub.text = "HULL BREACH WARNING";
                    alertHint.text = $"船体耐久 {game.Hull * 100f:0}%";
                    alertBack.color = Color.Lerp(new Color(0.5f, 0f, 0f, 0.95f), new Color(0.9f, 0.15f, 0.1f, 0.95f), pulse);
                    break;
                case SharkAttack.AlertLevel.Leaving:
                    alertTitle.text = shark.Dodged ? "回避成功" : "反応 離脱中…";
                    alertTitle.color = Amber;
                    alertSub.text = "CONTACT MOVING AWAY";
                    alertHint.text = "引き続き警戒せよ";
                    alertBack.color = new Color(0.1f, 0.04f, 0f, 0.88f);
                    break;
            }
            alertDistance.text = $"距離 {shark.Distance:0.0}<size=28> m</size>";
            alertSpeed.text = $"接近速度 {shark.Speed:0.0} m/s";
            alertFillImage.color = main;
            UIFactory.SetBar(alertFill, leaving ? 0f : proximity);

            // 出現時は大きめから縮んで現れ、噛みつかれたら揺れる
            alertGroup.alpha = alertShow;
            alertPanel.localScale = Vector3.one * (1f + 0.2f * (1f - Mathf.SmoothStep(0f, 1f, alertShow)));
            shakeTime = Mathf.Max(0f, shakeTime - dt);
            alertPanel.anchoredPosition = shakeTime > 0f ? Random.insideUnitCircle * 14f * (shakeTime / 0.5f) : Vector2.zero;

            edgeGroup.alpha = alertShow * (leaving ? 0.25f : Mathf.Lerp(0.25f, 1f, pulse));
            foreach (var g in edgeGlows) g.color = Faded(main, g.color.a);

            alertLight.color = main;
            alertLight.intensity = alertShow * (lastAlert == SharkAttack.AlertLevel.Impact ? 3f : leaving ? 0.4f : 0.4f + 1.6f * pulse);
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
            UpdateSharkAlert();
            UpdateCaption();
        }

        void UpdateDashboard()
        {
            depthText.text = $"深度 {sub.Depth:0.0}<size=34> m</size>";
            speedText.text = $"速度 {sub.Speed:0.0} m/s";
            headingText.text = $"針路 {sub.Heading:000}° {CompassName(sub.Heading)}";

            bool lowO2 = game.Oxygen < 0.25f;
            bool lowHull = game.Hull < 0.25f;
            bool blink = Mathf.Repeat(Time.time, 0.8f) < 0.4f;
            if (game.attractionMode)
            {
                // ライドでは酸素は減らないので、代わりにツアーの進み具合を出す
                oxygenText.text = $"ツアー進行  {game.ride.Progress * 100f:0}%{(game.ride.FastForward ? "  ▶▶" : "")}";
                UIFactory.SetBar(oxygenFill, game.ride.Progress);
            }
            else
            {
                oxygenText.text = $"酸素  {game.Oxygen * 100f:0}%";
                oxygenText.color = oxygenImage.color = lowO2 && blink ? Warn : Cyan;
                UIFactory.SetBar(oxygenFill, game.Oxygen);
            }
            hullText.text = $"船体  {game.Hull * 100f:0}%";
            hullText.color = hullImage.color = lowHull && blink ? Warn : Cyan;
            UIFactory.SetBar(hullFill, game.Hull);
            foundText.text = $"発見  {game.DiscoveredCount} / {game.TotalTargets}{CreatureTally()}　<color=#ff9>{game.scores.Score:N0}点</color>";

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
                    scanText.text = scanner.Scanning ? $"スキャン中… {scanner.Progress * 100f:0}%"
                                  : aimed.bonus ? $"生き物を発見 — トリガー長押しでスキャン"
                                  : "未知の反応 — トリガー長押しでスキャン";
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
                    if (game.attractionMode)
                    {
                        viewBody.text = RideIntro(keeper, cursor);
                        break;
                    }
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
                              "A: ライト (左手を向けた方向を照らす)　　X: 視点リセット\n\n" +
                              "<color=#ff9>— 右トリガーでスタート —</color>"
                            : "WASD: 移動　　Q / E: 旋回　　Space / Ctrl: 上昇・下降\n" +
                              "左クリック長押し: スキャン　　右ドラッグ: 見回す\n" +
                              "X: ソナー　　L: ライト\n\n" +
                              "<color=#ff9>— クリック または Enter でスタート —</color>");
                    break;
                default:
                    viewTitle.text = game.Current == GameManager.State.Won ? "探査完了！"
                                   : game.Current == GameManager.State.Lost ? "通信途絶"
                                   : game.RideCompleted ? "おかえりなさい！" : "探査終了";
                    var rec = keeper.LastRecord;
                    string headline = game.Current == GameManager.State.Won
                        ? $"すべての発見物 ({game.TotalTargets}) を記録した！"
                        : game.Current == GameManager.State.Lost ? game.EndReason
                        : game.RideCompleted ? "深海ツアーから無事に帰還しました。ご乗艇ありがとうございました！" : "おつかれさまでした。";
                    viewBody.text =
                        $"{headline}\n" +
                        $"探査者: {rec?.playerName}\n" +
                        $"<size=64><color=#ff9>{keeper.Score:N0} 点</color></size>　　<size=44>第 {keeper.LastRank} 位</size><size=26> / {keeper.Board.Count} 人中</size>\n" +
                        $"<size=26><color=#9bb>{keeper.LastBreakdown}</color></size>\n" +
                        $"発見 {game.DiscoveredCount} / {game.TotalTargets}{CreatureTally()}　　時間 {FormatTime(game.ElapsedTime)}　　最大深度 {keeper.MaxDepth:0} m\n\n" +
                        RestartHint() + $"<size=22><color=#8aa>  ({game.ResultCountdown:0} 秒後にタイトルへ戻ります)</color></size>";
                    break;
            }
        }

        /// <summary>乗り場の案内 (アトラクションモードのタイトル画面)。</summary>
        string RideIntro(ScoreKeeper keeper, bool cursor) =>
            "<size=34><color=#7ff>〜 深海ライドツアー 〜</color></size>\n" +
            $"探査者: <color=#ff9>{keeper.PlayerName}</color>{(cursor ? "_" : " ")}" +
            (keeper.PlayerName.Length == 0 ? $"<size=24><color=#8aa>  (未入力なら「{keeper.DisplayName}」)</color></size>" : "") +
            "\n<size=22><color=#8aa>係員の方: キーボードで名前を入力できます (Backspace で削除)</color></size>\n" +
            (keeper.NoticeVisible ? $"<size=24><color=#f96>{keeper.OperatorNotice}</color></size>\n" : "\n") +
            "本日はご乗艇ありがとうございます。\n" +
            "艇は <color=#7ff>自動で</color> サンゴ礁から光の届かない深海の神殿までをめぐり、海底基地へ戻ります。\n" +
            $"道中に眠る <color=#7ff>{game.TotalTargets} の発見物</color> を見つけて、スキャンで記録しよう。\n" +
            (game.TotalCreatures > 0 ? "まわりを泳ぐ <color=#7ff>魚たち</color> もスキャンすると得点に！ スキャンした数が、そのまま点数です。\n\n" : "\n") +
            (VRRig.IsVR
                ? "まわりを見回す: 頭を動かす\n" +
                  "右トリガー長押し: スキャン　　左トリガー: ソナー\n" +
                  "A: ライト (左手を向けた方向を照らす)　　X: 視点リセット\n\n" +
                  "<color=#ff9>— 右トリガーで出発 —</color>"
                : "まわりを見回す: 右ドラッグ\n" +
                  "左クリック長押し: スキャン\n" +
                  "X: ソナー　　L: ライト\n\n" +
                  "<color=#ff9>— クリック または Enter で出発 —</color>");

        /// <summary>スキャンした生き物の数 (シーンに生き物がいなければ出さない)。</summary>
        string CreatureTally() => game.TotalCreatures > 0 ? $"　生き物  {game.CreatureCount} / {game.TotalCreatures}" : "";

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
