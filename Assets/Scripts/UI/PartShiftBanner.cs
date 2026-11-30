using APC.Economy;
using DG.Tweening;
using R3;
using UnityEngine;

namespace APC.UI
{
    /// <summary>
    /// 파트 교대 배너 (2026-11-20, M26-1): 하루 안에서 다음 파트로 넘어갈 때 화면 위쪽에
    /// `파트 교대 / 오전 → 오후`를 잠깐 띄운다 (PartService.OnShift). 게임을 멈추지 않고 입력도 막지 않는다.
    /// 아랫줄(detailLabel)만 코드가 바꾼다. 이 오브젝트는 항상 켜 두고 자식 banner만 켜고 끈다.
    /// </summary>
    public sealed class PartShiftBanner : MonoBehaviour
    {
        [SerializeField] RectTransform banner;
        [SerializeField] CanvasGroup group;
        [SerializeField, Tooltip("아랫줄 `오전 → 오후`")] TMPro.TMP_Text detailLabel;
        [SerializeField, Min(0.1f)] float holdSeconds = 1.8f;

        Sequence sequence;

        void Awake() => banner.gameObject.SetActive(false);

        void Start()
        {
            if (PartService.Instance != null) PartService.Instance.OnShift.Subscribe(_ => Show()).AddTo(this);
        }

        void Show()
        {
            sequence?.Kill();
            var parts = PartService.Instance;
            if (detailLabel != null && parts != null)
            {
                var now = parts.Part.CurrentValue;
                var before = parts.Tutorial ? "하차" : PartService.PartName(now - 1);
                detailLabel.text = $"{before} → {(parts.Tutorial ? "상차" : PartService.PartName(now))}";
            }
            banner.gameObject.SetActive(true);
            group.alpha = 0f;
            banner.localScale = new Vector3(1.25f, 0.6f, 1f);
            sequence = DOTween.Sequence()
                .Append(group.DOFade(1f, 0.2f))
                .Join(banner.DOScale(1f, 0.35f).SetEase(Ease.OutBack))
                .AppendInterval(holdSeconds)
                .Append(group.DOFade(0f, 0.35f))
                .Join(banner.DOScale(0.9f, 0.35f))
                .OnComplete(() => banner.gameObject.SetActive(false))
                .SetLink(gameObject);
        }
    }
}
