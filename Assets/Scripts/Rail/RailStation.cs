using System.Collections.Generic;
using APC.Data;
using APC.Logistics;
using UnityEngine;

namespace APC.Rail
{
    /// <summary>
    /// 역 (전체 맵, Full_설계 3.2): 레일 옆 1m 안에 놓는 승강장. 싣는 자리(`boarding`)와 내리는 자리(`arrivals`)가 있다.
    /// 분류기에서 3m 안이면 사람 없이 주고받는다 (내린 분류 전 상자 → 입구, 색별 자리 → 싣는 자리).
    /// 레일을 바꿔 1m 밖이 되면 쉬는 역 — 남은 상자는 내리는 자리로 옮겨 사람이 나른다.
    /// </summary>
    public sealed class RailStation : MonoBehaviour
    {
        [SerializeField, Tooltip("싣는 자리 (StationIn)")] SharedStorage boarding;
        [SerializeField, Tooltip("내리는 자리 (StationOut)")] SharedStorage arrivals;

        /// <summary>레일과 이만큼(m) 안이어야 한다.</summary>
        public const float RailReach = 1f;
        const float SorterReach = 3f;
        const float TransferInterval = 0.1f;
        const float RouteLife = 0.5f; // 목적지를 다시 고르는 간격 — 알바 판단마다 적재함 전부를 훑지 않게
        static readonly Vector2 HalfSize = new(2f, 1f);

        static readonly List<RailStation> Registered = new();
        static readonly Dictionary<(ItemDefinition, int origin), (RailStation station, float until)> Routes = new(); // 출처는 int로 — 튜플 안 enum은 해시할 때마다 박싱된다
        static readonly Dictionary<(ItemDefinition, int origin), int> Transit = new();
        static readonly List<RailStation> Attached = new();
        static readonly List<Vector3> Points = new();
        static readonly List<Vector3> Targets = new();
        static int unsortedInTransit;
        static bool transitDirty;

        public static List<RailStation> All => Registered; // 읽기만 한다 — 구체 타입은 foreach 박싱 방지

        public SharedStorage Boarding => boarding;
        public SharedStorage Arrivals => arrivals;

        /// <summary>레일에 닿아 기차가 서는 역인가.</summary>
        public bool OnRail { get; private set; }

        /// <summary>레일 위 거리 (m).</summary>
        public float At { get; private set; }

        Vector3 placedAt;
        RailLoop placedOn;
        float nextTransfer;
        int nextLine;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Registered.Clear();
            Routes.Clear();
            Transit.Clear();
            unsortedInTransit = 0;
            transitDirty = false;
        }

        void OnEnable()
        {
            Registered.Add(this);
            placedOn = null;
            MarkTransit();
            Routes.Clear();
        }

        void OnDisable()
        {
            Registered.Remove(this);
            MarkTransit();
            Routes.Clear();
        }

        Rect Body
        {
            get
            {
                var half = Mathf.RoundToInt(transform.eulerAngles.y / 90f) % 2 == 0 ? HalfSize : new Vector2(HalfSize.y, HalfSize.x);
                var p = transform.position;
                return new Rect(p.x - half.x, p.z - half.y, half.x * 2f, half.y * 2f);
            }
        }

        void Update()
        {
            var track = RailTrack.Instance;
            if (track != null && track.Loop != null && (placedOn != track.Loop || placedAt != transform.position)) Locate(track); // 배치 화면에서 옮기는 중(멈춘 시간)에도
            if (Time.time < nextTransfer || Time.deltaTime <= 0f) return;
            nextTransfer = Time.time + TransferInterval;
            Exchange();
        }

        /// <summary>지금 레일에 닿아 있는가.</summary>
        internal bool Beside(RailTrack track) => track.Covers(Body, RailReach);

        void Locate(RailTrack track)
        {
            placedOn = track.Loop;
            placedAt = transform.position;
            OnRail = Beside(track);
            At = track.Loop.Nearest(placedAt);
            Routes.Clear();
        }

        /// <summary>그 레일을 깔면 서는 역이 하나도 없는가 (실린 상자를 돌려놓을 곳이 없어진다).</summary>
        public static bool NoneBeside(RailLoop loop)
        {
            if (Registered.Count == 0) return false; // 처음 깔 때
            var points = RailTrack.Points(loop);
            foreach (var station in Registered) if (RailTrack.Covers(points, station.Body, RailReach)) return false;
            return true;
        }

        // ── 목적지 ───────────────────────────────────────────

        /// <summary>그 상자를 내릴 역 = 받을 곳(분류기 · 빈 적재함 · 그 색 트럭)과 가장 가까운 역. 받을 곳이 없으면 null.</summary>
        public static RailStation DestinationOf(ItemDefinition item, CargoOrigin origin)
        {
            var key = (origin is CargoOrigin.Unscanned or CargoOrigin.Cold or CargoOrigin.Green ? null : item, (int)origin);
            if (Routes.TryGetValue(key, out var route) && Time.time < route.until) return route.station;
            Attached.Clear();
            Points.Clear();
            foreach (var station in Registered)
            {
                if (!station.OnRail) continue;
                Attached.Add(station);
                Points.Add(station.transform.position);
            }
            CollectTargets(item, origin);
            var index = RailRouting.Destination(-1, Points, Targets);
            var found = index >= 0 ? Attached[index] : null;
            Routes[key] = (found, Time.time + RouteLife);
            return found;
        }

