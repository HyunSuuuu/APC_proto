using System.Collections.Generic;
using APC.Data;
using APC.Interaction;
using APC.Logistics;
using APC.Site;
using UnityEngine;

namespace APC.Rail
{
    /// <summary>
    /// 역 (전체 맵, Full_설계 3.2): 레일 옆 1m 안에 놓는 승강장. 상자는 쌓아 두지 않는다 — 사람이 든 채 기다렸다가 서 있는 기차에 싣고 내린다(`PlatformZone`).
    /// 상자가 내릴 곳은 역이 아니라 구역(`District`)이다. 성 맵은 `WorkZone`, 그 밖은 역마다 하나. 역원 1명은 깃발만 든다.
    /// </summary>
    public sealed class RailStation : MonoBehaviour
    {
        [SerializeField, Tooltip("사람이 서는 자리 — 레일 반대쪽으로 돌린다")] PlatformZone platform;

        /// <summary>레일과 이만큼(m) 안이어야 한다.</summary>
        public const float RailReach = 1f;
        const float CrewOffset = 1.25f; // 레일 가운데에서 역원이 서는 줄까지 (m)
        const float RouteLife = 0.5f; // 내릴 구역을 다시 고르는 간격 — 알바 판단마다 적재함 전부를 훑지 않게
        static readonly Vector2 HalfSize = new(2f, 1f);

        static readonly List<RailStation> Registered = new();
        static readonly Dictionary<BoxKind, (int district, float until)> Routes = new();
        static readonly Dictionary<(ItemDefinition, int origin), int> Transit = new(); // 출처는 int로 — 튜플 안 enum은 해시할 때마다 박싱된다
        static readonly List<(int district, int room)> Rooms = new();
        static int unsortedInTransit;
        static bool transitDirty;
        static int lastNumber;

        public static List<RailStation> All => Registered; // 읽기만 한다 — 구체 타입은 foreach 박싱 방지

        public PlatformZone Platform => platform;

        /// <summary>레일에 닿아 기차가 서는 역인가.</summary>
        public bool OnRail { get; private set; }

        /// <summary>레일 위 거리 (m).</summary>
        public float At { get; private set; }

        /// <summary>이 역이 맡은 구역 (0 = 아직 자리를 안 잡음).</summary>
        public int District { get; private set; }

        Vector3 placedAt;
        RailLoop placedOn;
        StationCrew crew;
        int number;
        float side = 1f; // 레일이 가는 방향의 오른쪽(+1) · 왼쪽(−1)에 역이 있다

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Registered.Clear();
            Routes.Clear();
            Transit.Clear();
            unsortedInTransit = 0;
            transitDirty = false;
            lastNumber = 0;
        }

        void OnEnable()
        {
            if (number == 0) number = ++lastNumber;
            Registered.Add(this);
            placedOn = null;
            Moved();
        }

        void OnDisable()
        {
            Registered.Remove(this);
            Moved();
            if (crew != null) Destroy(crew.gameObject);
            crew = null;
        }

        static void Moved()
        {
            Routes.Clear();
            if (TrainService.Instance != null) TrainService.Instance.Rebind();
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
        }

        /// <summary>지금 레일에 닿아 있는가.</summary>
        internal bool Beside(RailTrack track) => track.Covers(Body, RailReach);

        void Locate(RailTrack track)
        {
            placedOn = track.Loop;
            placedAt = transform.position;
            OnRail = Beside(track);
            At = track.Loop.Nearest(placedAt);
            District = FullMap.Instance.Config.Castle ? (int)CastleStages.StationZones[NearestSpot(placedAt)] : number;
            track.Loop.Sample(At, out var rail, out var rotation);
            side = Vector3.Dot(placedAt - rail, rotation * Vector3.right) >= 0f ? 1f : -1f;
            // 사람이 서는 쪽(−z)이 레일이면 반대로 돌린다 — 알바가 레일 위에서 일하지 않게
            platform.transform.parent.localRotation = Quaternion.Euler(0f, transform.InverseTransformPoint(rail).z < -1f ? 180f : 0f, 0f);
            Moved();
            if (OnRail && crew == null)
            {
                crew = Instantiate(FullMap.Instance.Config.StationCrew, TrainService.Instance.transform).GetComponent<StationCrew>();
                crew.Setup(this);
            }
            else if (crew != null) crew.ToStation();
        }

        static int NearestSpot(Vector3 at)
        {
            var best = 0;
            for (var i = 1; i < CastleStages.Stations.Length; i++)
                if ((CastleStages.Stations[i].At - at).sqrMagnitude < (CastleStages.Stations[best].At - at).sqrMagnitude) best = i;
            return best;
        }

        // ── 역원 자리 ─────────────────────────────────────────

        internal bool HasTrack => placedOn != null;

