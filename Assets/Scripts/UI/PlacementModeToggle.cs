using System;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// [구역 | 오브젝트] 알약형 세그먼트 토글 (M31-5).
    /// 클릭 시 Thumb가 DOTween 리퀴드 애니메이션(쫀득한 늘림 + OutBack 이동 + OutElastic 복원)으로 이동한 뒤 전환 콜백을 부른다.
    /// 확인창에서 취소되면 SetMode(originalMode, false)로 원래 위치에 리퀴드 복원된다.
    /// </summary>
    public sealed class PlacementModeToggle : MonoBehaviour
    {
        public enum Mode
        {
            Zone = 0,
            Object = 1,
        }

        [Header("구성 요소")]
        [SerializeField] RectTransform track;
        [SerializeField] RectTransform thumb;
        [SerializeField] Button zoneButton;
        [SerializeField] Button objectButton;
        [SerializeField] TMP_Text zoneLabel;
        [SerializeField] TMP_Text objectLabel;

        [Header("모양 · 애니메이션")]
        [SerializeField, Min(0f)] float padding = 4f;
        [SerializeField, Min(0f)] float switchDelay = 0.16f;
        [SerializeField] Color activeTextColor = new(0.23f, 0.15f, 0.07f);
        [SerializeField] Color inactiveTextColor = new(0.48f, 0.36f, 0.24f);

        public event Action<Mode> OnModeRequested;

        public Mode CurrentMode => currentMode;

        Mode currentMode = Mode.Zone;
        bool initialized;
        bool isSwitching;
        Sequence liquidSeq;
        Tween delayTween;

        void Awake() => EnsureInit();

        void OnEnable()
        {
            EnsureInit();
            SyncVisual(true);
        }

        void OnDisable()
        {
            KillTweens();
            isSwitching = false;
            if (thumb != null) thumb.localScale = Vector3.one;
        }

        void OnRectTransformDimensionsChange()
        {
            if (!initialized || liquidSeq != null && liquidSeq.IsActive() && liquidSeq.IsPlaying()) return;
            SyncGeometry();
        }

        void EnsureInit()
        {
            if (initialized) return;
            initialized = true;
            if (track == null) track = (RectTransform)transform;
            if (zoneButton != null) zoneButton.onClick.AddListener(() => Select(Mode.Zone));
            if (objectButton != null) objectButton.onClick.AddListener(() => Select(Mode.Object));
        }

        /// <summary>외부에서 현재 모드를 맞추거나 확인창 취소 시 원래 위치로 복원한다.</summary>
        public void SetMode(Mode mode, bool instant)
        {
            EnsureInit();
            KillTweens();
            isSwitching = false;
            currentMode = mode;
            if (instant || !gameObject.activeInHierarchy)
            {
                SyncVisual(true);
                return;
            }
            SyncGeometrySizeOnly();
            PlayLiquid(mode);
        }

        void Select(Mode target)
        {
            if (isSwitching || target == currentMode) return;
            EnsureInit();
            KillTweens();
            isSwitching = true;
            currentMode = target;
            SyncGeometrySizeOnly();
            PlayLiquid(target);
            delayTween = DOVirtual.DelayedCall(switchDelay, () =>
                {
                    delayTween = null;
                    isSwitching = false;
                    OnModeRequested?.Invoke(target);
                })
                .SetUpdate(true)
                .SetLink(gameObject);
        }

        void PlayLiquid(Mode mode)
        {
            if (thumb == null) return;
            var targetX = TargetX(mode);
            thumb.localScale = Vector3.one;
            liquidSeq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
            liquidSeq.Append(thumb.DOAnchorPosX(targetX, 0.26f).SetEase(Ease.OutBack, 1.25f));
            liquidSeq.Join(thumb.DOScale(new Vector3(1.25f, 0.84f, 1f), 0.11f).SetEase(Ease.OutQuad));
            liquidSeq.Insert(0.11f, thumb.DOScale(Vector3.one, 0.17f).SetEase(Ease.OutElastic, 1.1f));

            if (zoneLabel != null)
                zoneLabel.DOColor(mode == Mode.Zone ? activeTextColor : inactiveTextColor, 0.18f).SetUpdate(true).SetLink(gameObject);
            if (objectLabel != null)
                objectLabel.DOColor(mode == Mode.Object ? activeTextColor : inactiveTextColor, 0.18f).SetUpdate(true).SetLink(gameObject);
        }

        void SyncVisual(bool snapPosition)
        {
            SyncGeometrySizeOnly();
            if (snapPosition && thumb != null)
            {
                thumb.anchoredPosition = new Vector2(TargetX(currentMode), 0f);
                thumb.localScale = Vector3.one;
            }
            if (zoneLabel != null) zoneLabel.color = currentMode == Mode.Zone ? activeTextColor : inactiveTextColor;
            if (objectLabel != null) objectLabel.color = currentMode == Mode.Object ? activeTextColor : inactiveTextColor;
        }

        void SyncGeometry()
        {
            SyncGeometrySizeOnly();
            if (thumb != null) thumb.anchoredPosition = new Vector2(TargetX(currentMode), 0f);
        }

        void SyncGeometrySizeOnly()
        {
            if (track == null || thumb == null) return;
            var rect = track.rect;
            if (rect.width <= 0f)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(track);
                rect = track.rect;
            }
            var innerW = Mathf.Max(0f, rect.width - padding * 2f);
            var innerH = Mathf.Max(0f, rect.height - padding * 2f);
            if (innerW <= 0f || innerH <= 0f) return;
            thumb.anchorMin = thumb.anchorMax = thumb.pivot = new Vector2(0.5f, 0.5f);
            thumb.sizeDelta = new Vector2(innerW * 0.5f, innerH);
        }

        float TargetX(Mode mode)
        {
            if (track == null) return 0f;
            var innerW = Mathf.Max(0f, track.rect.width - padding * 2f);
            return (mode == Mode.Zone ? -0.25f : 0.25f) * innerW;
        }

        void KillTweens()
        {
            delayTween?.Kill();
            delayTween = null;
            liquidSeq?.Kill();
            liquidSeq = null;
            if (thumb != null) thumb.DOKill();
            if (zoneLabel != null) zoneLabel.DOKill();
            if (objectLabel != null) objectLabel.DOKill();
        }
    }
}
