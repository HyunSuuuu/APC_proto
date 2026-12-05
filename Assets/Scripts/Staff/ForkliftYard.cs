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

        const float BoardRadius = 2f; // 놓은 곳이 주차 지게차에서 이만큼 안 (m) `임시`

        static readonly System.Collections.Generic.List<ForkliftYard> all = new();

        void OnEnable() => all.Add(this);

        void OnDisable() => all.Remove(this);

        /// <summary>
        /// 알바를 주차 지게차 위에 놓음 (M38-3, GDD 5.1): ground 가까이 서 있는 지게차를 찾아 그 자리를 돌려준다.
        /// 그 지게차가 다음에 숨는 자리(켜진 것 중 마지막)가 되게 맞바꾼다 — 지게차 알바가 늘면 Update가 바로 그것을 끈다.
        /// </summary>
        public static bool TryBoard(Vector3 ground, out Transform spot)
        {
            spot = null;
            var yard = Nearest(ground, out var index);
            if (yard == null) return false;
            var last = Mathf.Min(yard.shown, yard.parked.Length) - 1;
            (yard.spots[index], yard.spots[last]) = (yard.spots[last], yard.spots[index]);
            (yard.parked[index], yard.parked[last]) = (yard.parked[last], yard.parked[index]);
            spot = yard.spots[last];
            return true;
        }

        /// <summary>ground 가까이 주차 지게차가 있는가 (StaffDragger 표시용 — TryBoard와 달리 아무것도 안 바꾼다).</summary>
        public static bool CanBoard(Vector3 ground) => Nearest(ground, out _) != null;

        static ForkliftYard Nearest(Vector3 ground, out int index)
        {
            index = -1;
            var best = BoardRadius * BoardRadius;
            ForkliftYard yard = null;
            foreach (var y in all)
            {
                if (y.parked == null) continue;
                for (var i = 0; i < y.shown && i < y.parked.Length; i++)
                {
                    if (y.parked[i] == null || !y.parked[i].activeSelf) continue;
                    var d = y.spots[i].position - ground;
                    d.y = 0f;
                    if (d.sqrMagnitude >= best) continue;
                    best = d.sqrMagnitude;
                    yard = y;
                    index = i;
                }
            }
            return yard;
        }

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