        /// <summary>레일을 따라 along(m, 역 앞 = 0)만큼 간 자리의 레일 가운데 · 역원이 서는 줄.</summary>
        internal Vector3 RailPoint(float along)
        {
            placedOn.Sample(At + along, out var p, out _);
            return p;
        }

        internal Vector3 RailSide(float along)
        {
            placedOn.Sample(At + along, out var p, out var rotation);
            return p + rotation * Vector3.right * (side * CrewOffset);
        }

        /// <summary>승강장 끝 바깥의 레일 거리.</summary>
        internal float EndAlong => Mathf.Repeat(placedOn.Nearest(transform.position - transform.right * (HalfSize.x + 0.6f)) - At + placedOn.Length * 0.5f, placedOn.Length) - placedOn.Length * 0.5f;

        /// <summary>그 레일을 깔면 서는 역이 하나도 없는가.</summary>
        public static bool NoneBeside(RailLoop loop)
        {
            if (Registered.Count == 0) return false; // 처음 깔 때
            var points = RailTrack.Points(loop);
            foreach (var station in Registered) if (RailTrack.Covers(points, station.Body, RailReach)) return false;
            return true;
        }

        // ── 내릴 구역 ─────────────────────────────────────────

        /// <summary>그 자리가 든 구역 = 레일에 닿은 가장 가까운 역의 구역. 성 맵 적재함은 위 · 아래로 나뉜다.</summary>
        internal static int DistrictAt(Vector3 at, bool shelf)
        {
            if (shelf && FullMap.Instance.Config.Castle) return (int)(at.z > -55f ? WorkZone.Middle : WorkZone.Lower);
            RailStation best = null;
            foreach (var station in Registered)
                if (station.OnRail && (best == null || (station.transform.position - at).sqrMagnitude < (best.transform.position - at).sqrMagnitude)) best = station;
            return best != null ? best.District : 0;
        }

        /// <summary>그 구역에 서는 역이 있는가.</summary>
        internal static bool HasStop(int district)
        {
            foreach (var station in Registered) if (station.OnRail && station.District == district) return true;
            return false;
        }

        /// <summary>그 종류를 내릴 구역: 받을 곳의 빈자리 − 그리로 정해진 상자(기차 + 손)가 가장 많은 곳. 없으면 0.</summary>
        public static int DistrictFor(ItemDefinition item, CargoOrigin origin)
        {
            CollectRooms(item, origin);
            var kind = BoxKind.Of(item, origin);
            for (var i = Rooms.Count - 1; i >= 0; i--)
            {
                var (district, room) = Rooms[i];
                if (!HasStop(district)) Rooms.RemoveAt(i);
                else Rooms[i] = (district, room - BoundTo(district, kind, true));
            }
            return TrainRules.PickDistrict(Rooms);
        }

        /// <summary>기차에서 내리면 정해진 구역에 바로 놓을 자리가 있는가 (알바가 든 채 서 있지 않게).</summary>
        internal static bool RoomNow(Cargo cargo)
        {
            CollectRooms(cargo.Item, cargo.Origin);
            foreach (var (district, room) in Rooms)
                if (district == cargo.District) return room > BoundTo(district, BoxKind.Of(cargo.Item, cargo.Origin), false);
            return false;
        }

        /// <summary>구역마다 그 종류를 받을 곳의 빈자리 합 → Rooms.</summary>
        static void CollectRooms(ItemDefinition item, CargoOrigin origin)
        {
            Rooms.Clear();
            if (Registered.Count == 0) return;
            if (origin is CargoOrigin.Unscanned or CargoOrigin.Cold or CargoOrigin.Green)
            {
                foreach (var sorter in LandmarkSorter.All)
                    if (LandmarkSorter.OriginOf(sorter.Branch) == origin) AddRoom(DistrictAt(sorter.transform.position, false), sorter.Intake.Capacity - sorter.Intake.Items.Count);
            }
            else if (origin == CargoOrigin.Storage && Warehouse.Instance != null)
            {
                foreach (var shelf in Warehouse.Instance.Shelves) if (shelf.Item == item) AddRoom(DistrictAt(shelf.transform.position, true), shelf.FreeSpace);
            }
        }

        static void AddRoom(int district, int room)
        {
            for (var i = 0; i < Rooms.Count; i++)
            {
                if (Rooms[i].district != district) continue;
                Rooms[i] = (district, Rooms[i].room + room);
                return;
            }
            Rooms.Add((district, room));
        }

        /// <summary>그 구역으로 정해진 상자 수 (손, onTrain이면 기차 위도).</summary>
        static int BoundTo(int district, BoxKind kind, bool onTrain)
        {
            var n = onTrain && TrainService.Instance != null ? TrainService.Instance.CountBound(district, kind) : 0;
            var people = Interactor.All;
            for (var i = 0; i < people.Count; i++)
            {
                if (people[i].Stack == null) continue;
                foreach (var cargo in people[i].Stack.Items) if (cargo.District == district && BoxKind.Of(cargo.Item, cargo.Origin).Equals(kind)) n++;
            }
            return n;
        }

