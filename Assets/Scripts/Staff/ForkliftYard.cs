using UnityEngine;

namespace APC.Staff
{
    /// <summary>
    /// 지게차 구역 (M28-5, 기획 발표 PPT): 주차 자리(`spots`)에 **알바가 안 탄 지게차**가 서 있다 = 가진 대수(SiteExpansion.Forklifts) − 탄 알바 수. 열쇠 받은 알바가 와서 타고, 내릴 때 여기 세운다 (2026-12-10).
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

        internal const float ShadowSize = 2.4f; // 지게차 블롭 그림자 지름 (m) — 탄 알바와 같게
        const float BoardRadius = 2f; // 놓은 곳이 주차 지게차에서 이만큼 안 (m) `임시`

        static readonly System.Collections.Generic.List<ForkliftYard> all = new();

        bool closing;

        /// <summary>열쇠를 줄 수 있는 구역이 있는가 = 놓인 구역 중 보관함으로 치우는 중이 아닌 것 (2026-12-10 사용자).</summary>
        public static bool Open => all.Exists(y => !y.closing);

        /// <summary>보관함으로 치우려고 탄 지게차를 다 세우기를 기다리는 구역이 있는가 (ModulePanel이 그동안 [적용]을 막음).</summary>
        public static bool Closing => all.Exists(y => y.closing);

        /// <summary>그 모듈 안의 지게차 구역을 치우는 중으로 표시 — 열쇠를 못 주고, 다 세우면 ModulePanel이 치운다. 구역이 없으면 false.</summary>
        public static bool Close(Component module)
        {
            var yard = module != null ? module.GetComponentInChildren<ForkliftYard>(true) : null;
            if (yard == null) return false;
            yard.closing = true;
            return true;
        }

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

        /// <summary>지금 서 있는(아무도 안 탄) 지게차 수 = 가진 대수 − 탄 알바 수 (열쇠, 2026-12-10).</summary>
        public static int FreeCount => Site.SiteExpansion.Instance != null ? Mathf.Max(0, Site.SiteExpansion.Instance.Forklifts - StaffWorker.CountRiding()) : 0;

        /// <summary>
        /// 알바가 갈 주차 자리: board = from에서 가장 가까이 서 있는 지게차(없으면 첫 자리에서 기다림), 아니면 세울 빈 자리(다음에 켜지는 것).
        /// 지게차 구역이 없으면 false.
        /// </summary>
        // shortcut: 첫 구역만 본다 — 지게차 구역이 여러 개가 되면 가까운 구역 · 구역별 대수로
        public static bool TryGetSpot(bool board, Vector3 from, out Transform spot)
        {
            spot = null;
            var yard = all.Count > 0 ? all[0] : null;
            if (yard == null || yard.spots == null || yard.spots.Length == 0) return false;
            var shownNow = Mathf.Clamp(FreeCount, 0, yard.spots.Length);
            spot = yard.spots[board ? Mathf.Max(0, NearestShown(yard, from, shownNow)) : Mathf.Min(shownNow, yard.spots.Length - 1)];
            return true;
        }

        /// <summary>
        /// 탈 때 (2026-12-10 사용자): ground에서 가장 가까이 서 있는 지게차 자리를 켜진 것 중 마지막과 맞바꿔 돌려준다 — 탄 뒤 Update가 그것을 끈다 (TryBoard와 같은 방식).
        /// 서 있는 지게차가 없거나 구역이 없으면 null.
        /// </summary>
        public static Transform ClaimForBoard(Vector3 ground)
        {
            var yard = all.Count > 0 ? all[0] : null; // shortcut: 첫 구역만 (TryGetSpot과 같음)
            if (yard == null || yard.spots == null || yard.spots.Length == 0) return null;
            var count = Mathf.Clamp(FreeCount, 0, yard.spots.Length);
            var index = NearestShown(yard, ground, count);
            if (index < 0) return null;
            var last = count - 1;
            (yard.spots[index], yard.spots[last]) = (yard.spots[last], yard.spots[index]);
            if (yard.parked != null) (yard.parked[index], yard.parked[last]) = (yard.parked[last], yard.parked[index]);
            return yard.spots[last];
        }

        /// <summary>켜진 자리(0 ~ count−1) 중 ground에서 가장 가까운 것. 없으면 −1.</summary>
        static int NearestShown(ForkliftYard yard, Vector3 ground, int count)
        {
            var index = -1;
            var best = float.MaxValue;
            for (var i = 0; i < count; i++)
            {
                var d = yard.spots[i].position - ground;
                d.y = 0f;
                if (d.sqrMagnitude >= best) continue;
                best = d.sqrMagnitude;
                index = i;
            }
            return index;
        }

        /// <summary>알바를 놓으면 탈 수 있는 주차 지게차마다 바닥 사각형 (StaffDragger 표시) — 판정 원(BoardRadius)에 꼭 들어가는 크기라 안쪽은 늘 탄다.</summary>
        public static System.Collections.Generic.IEnumerable<Rect> BoardRects()
        {
            var side = BoardRadius * Mathf.Sqrt(2f);
            foreach (var y in all)
            {
                if (y.parked == null) continue;
                for (var i = 0; i < y.shown && i < y.parked.Length; i++)
                {
                    if (y.parked[i] == null || !y.parked[i].activeSelf) continue;
                    var p = y.spots[i].position;
                    yield return new Rect(p.x - side * 0.5f, p.z - side * 0.5f, side, side);
                }
            }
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
            if (shop == null || spots == null || forkliftModel == null) return;
            var idle = Mathf.Clamp(FreeCount, 0, spots.Length); // 탄 알바 수만큼 빠짐 (열쇠 — 옛: 지금 파트 지게차 알바 수)
            if (idle == shown) return;
            shown = idle;
            parked ??= new GameObject[spots.Length];
            for (var i = 0; i < spots.Length; i++)
            {
                var on = i < idle;
                if (on && parked[i] == null)
                {
                    parked[i] = Instantiate(forkliftModel, spots[i], false);
                    foreach (var r in parked[i].GetComponentsInChildren<Renderer>())
                    {
                        if (material != null) r.sharedMaterial = material;
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // 타고 나가면 구운 그림자가 남는다 → 블롭으로 (2026-12-14 사용자)
                    }
                    Visuals.BlobShadow.Attach(parked[i], ShadowSize);
                    Core.FacilityPop.Play(parked[i].transform);
                }
                if (parked[i] != null) parked[i].SetActive(on);
            }
        }
    }
}
