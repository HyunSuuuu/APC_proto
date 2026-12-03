using UnityEngine;

namespace APC.Staff
{
    /// <summary>
    /// 지게차 구역 (M28-5, 기획 발표 PPT): 주차 자리(`spots`)에 **알바가 안 탄 지게차**가 서 있다 = 가진 대수(SiteExpansion.Forklifts) − 지게차 알바 수.
    /// 지게차 구역을 놓아야 컴퓨터 `구역` 탭에서 지게차를 살 수 있다. 지게차 운반 규칙(D 가구)은 그대로 — 기획 뒤.
    /// 지게차 모델(`forkliftModel`)은 자리마다 처음 한 번 만들어 켜고 끈다.
    /// </summary>
    public sealed class ForkliftYard : MonoBehaviour
    {
        [SerializeField, Tooltip("주차 자리 (지게차가 서는 곳 · 방향)")] Transform[] spots;
        [SerializeField, Tooltip("서 있는 지게차 모델 (Prop Forklift)")] GameObject forkliftModel;
        [SerializeField, Tooltip("모델 재질 (M_Prop)")] Material material;

        GameObject[] parked;
        int shown = -1;

        void Update()
        {
            var shop = Site.SiteExpansion.Instance;
            var staff = StaffService.Instance;
            if (shop == null || spots == null || forkliftModel == null) return;
            var part = Economy.PartService.Instance != null ? Economy.PartService.Instance.Part.CurrentValue : 0;
            var idle = Mathf.Clamp(shop.Forklifts - (staff != null ? staff.CountRoleForPart(Data.StaffRole.Forklift, part) : 0), 0, spots.Length); // 지금 파트 지게차 알바만 (M37)
            if (idle == shown) return;
            shown = idle;
            parked ??= new GameObject[spots.Length];
            for (var i = 0; i < spots.Length; i++)
            {
                var on = i < idle;
                if (on && parked[i] == null)
                {
                    parked[i] = Instantiate(forkliftModel, spots[i], false);
                    if (material != null)
                    {
                        foreach (var r in parked[i].GetComponentsInChildren<Renderer>()) r.sharedMaterial = material;
                    }
                    Core.FacilityPop.Play(parked[i].transform);
                }
                if (parked[i] != null) parked[i].SetActive(on);
            }
        }
    }
}
