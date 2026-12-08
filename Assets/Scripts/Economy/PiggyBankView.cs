using APC.Core;
using DG.Tweening;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace APC.Economy
{
    /// <summary>
    /// 사무실(사장실) 투명 저금통 (M28-1, 기획 발표 PPT): **장 확장 발판에 넣은 돈**(SiteExpansion.Pad.Paid)만큼 지폐 층이 **3단계**(`EconomyConfig.piggyStepCount`)로 차오른다
    /// (`layers`가 있으면 층을 켜고, 없으면 `fill` 높이). 가득 = 확장 비용. 장이 넓어지면 비워진다. 돈이 들어올 때마다 통이 살짝 튄다.
    /// 옛 (M26 이전): 이번 파트 주운 돈 → 정산 때 비움.
    /// </summary>
    public sealed class PiggyBankView : MonoBehaviour
    {
        [SerializeField, Tooltip("동전 층 (y 크기로 높이 조절, 피벗은 바닥). layers가 있으면 쓰지 않는다")] Transform fill;
        [SerializeField, Tooltip("지폐 층 (아래부터, 단계 수만큼). 있으면 단계만큼 켠다 (모델이 찌그러지지 않게)")] GameObject[] layers;
        [SerializeField, Tooltip("튀는 대상 (유리 통)")] Transform jar;
        [SerializeField] TMP_Text amountLabel;
        [SerializeField, Min(0.01f), Tooltip("가득 찼을 때 동전 층 높이 (y 크기)")] float fullHeight = 1f;
        [Header("안내 말풍선 (M42-3)")]
        [SerializeField, Tooltip("플레이어가 가까이 오면 저금통 위에 보이는 글자")] string hintText = "발판에 돈을 넣어 가득 채우면\n공장이 넓어져요";
        [SerializeField, Min(0f), Tooltip("이 거리(m) 안에 플레이어가 있으면 보임 `임시`")] float hintRadius = 3f;
        [SerializeField, Min(0f), Tooltip("말풍선 높이 (저금통 바닥 기준 m)")] float hintHeight = 3f;

        int lastStep = -1;
        int lastAmount;
        GameObject hint;
        Transform player;
        Camera cam;

        void Start()
        {
            hint = BuildHint();
            if (HasLayers) foreach (var layer in layers) layer.SetActive(false);
            else fill.localScale = new Vector3(fill.localScale.x, 0f, fill.localScale.z);
            lastAmount = -1;
        }

        void Update()
        {
            var pad = Site.SiteExpansion.Instance != null ? Site.SiteExpansion.Instance.Pad : null;
            var amount = pad != null ? pad.Paid : 0;
            if (amount != lastAmount) Refresh(amount, pad != null ? Mathf.Max(1, pad.Cost) : 1);
            UpdateHint(pad != null);
        }

        /// <summary>플레이어가 hintRadius 안이고 확장 발판이 있을 때(마지막 장이면 없음)만 말풍선. 카메라를 본다.</summary>
        void UpdateHint(bool hasPad)
        {
            if (player == null && Time.frameCount % 30 == 0)
            {
                var mover = FindFirstObjectByType<Characters.PlayerMover>();
                if (mover != null) player = mover.transform;
            }
            var offset = player != null ? player.position - transform.position : Vector3.positiveInfinity;
            offset.y = 0f;
            var show = hasPad && offset.sqrMagnitude <= hintRadius * hintRadius;
            if (hint.activeSelf != show)
            {
                hint.SetActive(show);
                if (show)
                {
                    hint.transform.DOKill();
                    hint.transform.localScale = Vector3.zero;
                    hint.transform.DOScale(0.015f, 0.2f).SetEase(Ease.OutBack).SetLink(hint);
                }
            }
            if (!show) return;
            if (cam == null) cam = Camera.main;
            hint.transform.position = transform.position + Vector3.up * hintHeight;
            if (cam != null) hint.transform.rotation = cam.transform.rotation;
        }

        /// <summary>월드 캔버스 말풍선 — 스캔 말풍선(ScanIndicator)과 같은 스프라이트 · 글꼴 (LogisticsConfig).</summary>
        GameObject BuildHint()
        {
            var config = GameManager.Instance.Database.Logistics;
            var go = new GameObject("PiggyHint", typeof(RectTransform), typeof(Canvas));
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 10;
            ((RectTransform)go.transform).sizeDelta = new Vector2(580f, 150f);

            var bubble = new GameObject("Bubble", typeof(RectTransform)).AddComponent<Image>();
            bubble.transform.SetParent(go.transform, false);
            bubble.rectTransform.sizeDelta = new Vector2(560f, 120f);
            bubble.sprite = config.ScanBubbleSprite;
            bubble.type = bubble.sprite != null && bubble.sprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
            bubble.raycastTarget = false;
            var tail = new GameObject("Tail", typeof(RectTransform)).AddComponent<Image>();
            tail.transform.SetParent(go.transform, false);
            tail.transform.SetAsFirstSibling();
            tail.rectTransform.anchoredPosition = new Vector2(0f, -60f);
            tail.rectTransform.sizeDelta = new Vector2(22f, 22f);
            tail.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            tail.raycastTarget = false;

            var text = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            text.transform.SetParent(bubble.transform, false);
            if (config.ScanFont != null) text.font = config.ScanFont;
            text.text = hintText;
            text.fontSize = 30f;
            text.color = new Color(0.15f, 0.15f, 0.18f);
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(16f, 8f);
            text.rectTransform.offsetMax = new Vector2(-16f, -8f);
            go.SetActive(false);
            return go;
        }

        void Refresh(int amount, int full)
        {
            if (amountLabel != null) amountLabel.text = amount > 0 ? amount.ToString("N0") : "";

            var steps = GameManager.Instance.Database.Economy.PiggyStepCount;
            var step = amount <= 0 ? 0 : Mathf.Clamp(Mathf.CeilToInt((float)amount / full * steps), 1, steps);

            if (step != lastStep)
            {
                lastStep = step;
                if (HasLayers) ShowLayers(step * layers.Length / steps);
                else
                {
                    fill.DOKill();
                    fill.DOScaleY(fullHeight * step / steps, 0.3f).SetEase(Ease.OutBack).SetLink(gameObject);
                }
            }

            if (amount > lastAmount && lastAmount >= 0 && jar != null)
            {
                jar.DOKill(true);
                jar.DOPunchScale(new Vector3(0.08f, -0.06f, 0.08f), 0.25f, 6, 0.5f).SetLink(gameObject);
            }
            lastAmount = amount;
        }

        bool HasLayers => layers != null && layers.Length > 0;

        /// <summary>아래부터 count층을 켠다. 새로 켜지는 층은 팝.</summary>
        void ShowLayers(int count)
        {
            for (var i = 0; i < layers.Length; i++)
            {
                var on = i < count;
                if (on == layers[i].activeSelf) continue;
                layers[i].SetActive(on);
                if (!on) continue;
                var t = layers[i].transform;
                t.DOKill(true);
                t.DOPunchScale(Vector3.one * 0.2f, 0.3f, 6, 0.5f).SetLink(gameObject);
            }
        }
    }
}
