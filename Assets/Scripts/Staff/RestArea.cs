using System.Collections.Generic;
using UnityEngine;

namespace APC.Staff
{
    /// <summary>
    /// 휴게실 (M27-1, 콘텐츠 기획 엑셀): 스트레스가 가득 찬 알바가 와서 쉬는 곳. 휴게실 모듈(`Module_Rest`) 안에 있다.
    /// **M31-2 3단계 (2026-11-30)**: 자리 · 쓰레기통은 따로 놓는 오브젝트 — 같은 모듈 안의 `RestSeat`(소파 자리 2 · 자판기 자리 1) · `TrashBinZone`을 그때그때 모은다.
    /// **M44 (2026-12-10, 규칙 1210)**: 쉬는 알바 = 빈 의자 자리를 먼저 잡고 → 간식(자판기 · 간식 바구니 중 재고 있는 것 무작위)을 하나 꺼낸 뒤 → 자리에 앉아 회복 →
    /// 다 쉬면 **그 자리에** 쓰레기(`RestTrash`, 간식을 먹었을 때만). 쓰레기가 놓인 자리는 못 쓴다 → 최대 = 의자 자리 수, 모두 차면 휴게실 못 씀 (`Usable`).
    /// 자리가 없으면 줄 자리에서 기다리다 일하러 돌아간다 (StaffWorker). 플레이어가 지나가며 주워 쓰레기통(`TrashBinZone`, 용량 무제한)에 버린다.
    /// 휴게실이 하나라도 켜져 있어야 스트레스가 오른다 (`AnyOpen`).
    /// **M46 (2026-12-11 사용자)**: 위 '그 자리에 쓰레기'를 대체 — 쓰레기는 `trashChance` 확률로 **휴게실 바닥 무작위 자리**에(의자를 막지 않음), 최대 `TrashCapacity` 50.
    /// 50이면 못 씀 + 쉬던 알바 모두 일하러 (StaffWorker.RestBlocked). 상태 = 초록 · 노랑(30~) · 빨강(50) — 쓰레기통 아이콘(TrashBinZone) · 화면 밖이면 캡슐 토스트(RestTrashToast).
    /// </summary>
    public sealed class RestArea : MonoBehaviour
    {
        static readonly List<RestArea> All = new();
        readonly Dictionary<Transform, StaffWorker> taken = new();
        readonly List<RestTrash> trash = new();
        Transform scope;

        [SerializeField, Tooltip("바닥 쓰레기 모델 (Prop/Trash)")] GameObject trashModel;
        [SerializeField, Min(0.1f), Tooltip("바닥 쓰레기 크기 배율 (모델이 0.2m라 작음) `임시`")] float trashScale = 5f;
        [SerializeField, Min(0f), Tooltip("간식을 꺼내는 시간 (초) `임시`")] float vendSeconds = 1.5f;
        [SerializeField, Range(0f, 100f), Tooltip("다 쉰 알바가 쓰레기를 남길 확률 (%) — 시뮬레이션용 `임시` (M46-1)")] float trashChance = 100f;

        /// <summary>쓰레기 최대 — 차면 휴게실 못 씀 (M46-2 `임시`).</summary>
        public const int TrashCapacity = 50;
        /// <summary>이 수부터 노랑 (M46-4 `임시`).</summary>
        public const int TrashYellowAt = 30;
        const float FloorMargin = 1.5f; // 바닥 무작위 자리를 모듈 가장자리(벽)에서 띄움 `임시`
        const float RoomInner = 3.4f; // 방 벽 안쪽 면(3.95m)에서 쓰레기 모델 반 크기(약 0.5m)만큼 안 `임시`

        public enum TrashLevel { Green, Yellow, Red }

        static Sprite[] levelIcons;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
            levelIcons = null;
        }

        /// <summary>휴게실이 하나라도 있다 (없으면 스트레스가 오르지 않음, M27-2).</summary>
        public static bool AnyOpen => All.Count > 0;

        /// <summary>켜진 휴게실 전부 (토스트가 가장 나쁜 곳을 고름).</summary>
        public static IReadOnlyList<RestArea> Open => All;

        public int TrashCount => trash.Count;

        public TrashLevel Level => trash.Count >= TrashCapacity ? TrashLevel.Red : trash.Count >= TrashYellowAt ? TrashLevel.Yellow : TrashLevel.Green;

