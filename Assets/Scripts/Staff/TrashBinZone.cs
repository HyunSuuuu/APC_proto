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
    /// 수량 글자 = 같은 모듈 휴게실의 쓰레기 `쓰레기 12/50` (가득이면 빨강 = 휴게실 못 씀) + 상태 아이콘 (초록 · 노랑 · 빨강, M46-4) = 휴게실 방 이름 글자 왼쪽.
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
        TMP_Text iconAnchor;
        Transform signAnchor;
        float signScale = 0.01f;
        const float SignIconSize = 0.9f; // 안내판 옆 상태 아이콘 높이 (m) `임시` — 판 높이 1.1m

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

        // 상태 아이콘 = 휴게실 방 이름 안내판(모듈 아래 `RoomSign`, 3D) 오른쪽 · 옛 글자면 그 왼쪽 (2026-12-11 사용자, 전엔 쓰레기통 글자 옆). 없으면 쓰레기통 글자 옆.
        // 글자(빌보드)의 자식이라 같이 돈다
        void ShowIcon(Sprite sprite)
        {
            if (sprite == null) return;
            if (levelIcon == null)
            {
                var moduleT = area.GetComponentInParent<Site.SiteModule>()?.transform;
                var room = moduleT?.Find("Walls/RoomLabel");
                var sign = moduleT != null ? moduleT.GetComponentInChildren<UI.RoomSign>(true) : null;
                levelIcon = new GameObject("TrashLevelIcon").AddComponent<SpriteRenderer>();
                // 매달린 안내판(RoomSign, 2026-12-11)이면 판 오른쪽 자리에
                if (sign != null) { signAnchor = sign.StatusAnchor; signScale = sign.transform.localScale.y; } // 모듈 팝(크기 0) 중에도 맞게 안내판 자체 배율만
                else iconAnchor = room != null && room.TryGetComponent<TMP_Text>(out var roomText) ? roomText : countLabel;
                levelIcon.transform.SetParent(signAnchor != null ? signAnchor : iconAnchor.transform, false);
            }
            levelIcon.sprite = sprite;
            if (signAnchor != null)
            {
                levelIcon.transform.localScale = Vector3.one * (SignIconSize / sprite.bounds.size.y / signScale);
                return;
            }
            iconAnchor.ForceMeshUpdate();
            var size = iconAnchor.fontSize * IconPerFontSize;
            levelIcon.transform.localScale = Vector3.one * (size / sprite.bounds.size.y);
            levelIcon.transform.localPosition = new Vector3(iconAnchor.textBounds.min.x - size * 0.6f, iconAnchor.textBounds.center.y, 0f);
        }
    }
}
