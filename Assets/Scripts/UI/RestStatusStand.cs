using UnityEngine;

namespace APC.UI
{
    /// <summary>
    /// 휴게실 문 옆 입간판 (2026-12-11 사용자): A자로 선 3D 간판 양면에 휴게실 상태 아이콘(초록 · 노랑 · 빨강, `RestArea.LevelIcon`)을 띄운다.
    /// 같은 모듈의 `RestArea` 쓰레기 상태가 바뀔 때만 그림을 바꾼다. 빌더 = `RoomSignBuilder.BuildRestStand` (OfficeWalls · 메뉴 `APC/UI/Build Room Signs`).
    /// </summary>
    public sealed class RestStatusStand : MonoBehaviour
    {
        [SerializeField, Tooltip("양면 상태 아이콘")] SpriteRenderer[] icons;
        [SerializeField, Min(0.05f), Tooltip("아이콘 높이 (m) `임시`")] float iconSize = 0.55f;

        Staff.RestArea area;
        Staff.RestArea.TrashLevel shown = (Staff.RestArea.TrashLevel)(-1);
        const float LabelHeight = 2.2f; // 입간판 발 기준 글자 높이 (m) `임시`
        TMPro.TextMeshPro countLabel; // 정원 "쉬는 수/정원" (2026-12-12 사용자: 휴게실 용량 UI가 없음)
        int shownCount = -1;

        void Update()
        {
            if (area == null)
            {
                if (Time.frameCount % 30 != 0) return; // 못 찾으면 30프레임마다만 다시 찾음 (최적화 3차 C5)
                var module = GetComponentInParent<Site.SiteModule>();
                area = module != null ? module.GetComponentInChildren<Staff.RestArea>() : null;
                if (area == null) return;
                countLabel = BuildLabel();
            }
            var inside = area.InsideCount; // 방 안에 실제로 있는 수 (예약 X, 2026-12-13 사용자)
            if (inside != shownCount)
            {
                shownCount = inside;
                countLabel.text = $"휴식 {shownCount}/{area.Capacity}"; // 자판기 재고 "n/m"과 헷갈리지 않게
                countLabel.color = shownCount >= area.Capacity ? new Color(0.9f, 0.15f, 0.15f) : Color.white;
            }
            if (area.Level == shown) return;
            var sprite = Staff.RestArea.LevelIcon(area.Level);
            if (sprite == null) return;
            shown = area.Level;
            foreach (var icon in icons)
            {
                if (icon == null) continue;
                icon.sprite = sprite;
                icon.transform.localScale = Vector3.one * (iconSize / sprite.bounds.size.y);
            }
        }

        // 아이콘 위에 뜨는 글자 (RestSeat 재고 글자와 같은 모양)
        TMPro.TextMeshPro BuildLabel()
        {
            var text = new GameObject("CountLabel").AddComponent<TMPro.TextMeshPro>();
            text.transform.SetParent(transform, false);
            text.transform.position = transform.position + Vector3.up * LabelHeight;
            var font = Core.GameManager.Instance != null ? Core.GameManager.Instance.Database.Logistics.ScanFont : null;
            if (font != null) text.font = font;
            text.fontSize = 4f;
            text.fontStyle = TMPro.FontStyles.Bold;
            text.alignment = TMPro.TextAlignmentOptions.Center;
            text.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            text.outlineWidth = 0.2f;
            text.outlineColor = Color.black;
            text.gameObject.AddComponent<Billboard>();
            return text;
        }
    }
}