        /// <summary>상태 아이콘 (`Resources/Breakroom`). 그림이 없으면 null.</summary>
        public static Sprite LevelIcon(TrashLevel level)
        {
            // 그림이 Multiple로 들어와 있어 LoadAll의 첫 조각을 쓴다
            static Sprite Load(string name)
            {
                var sprites = Resources.LoadAll<Sprite>("Breakroom/" + name);
                return sprites.Length > 0 ? sprites[0] : null;
            }
            levelIcons ??= new[] { Load("GreenCheck"), Load("YellowCausion"), Load("RedCausion") };
            return levelIcons[(int)level];
        }
        public float VendSeconds => vendSeconds;

        void Awake()
        {
            var module = GetComponentInParent<Site.SiteModule>();
            scope = module != null ? module.transform : transform; // 오브젝트는 모듈 Content 아래 어디에 놓여도 됨
        }

        void OnEnable() => All.Add(this);

        void OnDisable()
        {
            All.Remove(this);
            taken.Clear();
        }

        void OnDestroy()
        {
            foreach (var piece in trash)
            {
                if (piece != null) Destroy(piece.gameObject);
            }
        }

        RestSeat[] Seats => scope.GetComponentsInChildren<RestSeat>();

        /// <summary>쓰레기가 최대(50) 아래라 쉴 수 있다 (M46-2).</summary>
        public bool Usable => trash.Count < TrashCapacity;

        /// <summary>다 쉰 알바가 `trashChance` 확률로 휴게실 바닥 무작위 자리에 쓰레기 1개를 남긴다 (M46-1 · 2).</summary>
        public void DropTrash()
        {
            if (trashModel == null || !Usable) return;
            if (trashChance <= 0f || Random.value * 100f > trashChance) return; // 100이면 늘 남김
            trash.Add(RestTrash.Spawn(this, trashModel, RandomFloorPoint(), trashScale));
        }

        // shortcut: 모듈 바닥 네모 안 무작위 — 물건 몸체 · 다른 쓰레기와 겹칠 수 있음 (GDD 18장 99 ④), 겹침이 문제면 길 위 점으로 바꾼다
        Vector3 RandomFloorPoint()
        {
            var module = scope.GetComponent<Site.SiteModule>();
            var half = module != null
                ? new Vector2(module.Size.x, module.Size.y) * (module.CellSize * 0.5f) - Vector2.one * FloorMargin
                : Vector2.one * 3f;
            if (module != null && Site.SiteWalls.IsRoom(module)) half = Vector2.Min(half, Vector2.one * RoomInner); // 방 벽 안쪽에만 (2026-12-11 사용자)
            half = Vector2.Max(half, Vector2.zero);
            return scope.TransformPoint(new Vector3(Random.Range(-half.x, half.x), 0f, Random.Range(-half.y, half.y)));
        }

        /// <summary>디버그: 확률 없이 바닥 쓰레기를 count개까지 채움 (DebugMenu, M46).</summary>
        public void DebugFillTrash(int count)
        {
            if (trashModel == null) return;
            count = Mathf.Min(count, TrashCapacity);
            while (trash.Count < count) trash.Add(RestTrash.Spawn(this, trashModel, RandomFloorPoint(), trashScale));
        }

