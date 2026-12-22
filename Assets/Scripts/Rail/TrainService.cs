using System;
using System.Collections.Generic;
using APC.Data;
using APC.Logistics;
using APC.Site;
using DG.Tweening;
using UnityEngine;

namespace APC.Rail
{
    /// <summary>
    /// 레일을 도는 기차 전부 (전체 맵, Full_설계 3.3): 기관차 + 짐칸(칸마다 상자 8개), 한 방향. 싣거나 내릴 것이 있는 역에만 잠깐 선다.
    /// 앞 기차와 차 길이 + 2m를 지킨다. 물리 · Animator 없이 이 Update 하나가 모두 옮기고, 차량은 다시 쓴다.
    /// </summary>
    public sealed class TrainService : MonoBehaviour
    {
        const int BoxesPerCar = 8; // 가로 2 × 세로 2 × 2층
        const float VehicleLength = 2.2f;
        const float VehicleGap = 0.2f;
        const float SafeGap = 2f;
        const float RideHeight = 0.16f;  // 레일 윗면
        const float FloorHeight = 0.55f; // 짐칸 바닥
        const float BoxStep = 0.8f;      // 상자 높이

        sealed class Train
        {
            public float head; // 기관차 앞 끝의 거리
            public float dwell;
            public float budget;
            public RailStation stop;
            public Transform engine;
            public readonly List<Transform> cars = new();
            public readonly List<(Cargo cargo, RailStation from)> slots = new(); // 짐칸 자리 (빈 자리 = null)
        }

        public static TrainService Instance { get; private set; }

        readonly List<Train> trains = new();
        readonly Stack<Transform> spareEngines = new();
        readonly Stack<Transform> spareCars = new();

        /// <summary>산 기차 수 (0 = 기차가 아직 안 열림) · 기차마다 짐칸 수 · 속도(m/s).</summary>
        public int Owned { get; private set; }
        public int Cars { get; private set; }
        public float Speed { get; private set; }

        /// <summary>지금 도는 기차 수 (레일이 짧으면 산 것보다 적다).</summary>
        public int Running => trains.Count;

        static FullMapConfig Config => FullMap.Instance.Config;
        float TrainLength => (Cars + 1) * (VehicleLength + VehicleGap) - VehicleGap;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        void Awake() => Instance = this;

