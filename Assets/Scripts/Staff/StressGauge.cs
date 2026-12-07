using UnityEngine;

namespace APC.Staff
{
    /// <summary>
    /// 알바 머리 위 스트레스 게이지 (M27-2): 검은 바탕 + 채움 막대(초록 → 노랑 → 빨강). 휴게실이 있고 스트레스가 있을 때만 보인다.
    /// 가득 찬 채 못 쉬면(도망 시계) 빨갛게 깜빡인다. 실행 때 알바마다 만든다 (스프라이트 2장, 그림자 없음).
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
            if (!show) return;
            var camera = Camera.main;
            if (camera != null) transform.rotation = camera.transform.rotation; // 화면을 본다
            if (!Mathf.Approximately(shown, ratio))
            {
                shown = ratio;
                fill.localScale = new Vector3(Width * ratio, Height, 1f);
            }
            var color = ratio < 0.5f ? Color.Lerp(Color.green, Color.yellow, ratio * 2f) : Color.Lerp(Color.yellow, Color.red, ratio * 2f - 1f);
            if (worker.RunawayProgress > 0f && Mathf.Repeat(Time.time * 4f, 1f) < 0.5f) color = Color.white; // 도망 경고: 깜빡임
            if (fillRenderer.color != color) fillRenderer.color = color;
        }
    }
}
