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

        void Update()
        {
            if (area == null)
            {
                if (Time.frameCount % 30 != 0) return; // 못 찾으면 30프레임마다만 다시 찾음 (최적화 3차 C5)
                var module = GetComponentInParent<Site.SiteModule>();
                area = module != null ? module.GetComponentInChildren<Staff.RestArea>() : null;
                if (area == null) return;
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
    }
}
