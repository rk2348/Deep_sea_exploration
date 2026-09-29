using UnityEngine;
using UnityEngine.UI;

namespace DeepSea
{
    /// <summary>ワールド空間 UI をコードで組み立てるためのヘルパー。</summary>
    public static class UIFactory
    {
        static Font font;

        /// <summary>日本語を表示できる OS フォントを優先して使う。</summary>
        public static Font Font
        {
            get
            {
                if (font == null)
                {
                    font = Font.CreateDynamicFontFromOSFont(new[]
                    {
                        "Meiryo UI", "Meiryo", "Yu Gothic UI", "MS Gothic",
                        "Hiragino Sans", "Noto Sans CJK JP", "Noto Sans JP", "Arial"
                    }, 32);
                    if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                }
                return font;
            }
        }

        /// <summary>幅 widthMeters の world space キャンバスを作る (1px = metersPerPixel)。</summary>
        public static Canvas CreateWorldCanvas(string name, Transform parent, Vector2 sizePx, float metersPerPixel)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 3f;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = sizePx;
            rt.localScale = Vector3.one * metersPerPixel;
            return canvas;
        }

        public static RectTransform Rect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin = default, Vector2 offsetMax = default)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            return rt;
        }

        public static Image Panel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Color color,
            Vector2 offsetMin = default, Vector2 offsetMax = default)
        {
            var img = Rect(name, parent, anchorMin, anchorMax, offsetMin, offsetMax).gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static Text Label(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, int size,
            TextAnchor align, Color color, Vector2 offsetMin = default, Vector2 offsetMax = default)
        {
            var text = Rect(name, parent, anchorMin, anchorMax, offsetMin, offsetMax).gameObject.AddComponent<Text>();
            text.font = Font;
            text.fontSize = size;
            text.alignment = align;
            text.color = color;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.supportRichText = true;
            return text;
        }

        /// <summary>value (0..1) に応じて幅が変わるバー。fill を返す。</summary>
        public static RectTransform Bar(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Color back, Color fill,
            out Image fillImage)
        {
            var bg = Panel(name, parent, anchorMin, anchorMax, back);
            fillImage = Panel("Fill", bg.transform, Vector2.zero, Vector2.one, fill, new Vector2(3, 3), new Vector2(-3, -3));
            return fillImage.rectTransform;
        }

        public static void SetBar(RectTransform fill, float value)
        {
            fill.anchorMax = new Vector2(Mathf.Clamp01(value), 1f);
        }
    }
}
