using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DeepSea
{
    /// <summary>
    /// ソナー。発信すると一定範囲内の未発見の反応を、操縦席の周囲にマーカーとしてしばらく表示する。
    /// マーカーは視点から一定距離に投影するので、霧や暗闇の中でも方向がわかる。
    /// </summary>
    public class Sonar : MonoBehaviour
    {
        public SubInput input;
        public GameManager game;
        public SubAudio sfx;
        public Transform viewer;

        public float range = 320f;
        public float cooldown = 4f;
        public float displayTime = 10f;
        public float markerDistance = 2.2f;

        class Marker
        {
            public ScanTarget target;
            public Transform root;
            public Text label;
        }

        readonly List<Marker> markers = new List<Marker>();
        readonly List<Marker> pool = new List<Marker>();
        float lastPing = -100f;

        public float CooldownRemaining => Mathf.Max(0f, cooldown - (Time.time - lastPing));
        /// <summary>直近のソナーで最も近かった反応の説明 (HUD 表示用)</summary>
        public string LastReport { get; private set; } = "";

        void Update()
        {
            if (game.Playing && input.SonarPressed && CooldownRemaining <= 0f)
                Ping();

            float age = Time.time - lastPing;
            bool visible = age < displayTime && game.Playing;
            float alpha = Mathf.Clamp01((displayTime - age) / 2f);
            foreach (var m in markers)
            {
                m.root.gameObject.SetActive(visible && !m.target.Discovered);
                if (!m.root.gameObject.activeSelf) continue;

                Vector3 to = m.target.Position - viewer.position;
                m.root.position = viewer.position + to.normalized * markerDistance;
                m.root.rotation = Quaternion.LookRotation(m.root.position - viewer.position);
                m.label.text = $"◆\n<size=22>{to.magnitude:0}m</size>";
                m.label.color = new Color(0.4f, 1f, 0.9f, alpha);
            }
            if (!visible && age > displayTime) LastReport = "";
        }

        void Ping()
        {
            lastPing = Time.time;
            sfx.PlayPing();

            foreach (var m in markers)
            {
                m.root.gameObject.SetActive(false);
                pool.Add(m);
            }
            markers.Clear();

            ScanTarget nearest = null;
            float nearestDist = float.MaxValue;
            foreach (var t in ScanTarget.All)
            {
                // 泳いでいる生き物 (おまけ) まで出すとマーカーだらけになるので、発見物だけを探す
                if (t.Discovered || t.bonus) continue;
                float d = Vector3.Distance(t.Position, viewer.position);
                if (d < nearestDist)
                {
                    nearestDist = d;
                    nearest = t;
                }
                if (d > range) continue;
                markers.Add(GetMarker(t));
            }

            if (nearest == null)
                LastReport = "ソナー: 反応なし";
            else if (nearestDist > range)
                LastReport = $"ソナー: 範囲内に反応なし (最寄り {Direction(nearest.Position)} {nearestDist:0}m)";
            else
                LastReport = $"ソナー: {markers.Count}件の反応 / 最寄り {Direction(nearest.Position)} {nearestDist:0}m 深度{Mathf.Max(0f, -nearest.Position.y):0}m";
        }

        string Direction(Vector3 worldPos)
        {
            Vector3 local = transform.InverseTransformPoint(worldPos);
            float angle = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            string horizontal =
                Mathf.Abs(angle) < 22.5f ? "前方" :
                Mathf.Abs(angle) > 157.5f ? "後方" :
                angle > 0f ? (angle < 67.5f ? "右前方" : angle < 112.5f ? "右" : "右後方")
                           : (angle > -67.5f ? "左前方" : angle > -112.5f ? "左" : "左後方");
            float dy = worldPos.y - viewer.position.y;
            string vertical = dy < -15f ? "・下" : dy > 15f ? "・上" : "";
            return horizontal + vertical;
        }

        Marker GetMarker(ScanTarget target)
        {
            Marker m;
            if (pool.Count > 0)
            {
                m = pool[pool.Count - 1];
                pool.RemoveAt(pool.Count - 1);
            }
            else
            {
                var canvas = UIFactory.CreateWorldCanvas("SonarMarker", transform, new Vector2(120, 90), 0.0008f);
                m = new Marker
                {
                    root = canvas.transform,
                    label = UIFactory.Label("Text", canvas.transform, Vector2.zero, Vector2.one, 36,
                        TextAnchor.MiddleCenter, Color.cyan)
                };
                m.label.lineSpacing = 0.8f;
            }
            m.target = target;
            return m;
        }
    }
}