        /// <summary>`DistrictFor`를 잠깐 기억한 값 (알바 판단용).</summary>
        internal static int RouteOf(Cargo cargo)
        {
            var kind = BoxKind.Of(cargo.Item, cargo.Origin);
            if (Routes.TryGetValue(kind, out var route) && Time.time < route.until) return route.district;
            var district = DistrictFor(cargo.Item, cargo.Origin);
            Routes[kind] = (district, Time.time + RouteLife);
            return district;
        }

        /// <summary>여기서 기차에 태울 상자인가: 방금 내린 것 · 상차할 것이 아니고, 다른 구역에 내릴 상자.</summary>
        public bool Boards(Cargo cargo) => OnRail && !cargo.RodeTrain && cargo.Origin != CargoOrigin.Shelf && RouteOf(cargo) is var to && to != 0 && to != District;

        /// <summary>그 상자를 태울 수 있는 가장 가까운 역. 없으면 null (기차가 없는 동안도).</summary>
        public static RailStation NearestFor(Cargo cargo, Vector3 from)
        {
            RailStation best = null;
            if (TrainService.Instance == null || TrainService.Instance.Running == 0) return null;
            foreach (var station in Registered)
                if (station.Boards(cargo) && (best == null || (station.transform.position - from).sqrMagnitude < (best.transform.position - from).sqrMagnitude)) best = station;
            return best;
        }

        /// <summary>기차에서 내린 상자를 그 자리에 놓아도 되는가 — 정해진 구역 안의 적재함 · 투입구만.</summary>
        internal static bool InDistrict(Cargo cargo, Vector3 at, bool shelf) => cargo.District == 0 || cargo.District == DistrictAt(at, shelf);

        /// <summary>이 역 구역의 분류기. 없으면 null.</summary>
        public LandmarkSorter Sorter
        {
            get
            {
                foreach (var sorter in LandmarkSorter.All) if (DistrictAt(sorter.transform.position, false) == District) return sorter;
                return null;
            }
        }

        static readonly List<(BoxKind kind, int count)> Waiting = new();

        /// <summary>여기서 태울 상자를 종류별로: 이 구역 분류기의 나오는 자리(받을 자리까지만) + 승강장에서 사람이 든 것. 다음에 부르면 바뀐다.</summary>
        internal List<(BoxKind kind, int count)> CollectWaiting()
        {
            Waiting.Clear();
            if (Sorter is { } sorter)
                foreach (var line in sorter.Lines)
                {
                    if (!line.isActiveAndEnabled || line.Items.Count == 0) continue;
                    var item = line.Items[0].Item;
                    var origin = line.Kind == StorageKind.Transfer ? line.IntakeOrigin : CargoOrigin.Storage;
                    var to = DistrictFor(item, origin); // Rooms에 구역별 빈자리가 남는다
                    if (to == 0 || to == District) continue;
                    var room = 0;
                    foreach (var one in Rooms) if (one.district != District) room += Mathf.Max(0, one.room);
                    AddWaiting(BoxKind.Of(item, origin), Mathf.Min(line.Items.Count, room));
                }
            var people = platform.Occupants;
            for (var i = 0; i < people.Count; i++)
            {
                var who = people[i];
                if (who.Stack == null || who.RestrictToTarget && (who.Target != platform || !who.AllowDrop)) continue; // 지나가는 알바의 짐을 기다리면 기차와 알바가 서로를 막는다
                foreach (var cargo in who.Stack.Items) if (Boards(cargo)) AddWaiting(BoxKind.Of(cargo.Item, cargo.Origin), 1);
            }
            return Waiting;
        }

        static void AddWaiting(BoxKind kind, int count)
        {
            for (var i = 0; i < Waiting.Count; i++)
            {
                if (!Waiting[i].kind.Equals(kind)) continue;
                Waiting[i] = (kind, Waiting[i].count + count);
                return;
            }
            Waiting.Add((kind, count));
        }

        public int WaitingCount()
        {
            var n = 0;
            foreach (var one in CollectWaiting()) n += one.count;
            return n;
        }

        // ── 기차에 실린 상자 수 (적재함 · 분류기가 넘치게 보내지 않도록 들고 있는 수처럼 센다) ──

        /// <summary>기차 짐이 바뀌었다 — 수와 내릴 구역을 다시 센다.</summary>
        internal static void MarkTransit()
        {
            transitDirty = true;
            Routes.Clear();
        }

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
            if (TrainService.Instance != null) TrainService.Instance.ForEachCargo(CountOne);
        }

        static readonly System.Action<Cargo> CountOne = cargo =>
        {
            if (cargo.Origin == CargoOrigin.Unscanned) unsortedInTransit++;
            var key = (cargo.Item, (int)cargo.Origin);
            Transit[key] = Transit.TryGetValue(key, out var n) ? n + 1 : 1;
        };
    }
}
