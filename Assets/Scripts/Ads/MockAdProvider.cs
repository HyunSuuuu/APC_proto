using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace APC.Ads
{
    /// <summary>
    /// 에디터 · 테스트용 가상 보상형 광고 프로바이더.
    /// 최상단 런타임 Canvas(sortingOrder = 9999)를 띄워 1.5초 카운트다운 후 보상/취소 버튼을 제공한다.
    /// </summary>
    public sealed class MockAdProvider : IAdProvider
    {
        const float CountdownSeconds = 1.5f;

        OverlayView activeOverlay;

        public bool IsRewardedReady(string placementId) => true;

        public void LoadRewarded(string placementId)
        {
            // Mock 프로바이더는 항상 즉시 준비 상태
        }

        public void ShowRewarded(string placementId, Action onRewarded, Action<string> onFailed)
        {
            if (activeOverlay != null)
            {
                activeOverlay.Close();
                activeOverlay = null;
            }

            activeOverlay = CreateOverlay(placementId, onRewarded, onFailed);
        }

        OverlayView CreateOverlay(string placementId, Action onRewarded, Action<string> onFailed)
        {
            var canvasGo = new GameObject("MockAdOverlayCanvas");
            UnityEngine.Object.DontDestroyOnLoad(canvasGo);

            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 9999;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // 전체 화면 어둡게 + 뒤 클릭 차단
            var dimGo = new GameObject("Dim", typeof(RectTransform), typeof(Image));
            dimGo.transform.SetParent(canvasGo.transform, false);
            var dimRect = (RectTransform)dimGo.transform;
            dimRect.anchorMin = Vector2.zero;
            dimRect.anchorMax = Vector2.one;
            dimRect.offsetMin = Vector2.zero;
            dimRect.offsetMax = Vector2.zero;
            var dimImage = dimGo.GetComponent<Image>();
            dimImage.color = new Color(0f, 0f, 0f, 0.85f);
            dimImage.raycastTarget = true;

            // 중앙 카드
            var cardGo = new GameObject("Card", typeof(RectTransform), typeof(Image));
            cardGo.transform.SetParent(dimGo.transform, false);
            var cardRect = (RectTransform)cardGo.transform;
            cardRect.anchorMin = new Vector2(0.5f, 0.5f);
            cardRect.anchorMax = new Vector2(0.5f, 0.5f);
            cardRect.pivot = new Vector2(0.5f, 0.5f);
            cardRect.sizeDelta = new Vector2(680f, 420f);
            var cardImage = cardGo.GetComponent<Image>();
            cardImage.color = new Color(0.14f, 0.16f, 0.21f, 1f);

            var font = ResolveFont();

            var titleText = CreateLabel(
                "Title",
                cardRect,
                font,
                string.IsNullOrEmpty(placementId) ? "가상 보상형 광고" : $"가상 보상형 광고 ({placementId})",
                28f,
                new Color(0.75f, 0.80f, 0.88f, 1f),
                new Vector2(0.5f, 1f),
                new Vector2(0f, -48f),
                new Vector2(620f, 44f));

            var statusText = CreateLabel(
                "StatusText",
                cardRect,
                font,
                "가상 광고 재생 중... (1.5초)",
                40f,
                Color.white,
                new Vector2(0.5f, 0.5f),
                new Vector2(0f, 36f),
                new Vector2(620f, 110f));
            statusText.fontStyle = FontStyles.Bold;

            var rewardButton = CreateButton(
                "RewardButton",
                cardRect,
                font,
                "보상 받기 (완료)",
                new Color(0.16f, 0.68f, 0.42f, 1f),
                new Vector2(-155f, 68f),
                new Vector2(280f, 84f));
            rewardButton.interactable = false;

            var cancelButton = CreateButton(
                "CancelButton",
                cardRect,
                font,
                "닫기 (취소)",
                new Color(0.45f, 0.48f, 0.54f, 1f),
                new Vector2(155f, 68f),
                new Vector2(250f, 84f));

            var overlay = canvasGo.AddComponent<OverlayView>();
            overlay.Initialize(this, statusText, rewardButton, cancelButton, CountdownSeconds, onRewarded, onFailed);
            return overlay;
        }

        void ClearActiveOverlay(OverlayView overlay)
        {
            if (activeOverlay == overlay) activeOverlay = null;
        }

        static TMP_FontAsset ResolveFont()
        {
            if (TMP_Settings.defaultFontAsset != null) return TMP_Settings.defaultFontAsset;
            var existing = UnityEngine.Object.FindAnyObjectByType<TMP_Text>();
            return existing != null ? existing.font : null;
        }

        static TMP_Text CreateLabel(
            string name,
            RectTransform parent,
            TMP_FontAsset font,
            string text,
            float fontSize,
            Color color,
            Vector2 anchor,
            Vector2 anchoredPos,
            Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            var tmp = go.GetComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 18f;
            tmp.fontSizeMax = fontSize;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            return tmp;
        }

        static Button CreateButton(
            string name,
            RectTransform parent,
            TMP_FontAsset font,
            string labelText,
            Color bgColor,
            Vector2 anchoredPos,
            Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            var img = go.GetComponent<Image>();
            img.color = bgColor;
            img.raycastTarget = true;

            var btn = go.GetComponent<Button>();
            var colors = btn.colors;
            colors.disabledColor = new Color(0.35f, 0.35f, 0.38f, 0.65f);
            btn.colors = colors;

            CreateLabel("Label", rt, font, labelText, 30f, Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, size - new Vector2(20f, 12f));
            return btn;
        }

        sealed class OverlayView : MonoBehaviour
        {
            MockAdProvider owner;
            TMP_Text statusText;
            Button rewardButton;
            Button cancelButton;
            float remaining;
            int lastShownTenths = int.MinValue;
            bool countdownDone;
            bool finished;
            Action onRewarded;
            Action<string> onFailed;

            public void Initialize(
                MockAdProvider provider,
                TMP_Text status,
                Button reward,
                Button cancel,
                float duration,
                Action rewardCallback,
                Action<string> failCallback)
            {
                owner = provider;
                statusText = status;
                rewardButton = reward;
                cancelButton = cancel;
                remaining = Mathf.Max(0f, duration);
                onRewarded = rewardCallback;
                onFailed = failCallback;

                rewardButton.onClick.AddListener(CompleteReward);
                cancelButton.onClick.AddListener(CancelAd);
                UpdateCountdownText();
            }

            void Update()
            {
                if (finished || countdownDone) return;
                remaining = Mathf.Max(0f, remaining - Time.unscaledDeltaTime);
                UpdateCountdownText();
            }

            void UpdateCountdownText()
            {
                if (remaining <= 0f)
                {
                    countdownDone = true;
                    if (statusText != null) statusText.text = "가상 광고 시청 완료!";
                    if (rewardButton != null) rewardButton.interactable = true;
                    return;
                }

                var tenths = Mathf.CeilToInt(remaining * 10f);
                if (tenths == lastShownTenths) return;
                lastShownTenths = tenths;
                if (statusText != null) statusText.text = $"가상 광고 재생 중... ({tenths / 10f:0.0}초)";
            }

            void CompleteReward()
            {
                if (finished || !countdownDone) return;
                finished = true;
                var cb = onRewarded;
                Close();
                cb?.Invoke();
            }

            void CancelAd()
            {
                if (finished) return;
                finished = true;
                var cb = onFailed;
                Close();
                cb?.Invoke("사용자가 광고를 취소했습니다.");
            }

            public void Close()
            {
                finished = true;
                owner?.ClearActiveOverlay(this);
                if (this != null && gameObject != null)
                {
                    gameObject.SetActive(false);
                    Destroy(gameObject);
                }
            }
        }
    }
}
