using APC.Interaction;
using DG.Tweening;
using TMPro;
using UnityEngine;

namespace APC.Staff
{
    /// <summary>
    /// 휴게실 쓰레기통 (M27-3 → 2026-12-10 사용자 개편): 용량 무제한, 플레이어만 쓴다.
    /// 휴게실 바닥에서 주운 쓰레기(`RestTrash.Carried`)를 든 채 둘레 존에 멈춰 서면 머리 위 게이지(HeadGaugeBar)가
    /// 1개당 `secondsPerTrash`(0.3초 `임시`)씩 차고, 다 차면 든 쓰레기를 모두 버린다.
    /// 수량 글자 = 같은 모듈 휴게실의 쓰레기 `쓰레기 12/50` (가득이면 빨강 = 휴게실 못 씀) + 왼쪽에 상태 아이콘 (초록 · 노랑 · 빨강, M46-4).
    /// </summary>
    public sealed class TrashBinZone : GaugeZone
    {
        [SerializeField, Min(0.05f), Tooltip("쓰레기 1개 버리는 시간 (초) `임시`")] float secondsPerTrash = 0.3f;
        [SerializeField] TMP_Text countLabel;
        [SerializeField, Tooltip("버릴 때 튀는 모델")] Transform model;

        const float IconPerFontSize = 0.15f; // 글자 크기 7 → 아이콘 약 1m `임시`

        RestArea area;
        int shownCount = -1;
        SpriteRenderer levelIcon;

        protected override bool CanProgress(Interactor who) => !who.RestrictToTarget && RestTrash.Carried > 0; // 플레이어만

        protected override float Advance(Interactor who, float current, float deltaTime) => current + deltaTime / (secondsPerTrash * RestTrash.Carried);

        protected override void OnCompleted(Interactor who)
        {
            RestTrash.ClearCarried(model != null ? model.position : transform.position);
            ResetGauge();
            if (model != null)
            {
                model.DOKill(true);
                model.DOPunchScale(Vector3.one * 0.25f, 0.3f, 6, 0.5f);
            }
        }

        protected override void Update()
        {
            base.Update();
            if (countLabel == null) return;
            if (area == null)
            {
                var module = GetComponentInParent<Site.SiteModule>();
                area = module != null ? module.GetComponentInChildren<RestArea>() : null;
                if (area == null) return;
            }
            if (area.TrashCount == shownCount) return;
            shownCount = area.TrashCount;
            countLabel.text = $"쓰레기 {shownCount}/{RestArea.TrashCapacity}";
            countLabel.color = area.Usable ? Color.white : new Color(0.9f, 0.15f, 0.15f);
            ShowIcon(RestArea.LevelIcon(area.Level));
        }

        // 상태 아이콘 = 글자 왼쪽 (M46-4). 글자(빌보드)의 자식이라 같이 돈다
        void ShowIcon(Sprite sprite)
        {
            if (sprite == null) return;
            if (levelIcon == null)
            {
                levelIcon = new GameObject("TrashLevelIcon").AddComponent<SpriteRenderer>();
                levelIcon.transform.SetParent(countLabel.transform, false);
            }
            levelIcon.sprite = sprite;
            countLabel.ForceMeshUpdate();
            var size = countLabel.fontSize * IconPerFontSize;
            levelIcon.transform.localScale = Vector3.one * (size / sprite.bounds.size.y);
            levelIcon.transform.localPosition = new Vector3(countLabel.textBounds.min.x - size * 0.6f, countLabel.textBounds.center.y, 0f);
        }
    }
}
