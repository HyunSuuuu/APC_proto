using UnityEngine;

namespace APC.Staff
{
    /// <summary>
    /// 알바 머리 위 스트레스 게이지 (M27-2): 검은 바탕 + 채움 막대(초록 → 노랑 → 빨강). 휴게실이 있고 스트레스가 있을 때만 보인다.
    /// 불만 단계(M44-6)가 있으면 막대 위에 `!`를 단계 수만큼(노랑 · 주황 · 빨강) 띄운다(처음 필요할 때 TMP를 만듦). 실행 때 알바마다 만든다 (스프라이트 2장, 그림자 없음).
    /// </summary>
    public sealed class StressGauge : MonoBehaviour
    {
        const float Width = 0.8f;
        const float Height = 0.1f;
        const float Lift = 2.3f; // 머리 위 높이 `임시`

        static Sprite sprite;

        StaffWorker worker;
        Transform fill;
        SpriteRenderer fillRenderer;
        GameObject back;
        float shown = -1f;
        bool visible = true; // 막대 둘이 켜져 있나 (만들 때 켜짐)
        TMPro.TextMeshPro mark; // 불만 단계 `!` (M44-6)
        int shownLevel;

        public static StressGauge Attach(StaffWorker worker)
        {
            if (sprite == null) sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), new Vector2(0f, 0.5f), 4f);
            var root = new GameObject("StressGauge");
            root.transform.SetParent(worker.transform, false);
            root.transform.localPosition = Vector3.up * Lift;
            var gauge = root.AddComponent<StressGauge>();
            gauge.worker = worker;
            var back = Bar(root.transform, "Back", new Color(0.1f, 0.1f, 0.1f, 0.8f), 0);
            back.transform.localScale = new Vector3(Width + 0.06f, Height + 0.06f, 1f);
            back.transform.localPosition = new Vector3(-(Width + 0.06f) * 0.5f, 0f, 0.001f);
            gauge.back = back.gameObject;
            gauge.fillRenderer = Bar(root.transform, "Fill", Color.green, 1);
            gauge.fill = gauge.fillRenderer.transform;
            gauge.fill.localPosition = new Vector3(-Width * 0.5f, 0f, 0f);
            return gauge;
        }

        static SpriteRenderer Bar(Transform parent, string name, Color color, int order)
        {
            var renderer = new GameObject(name).AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(parent, false);
            renderer.sprite = sprite;
            renderer.color = color;
            renderer.sortingOrder = order;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return renderer;
        }

        void LateUpdate()
        {
            var ratio = worker.StressMax > 0f ? worker.Stress / worker.StressMax : 0f;
            // 보임 · 색은 바뀔 때만 건드린다 (최적화 2차 4.6 — foreach (Transform)이 알바마다 매 프레임 GC를 냈다)
            var show = ratio > 0f && RestArea.AnyOpen;
            if (show != visible)
            {
                visible = show;
                back.SetActive(show);
                fill.gameObject.SetActive(show);
            }
            UpdateMark();
            if (!show && shownLevel == 0) return;
            var camera = Camera.main;
            if (camera != null) transform.rotation = camera.transform.rotation; // 화면을 본다
            if (!show) return;
            if (!Mathf.Approximately(shown, ratio))
            {
                shown = ratio;
                fill.localScale = new Vector3(Width * ratio, Height, 1f);
            }
            var color = ratio < 0.5f ? Color.Lerp(Color.green, Color.yellow, ratio * 2f) : Color.Lerp(Color.yellow, Color.red, ratio * 2f - 1f);
            if (fillRenderer.color != color) fillRenderer.color = color;
        }

        static readonly Color[] MarkColors = { Color.white, new(1f, 0.85f, 0.2f), new(1f, 0.5f, 0.15f), new(0.9f, 0.15f, 0.15f) };

        void UpdateMark()
        {
            var level = worker.Discontent;
            if (level == shownLevel) return;
            shownLevel = level;
            if (mark == null)
            {
                if (level == 0) return;
                mark = new GameObject("Discontent").AddComponent<TMPro.TextMeshPro>();
                mark.transform.SetParent(transform, false);
                mark.transform.localPosition = new Vector3(0f, 0.25f, 0f);
                var font = Core.GameManager.Instance != null ? Core.GameManager.Instance.Database.Logistics.ScanFont : null;
                if (font != null) mark.font = font;
                mark.fontSize = 4f;
                mark.fontStyle = TMPro.FontStyles.Bold;
                mark.alignment = TMPro.TextAlignmentOptions.Center;
                mark.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
                mark.outlineWidth = 0.25f;
                mark.outlineColor = Color.black;
            }
            mark.gameObject.SetActive(level > 0);
            mark.text = new string('!', level);
            mark.color = MarkColors[Mathf.Clamp(level, 0, 3)];
        }
    }
}