        /// <summary>그 점이 이 휴게실 모듈 바닥 네모 안이다 (토스트: 플레이어가 휴게실 안이면 안 띄움).</summary>
        public bool Contains(Vector3 point)
        {
            var module = scope.GetComponent<Site.SiteModule>();
            if (module == null) return false;
            var local = scope.InverseTransformPoint(point);
            var half = new Vector2(module.Size.x, module.Size.y) * (module.CellSize * 0.5f);
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.z) <= half.y;
        }

        internal void Remove(RestTrash piece) => trash.Remove(piece);

        // 의자 자리가 비었다 (다른 알바가 안 잡음). worker가 이미 잡은 자리면 true
        bool Free(Transform point, StaffWorker worker)
            => point != null && (!taken.TryGetValue(point, out var who) || who == null || who == worker);

        bool HasFreeSeat(StaffWorker worker)
        {
            if (!Usable) return false; // 쓰레기 50 = 못 씀 (M46-2)
            foreach (var seat in Seats)
            {
                if (seat.Vending) continue;
                foreach (var point in seat.Points)
                {
                    if (Free(point, worker)) return true;
                }
            }
            return false;
        }

        /// <summary>어느 휴게실이든 빈 의자 자리가 있다 — 기다리다 돌아간 알바가 다시 쉬러 갈 때 (M44-3).</summary>
        public static bool AnyFreeSeat
        {
            get
            {
                foreach (var area in All)
                {
                    if (area.HasFreeSeat(null)) return true;
                }
                return false;
            }
        }

        /// <summary>가장 가까운 휴게실 — 빈 의자 자리가 있는 곳 먼저, 없으면 가장 가까운 곳(앞에서 기다림). 휴게실이 없으면 null.</summary>
        public static RestArea Nearest(Vector3 from)
        {
            RestArea best = null;
            var bestDistance = float.MaxValue;
            var bestFree = false;
            foreach (var area in All)
            {
                var free = area.HasFreeSeat(null);
                if (bestFree && !free) continue;
                var distance = (area.transform.position - from).sqrMagnitude;
                if (free == bestFree && distance >= bestDistance) continue;
                best = area;
                bestDistance = distance;
                bestFree = free;
            }
            return best;
        }

        /// <summary>빈 의자 자리를 잡는다. 이미 잡은 자리면 그대로. 없거나 쓰레기가 가득이면 null.</summary>
        public Transform TakeSeat(StaffWorker worker)
        {
            if (!Usable) return null;
            foreach (var seat in Seats)
            {
                if (seat.Vending) continue;
                foreach (var point in seat.Points)
                {
                    if (!Free(point, worker)) continue;
                    taken[point] = worker;
                    return point;
                }
            }
            return null;
        }

        /// <summary>재고 있는 간식(자판기 · 간식 바구니) 중 무작위 하나에서 1개를 꺼낸다 → 서는 자리 · 회복 속도. 다 비었으면 null (간식 없이 쉼, M44-4).</summary>
        public Transform TakeSnack(out float recoverPerSecond)
        {
            recoverPerSecond = 0f;
            RestSeat pick = null;
            var count = 0;
            foreach (var seat in Seats)
            {
                if (!seat.Vending || seat.Stock <= 0 || seat.Points.Length == 0 || seat.Points[0] == null) continue;
                if (Random.Range(0, ++count) == 0) pick = seat; // 저수지 뽑기 = 고르게 무작위
            }
            if (pick == null || !pick.TakeOne()) return null;
            recoverPerSecond = pick.RecoverPerSecond;
            return pick.Points[0];
        }

        public void ReleaseSeat(StaffWorker worker)
        {
            Transform mine = null;
            foreach (var pair in taken)
            {
                if (pair.Value == worker) mine = pair.Key;
            }
            if (mine != null) taken.Remove(mine);
        }

        /// <summary>그 자리의 초당 회복량. 자리 오브젝트가 사라졌으면 0.</summary>
        public static float RecoverRate(Transform point)
        {
            var seat = point != null ? point.GetComponentInParent<RestSeat>() : null;
            return seat != null ? seat.RecoverPerSecond : 0f;
        }

        /// <summary>줄 서는 자리 = from에서 가장 가까운 자판기 자리 앞 (줄마다 조금씩 비켜 섬). 자리가 없으면 휴게실 가운데.</summary>
        public Vector3 QueuePosition(int number, Vector3 from)
        {
            Transform nearest = null;
            var bestDistance = float.MaxValue;
            foreach (var seat in Seats)
            {
                if (!seat.Vending) continue;
                foreach (var point in seat.Points)
                {
                    if (point == null) continue;
                    var distance = (point.position - from).sqrMagnitude;
                    if (distance >= bestDistance) continue;
                    nearest = point;
                    bestDistance = distance;
                }
            }
            if (nearest == null) return transform.position;
            // 줄은 자리에서 휴게실 가운데 쪽으로 (2026-12-11 사용자 — 휴게실에 벽이 생겨, 옛 '물건 → 자리' 방향이면 줄이 벽 밖 · 부지 밖으로 나가 길이 없었다)
            var away = scope.position - nearest.position;
            away.y = 0f;
            var forward = away.sqrMagnitude > 0.01f ? away.normalized : -nearest.forward;
            var right = Vector3.Cross(Vector3.up, forward);
            return nearest.position + forward * (1.2f + 0.7f * (number / 4)) + right * (0.7f * (number % 4 - 1.5f));
        }
    }
}