        static void CollectTargets(ItemDefinition item, CargoOrigin origin)
        {
            Targets.Clear();
            switch (origin)
            {
                case CargoOrigin.Unscanned or CargoOrigin.Cold or CargoOrigin.Green:
                    foreach (var sorter in LandmarkSorter.All) if (LandmarkSorter.OriginOf(sorter.Branch) == origin) Targets.Add(sorter.Intake.transform.position);
                    break;
                case CargoOrigin.Storage when Warehouse.Instance != null:
                    foreach (var shelf in Warehouse.Instance.Shelves) if (shelf.Item == item && shelf.HasSpace) Targets.Add(shelf.transform.position);
                    break;
                case CargoOrigin.Shelf:
                    foreach (var bay in OutboundBay.All) if (bay.DockedTruck != null && bay.DockedTruck.Order.GetRemaining(item) > 0) Targets.Add(bay.transform.position);
                    break;
            }
        }

        /// <summary>싣는 자리가 받을 상자인가: 방금 내린 것이 아니고, 다른 역에 내릴 상자.</summary>
        public bool Boards(Cargo cargo) => OnRail && !cargo.RodeTrain && DestinationOf(cargo.Item, cargo.Origin) is { } to && to != this;

        // ── 역 · 기차에 있는 상자 수 (적재함 · 분류기가 넘치게 보내지 않도록 들고 있는 수처럼 센다) ──

        internal static void MarkTransit() => transitDirty = true;

        public static int UnsortedInTransit
        {
            get
            {
                CountTransit();
                return unsortedInTransit;
            }
        }

        public static int InTransit(ItemDefinition item, CargoOrigin origin)
        {
            CountTransit();
            return Transit.TryGetValue((item, (int)origin), out var n) ? n : 0;
        }

        /// <summary>그 출처 전부 (품목 상관없이).</summary>
        public static int InTransit(CargoOrigin origin)
        {
            CountTransit();
            var n = 0;
            foreach (var pair in Transit) if (pair.Key.origin == (int)origin) n += pair.Value;
            return n;
        }

        static void CountTransit()
        {
            if (!transitDirty) return;
            transitDirty = false;
            Transit.Clear();
            unsortedInTransit = 0;
            foreach (var station in Registered)
            {
                foreach (var cargo in station.boarding.Items) CountOne(cargo);
                foreach (var cargo in station.arrivals.Items) CountOne(cargo);
            }
            if (TrainService.Instance != null) TrainService.Instance.ForEachCargo(CountOne);
        }

        static readonly System.Action<Cargo> CountOne = cargo =>
        {
            if (cargo.Origin == CargoOrigin.Unscanned) unsortedInTransit++;
            var key = (cargo.Item, (int)cargo.Origin);
            Transit[key] = Transit.TryGetValue(key, out var n) ? n + 1 : 1;
        };

        // ── 자동으로 주고받기 ─────────────────────────────────

        void Exchange()
        {
            // 여기서 더 태워 보낼 데가 없는 상자(이 역이 가장 가까워짐 · 레일에서 떨어짐)는 사람이 집게 내리는 자리로
            if (arrivals.HasSpace)
            {
                for (var i = boarding.Items.Count - 1; i >= 0; i--)
                {
                    var cargo = boarding.Items[i];
                    if (OnRail && DestinationOf(cargo.Item, cargo.Origin) != this) continue;
                    arrivals.Store(boarding.TakeAt(i));
                    break;
                }
            }
            var sorter = NearSorter();
            if (sorter == null) return;
            for (var i = arrivals.Items.Count - 1; i >= 0; i--)
            {
                if (!sorter.Intake.CanAccept(arrivals.Items[i])) continue;
                sorter.Intake.Store(arrivals.TakeAt(i));
                break;
            }
            if (!OnRail || !boarding.HasSpace) return;
            var lines = sorter.Lines;
            for (var k = 0; k < lines.Length; k++) // 색마다 돌아가며
            {
                var line = lines[(nextLine + k) % lines.Length];
                if (!line.isActiveAndEnabled || line.Items.Count == 0 || DestinationOf(line.Item, line.Kind == StorageKind.Transfer ? line.IntakeOrigin : CargoOrigin.Storage) is not { } to || to == this || line.TakeForShelves() is not { } sorted) continue;
                boarding.Store(sorted);
                nextLine = (nextLine + k + 1) % lines.Length;
                break;
            }
        }

        LandmarkSorter NearSorter()
        {
            var body = Body;
            const float reach = LandmarkSorter.HalfSize + SorterReach;
            foreach (var sorter in LandmarkSorter.All)
            {
                var p = sorter.transform.position;
                if (body.xMin <= p.x + reach && body.xMax >= p.x - reach && body.yMin <= p.z + reach && body.yMax >= p.z - reach) return sorter;
            }
            return null;
        }

        /// <summary>역을 치우기 직전: 쌓인 상자를 가장 가까운 다른 역으로 넘긴다.</summary>
        public void HandOver()
        {
            var to = Nearest(transform.position, this);
            if (to == null) return;
            while (boarding.Items.Count > 0) to.boarding.Store(boarding.TakeAt(boarding.Items.Count - 1));
            while (arrivals.Items.Count > 0) to.arrivals.Store(arrivals.TakeAt(arrivals.Items.Count - 1));
        }

        public static RailStation Nearest(Vector3 from, RailStation except = null)
        {
            RailStation best = null;
            var bestDistance = float.MaxValue;
            foreach (var station in Registered)
            {
                var d = (station.transform.position - from).sqrMagnitude;
                if (station == except || d >= bestDistance) continue;
                best = station;
                bestDistance = d;
            }
            return best;
        }
    }
}
