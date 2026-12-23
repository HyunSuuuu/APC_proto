using APC.Core;
using DG.Tweening;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>HUD 좌상단 레벨 + 진행 바 (GDD 12.1, M5-1). 진행 = 누적으로 번 돈 `₩누적/₩다음 장 조건` (M46-1: 레벨 = 장, 최대 레벨이면 `MAX`). 레벨이 오르면 튄다.</summary>
    public sealed class LevelView : MonoBehaviour
    {
        [SerializeField] TMP_Text levelLabel;
        [SerializeField, Tooltip("Filled · Horizontal Image")] Image xpFill;
        [SerializeField] TMP_Text xpLabel;
        [SerializeField] RectTransform punchTarget;
        [SerializeField, Tooltip("경험치 아이콘 (별). XP가 오를 때마다 통통 튄다")] RectTransform xpIcon;
        [SerializeField, Min(0f)] float xpIconPunch = 0.35f;
        [SerializeField, Min(0.05f)] float xpIconPunchDuration = 0.35f;
        [SerializeField, Min(0.05f)] float fillDuration = 0.3f;

        LevelProgress progress;
        int lastTotalXp = -1;

        void Start()
        {
            progress = GameManager.Instance.Level;
            xpFill.fillAmount = 0f;
            castle = Site.FullMap.Instance != null && Site.FullMap.Instance.Config.Castle;
            if (castle) return; // 성 맵은 레벨 대신 성 단계를 보인다 (Update)

            progress.Level
                .Subscribe(level =>
                {
                    levelLabel.text = $"Lv.{level}";
                    if (level <= 1 || punchTarget == null) return;
                    punchTarget.DOKill(true);
                    punchTarget.DOPunchScale(Vector3.one * 0.15f, 0.3f, 6, 0.5f).SetLink(gameObject);
                })
                .AddTo(this);
            progress.Xp.Subscribe(_ => RefreshXp()).AddTo(this);
            progress.Level.Subscribe(_ => RefreshXp()).AddTo(this);
        }

        bool castle;
        int shownStage, shownPaid = -1;

        /// <summary>성 맵: 성 단계 · 다음 성까지 넣은 돈.</summary>
        void Update()
        {
            if (!castle || Site.SiteExpansion.Instance == null) return;
            var expansion = Site.SiteExpansion.Instance;
            var paid = expansion.Pad != null ? expansion.Pad.Paid : 0;
            if (shownStage == expansion.Stage.CurrentValue && shownPaid == paid) return;
            (shownStage, shownPaid) = (expansion.Stage.CurrentValue, paid);
            var cost = expansion.NextStage.cost;
            levelLabel.text = $"성 {shownStage}단계";
            xpLabel.text = expansion.IsMaxStage ? "다 컸어요!" : $"₩{paid:N0}/₩{cost:N0}";
            xpFill.fillAmount = expansion.IsMaxStage ? 1f : (float)paid / cost;
        }

        /// <summary>글자는 누적 번 돈 (`₩1,240/₩2,000`), 바는 이번 레벨 안에서 찬 비율.</summary>
        void RefreshXp()
        {
            var xp = progress.TotalXp - progress.LevelStartXp;
            var toNext = progress.XpToNext;
            xpLabel.text = progress.IsMax ? "MAX" : $"₩{progress.TotalXp:N0}/₩{progress.NextLevelXp:N0}";

            // 오를 때만 별이 튄다 (처음 표시 · 같은 값은 제외)
            var total = progress.TotalXp;
            if (lastTotalXp >= 0 && total > lastTotalXp && xpIcon != null)
            {
                xpIcon.DOKill(true);
                xpIcon.DOPunchScale(Vector3.one * xpIconPunch, xpIconPunchDuration, 6, 0.5f).SetLink(gameObject);
            }
            lastTotalXp = total;
            xpFill.DOKill();
            xpFill.DOFillAmount(progress.IsMax ? 1f : toNext > 0 ? Mathf.Clamp01((float)xp / toNext) : 0f, fillDuration).SetEase(Ease.OutCubic).SetLink(gameObject);
        }
    }
}
