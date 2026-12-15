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
    /// **M49 (2026-12-11 사용자)**: 위 '그 자리에 쓰레기'를 대체 — 쓰레기는 `trashChance` 확률로 **휴게실 바닥 무작위 자리**에(의자를 막지 않음), 최대 `TrashCapacity` 50.
    /// 50이면 못 씀 + 쉬던 알바 모두 일하러 (StaffWorker.RestBlocked). 상태 = 초록 · 노랑(30~) · 빨강(50) — 쓰레기통 아이콘(TrashBinZone) · 화면 밖이면 캡슐 토스트(RestTrashToast).
    /// **정원 (2026-12-11 사용자)**: 한 휴게실에 쉬는 알바 최대 `capacity`(10) — 의자 수가 아니라 정원으로 받는다. 빈 의자가 있으면 앉고, 없으면 방 안 바닥 자리에 서서
    /// 쉰다(소파에 안 앉아도 휴게실에 있으면 회복, 속도 `standRecoverPerSecond`). 정원 · 쓰레기 최대는 인스펙터에서 바꾼다.
    /// **M53-3 (2026-12-15 사용자, GDD 11.0)**: 휴게실 방 삭제 — 이 컴포넌트는 부지(SiteGrid)에 **하나만** 두고, 어디에 놓였든 모든 소파 · 간식(`RestSeat.All`)을 쓴다.
    /// 쉬는 곳 = 가장 가까운 빈 소파 자리뿐(서서 쉬기 · 정원 삭제), 간식 = 가장 가까운 재고 있는 것, 자리가 다 차면 소파 앞에서 기다리다 도망(StaffWorker).
    /// 소파가 없으면 스트레스가 오르지 않는다(`AnyOpen`). 위의 방 · 정원 · 바닥 쓰레기 설명은 옛 기록.
    /// </summary>
    public sealed class RestArea : MonoBehaviour
    {
        static readonly List<RestArea> All = new();
        readonly Dictionary<Transform, StaffWorker> taken = new();
        readonly HashSet<StaffWorker> members = new(); // 정원에 든 알바 (앉은 · 선 · 가는 중)
        readonly List<RestTrash> trash = new();
        Transform scope;

        [SerializeField, Tooltip("바닥 쓰레기 모델 (Prop/Trash)")] GameObject trashModel;
        [SerializeField, Min(0.1f), Tooltip("바닥 쓰레기 크기 배율 (모델이 0.2m라 작음) `임시`")] float trashScale = 5f;
        [SerializeField, Min(0f), Tooltip("간식을 꺼내는 시간 (초) `임시`")] float vendSeconds = 1.5f;
        [SerializeField, Range(0f, 100f), Tooltip("다 쉰 알바가 쓰레기를 남길 확률 (%) — 시뮬레이션용 `임시` (M49-1)")] float trashChance = 100f;

        [SerializeField, Min(1), Tooltip("정원 — 이 휴게실에서 동시에 쉬는 알바 최대 (2026-12-11 사용자 `임시`)")] int capacity = 10;
        [SerializeField, Min(1), Tooltip("쓰레기통이 없을 때 쓰레기 최대 — 차면 휴게실 못 씀 (M50-9 `임시`, 있으면 쓰레기통 단계 12 · 20 · 30)")] int noBinTrashCapacity = 12;
        [SerializeField, Min(0.01f), Tooltip("기본 회복 — 간식 없이 쉴 때 초당 줄어드는 스트레스 (2026-12-11 사용자 `임시`)")] float standRecoverPerSecond = 3f;

        int trashCapFrame = -1;
        int trashCap;

        /// <summary>쓰레기 최대 — 차면 휴게실 못 씀. 이 모듈 쓰레기통 중 가장 높은 단계 값(12 · 20 · 30), 없으면 `noBinTrashCapacity` (M50-9). 프레임마다 한 번 셈.</summary>
        public int TrashCapacity
        {
            get
            {
                if (trashCapFrame == Time.frameCount) return trashCap;
                trashCapFrame = Time.frameCount;
                trashCap = noBinTrashCapacity;
                var best = 0;
                foreach (var bin in scope.GetComponentsInChildren<TrashBinZone>())
                {
                    if (bin.Stage <= best) continue;
                    best = bin.Stage;
                    trashCap = bin.CapacityAt(bin.Stage);
                }
                return trashCap;
            }
        }

        /// <summary>이 수부터 노랑 — 최대의 60% (M49-4 · M50-9).</summary>
        public int TrashYellowAt => Mathf.CeilToInt(TrashCapacity * 0.6f);
        const float FloorMargin = 1.5f; // 바닥 무작위 자리를 모듈 가장자리(벽)에서 띄움 `임시`
        const float RoomWallInner = 3.95f; // 방 벽 안쪽 면 (모듈 로컬 m)
        const float SeatInner = 3.6f; // 방 벽 안쪽 면(3.95m)에서 알바 반지름만큼 안 — 휴게 자리가 이 안이어야 쉰다 (GameSave와 같은 값)
        const float RoomInner = 3.4f; // 방 벽 안쪽 면(3.95m)에서 쓰레기 모델 반 크기(약 0.5m)만큼 안 `임시`

        public enum TrashLevel { Green, Yellow, Red }

        static Sprite[] levelIcons;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
            levelIcons = null;
        }

        /// <summary>쉴 소파가 하나라도 있다 (없으면 스트레스가 오르지 않음, M27-2 → M53-3 소파 기준).</summary>
        public static bool AnyOpen
        {
            get
            {
                if (All.Count == 0) return false;
                foreach (var seat in RestSeat.All) if (!seat.Vending) return true;
                return false;
            }
        }

        /// <summary>켜진 휴게실 전부 (토스트가 가장 나쁜 곳을 고름).</summary>
        public static IReadOnlyList<RestArea> Open => All;

        public int TrashCount => trash.Count;

        /// <summary>정원에 든(예약 포함) 알바 수.</summary>
        public int MemberCount => members.Count;

        /// <summary>지금 방 안(벽 안쪽)에 있는 알바 수 — 입간판 글자. 예약이 아니라 들어오면 +1 · 나가면 −1 (2026-12-13 사용자). 벽 없는 모듈이면 모듈 바닥 안.</summary>
        public int InsideCount
        {
            get
            {
                var module = scope.GetComponent<Site.SiteModule>();
                var room = module != null && Site.SiteWalls.IsRoom(module);
                var count = 0;
                foreach (var worker in StaffWorker.All)
                {
                    if (worker == null || !worker.isActiveAndEnabled) continue;
                    var p = worker.transform.position;
                    if (!room) { if (Contains(p)) count++; continue; }
                    var local = scope.InverseTransformPoint(p);
                    if (Mathf.Abs(local.x) <= RoomWallInner && Mathf.Abs(local.z) <= RoomWallInner) count++;
                }
                return count;
            }
        }
        public int Capacity => capacity;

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
            scope = transform; // 부지 하나 (M53-3)
        }

        void OnEnable() => All.Add(this);

        void OnDisable()
        {
            All.Remove(this);
            taken.Clear();
            members.Clear();
        }

        void OnDestroy()
        {
            foreach (var piece in trash)
            {
                if (piece != null) Destroy(piece.gameObject);
            }
        }

        static IReadOnlyList<RestSeat> Seats => RestSeat.All; // 부지 어디든 (M53-3)

        // 자리가 모두 방 벽 안이다 — 방 밖(구역 안) 소파 · 자판기에선 쉬지 않는다 (2026-12-13 사용자). 벽 없는 모듈이면 모듈 전체. 기준은 GameSave.KeepRestSeatInRoom과 같음
        bool InRoom(RestSeat seat)
        {
            var module = scope.GetComponent<Site.SiteModule>();
            if (module == null || !Site.SiteWalls.IsRoom(module)) return true;
            foreach (var point in seat.Points)
            {
                if (point == null) continue;
                var local = scope.InverseTransformPoint(point.position);
                if (Mathf.Abs(local.x) > SeatInner || Mathf.Abs(local.z) > SeatInner) return false;
            }
            return true;
        }

        /// <summary>쉴 수 있다 — M53-3부터 쓰레기는 막지 않는다(소파마다 느려질 뿐, M53-6).</summary>
        public bool Usable => true;

        /// <summary>다 쉰 알바가 `trashChance` 확률로 휴게실 바닥 무작위 자리에 쓰레기 1개를 남긴다 (M49-1 · 2).</summary>
        public void DropTrash()
        {
            return; // M53-6에서 소파 앞 쓰레기로 다시 만든다 (지금은 안 생김)
#pragma warning disable CS0162
            if (trashModel == null || !Usable) return;
            if (trashChance <= 0f || Random.value * 100f > trashChance) return; // 100이면 늘 남김
            trash.Add(RestTrash.Spawn(this, trashModel, RandomFloorPoint(), trashScale));
#pragma warning restore CS0162
        }

        // shortcut: 모듈 바닥 네모 안 무작위 — 물건 몸체 · 다른 쓰레기와 겹칠 수 있음 (GDD 18장 101 ④), 겹침이 문제면 길 위 점으로 바꾼다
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

        /// <summary>디버그: 확률 없이 바닥 쓰레기를 count개까지 채움 (DebugMenu, M49).</summary>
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

        // 빈 소파 자리가 있다 (worker가 이미 잡았으면 true) — M53-3: 정원 대신 소파 자리
        bool HasRoom(StaffWorker worker)
        {
            foreach (var each in Seats)
            {
                if (each.Vending) continue;
                foreach (var point in each.Points) if (Free(point, worker)) return true;
            }
            return false;
        }

        /// <summary>가장 가까운 휴게실 — 정원에 자리가 있는 곳 먼저, 다음 쓸 수 있는(정원만 찬) 곳, 마지막 쓰레기 가득인 곳 (M50-10: 앞에서 기다림). 휴게실이 없으면 null.</summary>
        public static RestArea Nearest(Vector3 from)
        {
            if (!AnyOpen) return null; // 소파가 없으면 쉴 곳 없음 (M53-3)
            RestArea best = null;
            var bestDistance = float.MaxValue;
            var bestRank = -1;
            foreach (var area in All)
            {
                var rank = area.HasRoom(null) ? 2 : area.Usable ? 1 : 0;
                if (rank < bestRank) continue;
                var distance = (area.transform.position - from).sqrMagnitude;
                if (rank == bestRank && distance >= bestDistance) continue;
                best = area;
                bestDistance = distance;
                bestRank = rank;
            }
            return best;
        }

        /// <summary>
        /// 정원에 든다 (2026-12-11 사용자): 빈 의자 자리가 있으면 잡아 seat로(이미 잡은 자리면 그대로), 없으면 seat = null · 방 안 바닥 자리 spot에 선다.
        /// 정원이 찼거나 쓰레기가 가득이면 false.
        /// </summary>
        public bool Join(StaffWorker worker, out Transform seat, out Vector3 spot)
        {
            seat = null;
            spot = transform.position;
            // M53-3: 가장 가까운 빈 소파 자리만 (서서 쉬기 삭제). 이미 잡은 자리가 있으면 그대로
            var from = worker != null ? worker.transform.position : transform.position;
            var best = float.MaxValue;
            foreach (var each in Seats)
            {
                if (each.Vending) continue;
                foreach (var point in each.Points)
                {
                    if (!Free(point, worker)) continue;
                    var d = taken.TryGetValue(point, out var who) && who == worker ? -1f : (point.position - from).sqrMagnitude;
                    if (d >= best) continue;
                    best = d;
                    seat = point;
                }
            }
            if (seat == null) return false;
            ReleaseSeat(worker); // 다른 자리를 잡았던 것은 푼다
            members.Add(worker);
            taken[seat] = worker;
            spot = seat.position;
            return true;
        }

        /// <summary>from에서 가장 가까운 재고 있는 간식(자판기 · 간식 바구니)에서 1개를 꺼낸다 (M53-3, 옛 무작위) → 서는 자리 · 먹으면 바로 줄어드는 양(M50-8). 다 비었으면 null (간식 없이 쉼, M44-4).</summary>
        public Transform TakeSnack(Vector3 from, out float relief)
        {
            relief = 0f;
            RestSeat pick = null;
            var best = float.MaxValue;
            foreach (var seat in Seats)
            {
                if (!seat.Vending || seat.Stock <= 0 || seat.Points.Length == 0 || seat.Points[0] == null) continue;
                var d = (seat.Points[0].position - from).sqrMagnitude;
                if (d >= best) continue;
                best = d;
                pick = seat;
            }
            if (pick == null || !pick.TakeOne()) return null;
            relief = pick.SnackRelief;
            return pick.Points[0];
        }

        public void ReleaseSeat(StaffWorker worker)
        {
            members.Remove(worker);
            Transform mine = null;
            foreach (var pair in taken)
            {
                if (pair.Value == worker) mine = pair.Key;
            }
            if (mine != null) taken.Remove(mine);
        }

        /// <summary>초당 회복 = `standRecoverPerSecond` × 소파 배율 (M50-8: 소파 단계 1.0 · 1.2 · 1.4, 서서 쉬면 1). 간식은 먹을 때 바로 줄어 따로.</summary>
        public float RecoverRate(float sofaMultiplier) => standRecoverPerSecond * sofaMultiplier;

        /// <summary>줄 서는 자리 = from에서 가장 가까운 소파 자리 앞 (M53-3, 옛 자판기 · 줄마다 조금씩 비켜 섬). 자리가 없으면 이 오브젝트 자리.</summary>
        public Vector3 QueuePosition(int number, Vector3 from)
        {
            Transform nearest = null;
            var bestDistance = float.MaxValue;
            foreach (var seat in Seats)
            {
                if (seat.Vending) continue;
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
            // 줄은 소파 자리 앞(앉는 방향) 쪽으로 (M53-3 — 방이 없어 옛 '휴게실 가운데 쪽'은 뜻이 없음)
            var forward = nearest.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.01f ? forward.normalized : Vector3.forward;
            var right = Vector3.Cross(Vector3.up, forward);
            return nearest.position + forward * (1.2f + 0.7f * (number / 4)) + right * (0.7f * (number % 4 - 1.5f));
        }
    }
}