        void Start()
        {
            RailTrack.Instance.Changing += ReturnAll;
            RailTrack.Instance.Changed += Rebuild;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>기차 수 · 짐칸 · 속도를 바꾼다 (랜드마크 구매).</summary>
        public void Configure(int owned, int cars, float speed)
        {
            Owned = owned;
            Cars = cars;
            Speed = speed;
            Rebuild();
        }

        void Rebuild()
        {
            var loop = RailTrack.Instance.Loop;
            var fit = loop == null || Owned == 0 ? 0 : Mathf.Clamp(Mathf.FloorToInt((loop.Length - 1f) / (TrainLength + SafeGap)), 1, Owned);
            while (trains.Count > fit) Remove(trains[^1]);
            while (trains.Count < fit) Add(loop.Length);
            foreach (var train in trains)
            {
                while (train.cars.Count < Cars) train.cars.Add(Take(spareCars, Config.TrainCar));
                while (train.slots.Count < Cars * BoxesPerCar) train.slots.Add(default);
                Place(train, loop);
            }
        }

        /// <summary>가장 넓은 빈틈 가운데에 새 기차를 넣는다.</summary>
        void Add(float length)
        {
            var head = 0f;
            var widest = 0f;
            foreach (var train in trains)
            {
                var gap = GapAhead(train, length);
                if (gap <= widest) continue;
                widest = gap;
                head = train.head + gap * 0.5f;
            }
            trains.Add(new Train { head = Mathf.Repeat(head, length), engine = Take(spareEngines, Config.TrainEngine) });
        }

        void Remove(Train train)
        {
            ReturnLoad(train);
            trains.Remove(train);
            Keep(spareEngines, train.engine);
            foreach (var car in train.cars) Keep(spareCars, car);
        }

        Transform Take(Stack<Transform> spare, GameObject prefab)
        {
            if (spare.Count == 0) return Instantiate(prefab, transform).transform;
            var t = spare.Pop();
            t.gameObject.SetActive(true);
            return t;
        }

        static void Keep(Stack<Transform> spare, Transform t)
        {
            t.gameObject.SetActive(false);
            spare.Push(t);
        }

        // ── 달리기 ───────────────────────────────────────────

        void Update()
        {
            var deltaTime = Time.deltaTime;
            var loop = RailTrack.Instance.Loop;
            if (deltaTime <= 0f || loop == null) return;
            foreach (var train in trains)
            {
                if (train.dwell > 0f)
                {
                    Dwell(train, deltaTime);
                    continue;
                }
                Move(train, loop, deltaTime);
                Place(train, loop);
            }
        }

        void Move(Train train, RailLoop loop, float deltaTime)
        {
            var step = Speed * deltaTime;
            if (trains.Count > 1) step = Mathf.Min(step, Mathf.Max(0f, GapAhead(train, loop.Length) - TrainLength - SafeGap));
            var middle = TrainLength * 0.5f;
            RailStation stop = null;
            foreach (var station in RailStation.All) // 이번 걸음에 지나는 첫 역
            {
                if (!station.OnRail) continue;
                var ahead = Mathf.Repeat(station.At + middle - train.head, loop.Length); // 기차 가운데가 역 앞에 오게
                if (ahead < 0.001f || ahead > step || !HasWork(train, station)) continue;
                step = ahead;
                stop = station;
            }
            train.head = Mathf.Repeat(train.head + step, loop.Length);
            if (stop == null) return;
            train.stop = stop;
            train.dwell = Config.StationStop;
            train.budget = 0f;
        }

        /// <summary>앞 기차 머리까지의 거리 (혼자면 한 바퀴).</summary>
        float GapAhead(Train train, float length)
        {
            var gap = length;
            foreach (var other in trains) if (other != train) gap = Mathf.Min(gap, Mathf.Repeat(other.head - train.head, length));
            return gap;
        }

        static void Place(Train train, RailLoop loop)
        {
            var at = train.head - VehicleLength * 0.5f;
            PutOnRail(train.engine, loop, at);
            for (var i = 0; i < train.cars.Count; i++) PutOnRail(train.cars[i], loop, at - (i + 1) * (VehicleLength + VehicleGap));
        }

        static void PutOnRail(Transform t, RailLoop loop, float distance)
        {
            loop.Sample(distance, out var p, out var r);
            p.y = RideHeight;
            t.SetPositionAndRotation(p, r);
        }

        // ── 싣고 내리기 ───────────────────────────────────────

        void Dwell(Train train, float deltaTime)
        {
            train.dwell -= deltaTime;
            if (train.stop == null || !train.stop.isActiveAndEnabled || !train.stop.OnRail) return;
            train.budget += deltaTime * train.slots.Count * 2f / Config.StationStop; // 서 있는 동안 다 내리고 다 실을 만큼
            while (train.budget >= 1f)
            {
                train.budget -= 1f;
                if (!UnloadOne(train) && !LoadOne(train)) return;
            }
        }

        static bool HasWork(Train train, RailStation station) => Leaving(train, station) >= 0 || EmptySlot(train) >= 0 && Boarding(station) >= 0;

        /// <summary>이 역에 내릴 상자 자리. 없거나 내리는 자리가 가득이면 −1 (다음 바퀴에 다시).</summary>
        static int Leaving(Train train, RailStation station)
        {
            if (!station.Arrivals.HasSpace) return -1;
            for (var i = 0; i < train.slots.Count; i++)
            {
                var cargo = train.slots[i].cargo;
                if (cargo != null && RailStation.DestinationOf(cargo.Item, cargo.Origin) == station) return i;
            }
            return -1;
        }

        /// <summary>이 역에서 태울 상자 번호 (먼저 놓인 것부터). 내릴 역이 없거나 가득이면 안 태운다.</summary>
        static int Boarding(RailStation station)
        {
            var items = station.Boarding.Items;
            for (var i = 0; i < items.Count; i++)
            {
                var to = RailStation.DestinationOf(items[i].Item, items[i].Origin);
                if (to != null && to != station && to.Arrivals.HasSpace) return i;
            }
            return -1;
        }

        static int EmptySlot(Train train)
        {
            for (var i = 0; i < train.slots.Count; i++) if (train.slots[i].cargo == null) return i;
            return -1;
        }

        static bool UnloadOne(Train train)
        {
            var i = Leaving(train, train.stop);
            if (i < 0) return false;
            var cargo = train.slots[i].cargo;
            train.slots[i] = default;
            train.stop.Arrivals.Store(cargo);
            return true;
        }

        static bool LoadOne(Train train)
        {
            var slot = EmptySlot(train);
            var i = slot < 0 ? -1 : Boarding(train.stop);
            if (i < 0) return false;
            var cargo = train.stop.Boarding.TakeAt(i);
            train.slots[slot] = (cargo, train.stop);
            RailStation.MarkTransit();
            var place = slot % BoxesPerCar;
            var t = cargo.transform;
            t.DOKill(); // 역 더미로 뛰어오르던 중이면
            t.SetParent(train.cars[slot / BoxesPerCar], true);
            t.DOLocalJump(new Vector3((place & 1) == 0 ? -0.4f : 0.4f, FloorHeight + place / 4 * BoxStep, (place & 2) == 0 ? 0.5f : -0.5f), 1f, 1, 0.3f);
            t.DOLocalRotateQuaternion(Quaternion.identity, 0.3f);
            return true;
        }

        /// <summary>실린 상자를 처음 태운 역의 싣는 자리로 돌려놓는다 (그 역이 없으면 가장 가까운 역). 자리가 넘쳐도 받는다.</summary>
        static void ReturnLoad(Train train)
        {
            for (var i = 0; i < train.slots.Count; i++)
            {
                var (cargo, from) = train.slots[i];
                if (cargo == null) continue;
                train.slots[i] = default;
                var home = from != null && from.isActiveAndEnabled ? from : RailStation.Nearest(cargo.transform.position);
                home.Boarding.Store(cargo); // 역은 늘 하나 이상 있다 (마지막 역은 못 치움 — ObjectPlacer)
            }
            train.dwell = 0f;
            RailStation.MarkTransit();
        }

        void ReturnAll()
        {
            foreach (var train in trains) ReturnLoad(train);
        }

        public void ForEachCargo(Action<Cargo> visit)
        {
            foreach (var train in trains)
                foreach (var slot in train.slots) if (slot.cargo != null) visit(slot.cargo);
        }
    }
}
