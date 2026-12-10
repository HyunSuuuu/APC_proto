using System.Collections.Generic;
using APC.Core;
using APC.Data;
using DG.Tweening;
using R3;
using TMPro;
using UnityEngine;

namespace APC.Logistics
{
    /// <summary>보관 더미의 쓰임 (GDD 7.2 · 7.2a).</summary>
    public enum StorageKind
    {
        /// <summary>하차장 팔레트: 트럭에서 꺼낸 일반 화물만 받는다.</summary>
        Pallet,

        // 1~5 = 옛 반품 팔레트 · 재포장 상자 팔레트 · (검수 출력) · 재포장 입력 · 쓰레기 출력 (M23-1 반품 · 쓰레기장 삭제, 2026-11-28) — 프리팹에 저장된 숫자를 지키려고 비워 둠

        /// <summary>스캔 작업대 (스캔 모듈 가운데, 2026-11-24 · M24-2): 하차 칸 공간에서 온 미분류 상자를 받는다. 스캔해 색이 정해지면 그 색 분류대(Sorted)로 옮겨 간다.</summary>
        Scan = 6,

        /// <summary>임시 분류대 (스캔 모듈 모서리, M24-2): `item` 색 상자만 스캔 작업대에서 자동으로 받고, 선반 빈자리만큼 준다 (운반 알바 · 플레이어).</summary>
        Sorted = 7,

        /// <summary>상차 구역 중간 공간 (M24-3, 엑셀 '상자를 갖고 가는 공간'): 선반에서 꺼낸 상자를 받고, 정차 트럭이 남은 만큼 상차 알바 · 플레이어에게 준다.</summary>
        Loading = 8,
    }

    /// <summary>
    /// 공용 보관소 본체 (GDD 7.2). 트럭에서 꺼낸 화물만 받고, 품목을 섞어 바닥 팔레트에 쌓는다.
    /// 존은 따로 있다 — 내려놓기 존(트럭 쪽) / 집기 존(선반 쪽). 스캔 모듈 팔레트도 같은 더미를 쓴다 (`kind`).
    /// </summary>
    public sealed class SharedStorage : MonoBehaviour, IBeltStart, IBeltEnd, IOverflowStorage
    {
        [SerializeField] StorageKind kind = StorageKind.Pallet;
        [SerializeField, Tooltip("분류대(Sorted)가 받는 색 품목 (M24-2). 다른 종류는 비워 둔다")] ItemDefinition item;
        [SerializeField] Transform pileRoot;
        [SerializeField, Tooltip("하차 칸 = 2 × 2 한 층(4개)씩 위로 쌓기 (2026-11-17)")] CargoGridLayout layout = new(2, 2, 0.6f, 0.5f);
        [SerializeField] TMP_Text countLabel;

        static readonly List<SharedStorage> Registered = new();

        readonly ReactiveProperty<int> count = new(0);
        CargoPile pile;
        int capacity;

        // 분류 알바가 집으러 오는 중인 스캔된 상자 수 (품목별, 2026-11-26). 다른 알바 · 플레이어는 이만큼 덜 본다 — 상자 3개에 여러 명이 몰려가던 것
        readonly Dictionary<ItemDefinition, int> plannedBoxes = new();
        static readonly Dictionary<ItemDefinition, int> SkipScratch = new(); // 메인 스레드 · 재진입 없음

        /// <summary>붙어 있는 모든 공용 보관소 (재고 집계용). 모듈 안에 있으므로 스스로 등록한다.</summary>
        public static List<SharedStorage> All => Registered; // 읽기만 한다 — 구체 타입은 foreach 박싱 방지 (2026-11-26)

        public ReadOnlyReactiveProperty<int> Count => count;
        public int Capacity => capacity;
        public List<Cargo> Items => pile.Items; // 읽기만 한다 — 구체 타입은 foreach 박싱 방지 (2026-11-26)
        public StorageKind Kind => kind;

        /// <summary>분류대(Sorted)가 받는 색 품목. 다른 종류는 null.</summary>
        public ItemDefinition Item => item;

        /// <summary>수량 글자 (떠오르는 알림 글자의 폰트 · 모양 원본으로도 쓴다).</summary>
        public TMP_Text CountLabel => countLabel;
        public bool HasSpace => pile.Count < capacity;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Registered.Clear();

        // 보라(D)도 일반 상자와 같은 격자 (2026-12-09 큰 상자 삭제 — 옛 M38-2 절반 크기 · 한 줄 쌓기 없앰)
        void Awake()
        {
            pile = new CargoPile(pileRoot, layout.GetLocalPosition);
            Repair = StorageOverflow.Attach(gameObject, this, pileRoot, isShelf: false).Repair; // 90% 휘청 · 가득 5초 뒤 넘어짐 → 고장 (2026-12-09 · 10)
        }

        /// <summary>넘쳐서 고장 났을 때 수리 (2026-12-10).</summary>
        public StorageRepair Repair { get; private set; }

        public int Stored => pile.Count;

        /// <summary>넘침으로 쌓인 상자를 모두 뺀다 (StorageOverflow가 흩뿌린 뒤 Release).</summary>
        public void DumpAll(List<Cargo> into)
        {
            for (var i = pile.Count - 1; i >= 0; i--) into.Add(Take(i));
            count.Value = 0;
        }

        int savedCapacity; // 고장 난 동안 (용량 0) 원래 용량

        /// <summary>고장 (터진 뒤 수리 전, 2026-12-10): 용량 0 = 받기 · 벨트 · 빈자리 계산이 모두 막힌다.</summary>
        public void SetBroken(bool broken)
        {
            if (broken == (savedCapacity > 0)) return;
            if (broken) (savedCapacity, capacity) = (capacity, 0);
            else (capacity, savedCapacity) = (savedCapacity, 0);
            if (!broken) countLabel.text = $"{count.Value}/{capacity}";
        }

        void Put(Cargo cargo)
        {
            pile.Add(cargo);
            count.Value = pile.Count;
        }

        Cargo Take(int index) => pile.RemoveAt(index);

        // 쌓이는 자리 (첫 두 층, 실행 중엔 용량만큼)
        void OnDrawGizmos()
        {
            var n = Application.isPlaying && capacity > 0 ? capacity : layout.columns * layout.rows * 2;
            CargoGizmos.DrawSlots(pileRoot != null ? pileRoot : transform, layout.GetLocalPosition, n, new Color(1f, 0.8f, 0.2f), CargoGizmos.BoxSize);
        }

        void OnEnable() => Registered.Add(this);

        void OnDisable() => Registered.Remove(this);

        /// <summary>쌓인 상자를 모두 없앤다 (팔레트를 배치에서 빼고 [적용], M31-5 — 남은 상자는 삭제).</summary>
        public void ClearCargo()
        {
            while (pile.Count > 0) pile.RemoveAt(pile.Count - 1).Release();
            count.Value = 0;
        }

        /// <summary>그 품목 보관 수.</summary>
        public int CountOf(ItemDefinition item)
        {
            var n = 0;
            foreach (var cargo in pile.Items)
            {
                if (cargo.Item == item && cargo.State == CargoState.Normal && !cargo.Unsorted) n++; // 미분류 · 금은 그 색 재고가 아니다
            }
            return n;
        }

        void Start()
        {
            var config = GameManager.Instance.Database.Logistics;
            capacity = kind switch
            {
                StorageKind.Scan => config.ScanPalletCapacity,
                StorageKind.Sorted => config.SortPalletCapacity,
                StorageKind.Loading => config.LoadingSpaceCapacity,
                _ => config.SharedStorageCapacity,
            };
            count.Subscribe(n => countLabel.text = $"{n}/{capacity}").AddTo(this);
            Cameras.CameraRig.HideWhenZoomedOut(countLabel, this); // 줌아웃하면 용량 글자 숨김 (2026-11-30)
            if (countLabel.TryGetComponent<UI.Billboard>(out var billboard)) billboard.PullToCamera = StorageOverflow.LabelPull; // 높이 쌓인 상자에 안 가리게
        }

        void OnDestroy() => count.Dispose();

        /// <summary>
        /// 빈자리가 있고: 하차 칸 공간 = **이 하차 칸 트럭**에서 꺼낸 화물 (하차 칸마다 따로, GDD 7.2),
        /// 스캔 팔레트 = 하차 칸 공간에서 꺼낸 미분류 상자.
        /// </summary>
        public bool CanAccept(Cargo cargo)
        {
            if (pile.Count >= capacity) return false;
            return kind switch
            {
                StorageKind.Pallet => cargo.Origin == CargoOrigin.Truck && cargo.Home == this,
                StorageKind.Scan => cargo.Origin == CargoOrigin.Unscanned, // 미분류 · 벨트 스캔 구역에서 색이 정해진 상자 (M20-5)
                StorageKind.Loading => cargo.Origin == CargoOrigin.Shelf && cargo.State == CargoState.Normal && !Warehouse.IsLarge(cargo.Item), // 선반에서 꺼낸 상자 (M24-3). D는 지게차가 트럭에 바로 (M31-8)
                _ => false,
            };
        }

        /// <summary>여기서 꺼낸 상자를 그대로 되돌려 놓을 수 있는가 (플레이어만 — StorageZone, 2026-12-02).</summary>
        public bool CanTakeBack(Cargo cargo) => pile.Count < capacity && ReferenceEquals(cargo.TakenFrom, this) && cargo.Origin == OriginOnTake(cargo);

        /// <summary>벨트 End: 받는 종류이고, 이 더미로 벨트에서 오는 수를 빼도 자리가 남음.</summary>
        public bool Wants(Cargo cargo) => CanAccept(cargo) && BeltRoom > 0;

        /// <summary>벨트로 받을 빈자리 = 용량 − 위 − 이 더미로 바로 들어오는 벨트 위 상자 (분리 지점이 줄을 고를 때도, M40-4).</summary>
        public int BeltRoom => capacity - pile.Count - ConveyorBelt.CountOnBelts(b => ReferenceEquals(b.End, this), _ => true);

        public bool CanTakeFromBelt(Cargo cargo) => CanAccept(cargo);

        /// <summary>
        /// 벨트 Start (GDD 7.10): 사람이 집는 것과 같은 조건(FindForShelves)인 화물 중 End가 원하는 것을 최근 것부터.
        /// </summary>
        public Cargo TakeForBelt(IBeltEnd end)
        {
            for (var i = pile.Count - 1; i >= 0; i--)
            {
                var candidate = pile.Items[i];
                if (!CanGive(candidate) || !ConveyorBelt.Settled(candidate)) continue;
                var before = candidate.Origin;
                candidate.Origin = OriginOnTake(candidate); // End는 출처로 받을지 정한다
                var wanted = end.Wants(candidate);
                candidate.Origin = before;
                if (!wanted) continue;
                var cargo = Take(i);
                cargo.Origin = OriginOnTake(cargo);
                count.Value = pile.Count;
                return cargo;
            }
            return null;
        }

        public void ReceiveFromBelt(Cargo cargo) => Store(cargo);

        /// <summary>벨트 철거 · 회차: 이 더미 출처로 되돌려 쌓는다 (넘침 허용). 하차 칸 공간은 트럭 화물로.</summary>
        public void ReturnFromBelt(Cargo cargo)
        {
            if (kind == StorageKind.Pallet)
            {
                cargo.Origin = CargoOrigin.Truck;
                cargo.Home = this;
            }
            Store(cargo);
        }

        public void Store(Cargo cargo)
        {
            // 스캔 작업대에 색이 정해진 상자가 오면(스캔 완료 · 벨트 스캔 구역) 그 색 분류대로 (M24-2). 분류대가 없으면 작업대에 남김
            if (kind == StorageKind.Scan && !cargo.Unsorted && cargo.State == CargoState.Normal && SortedNear(cargo.Item) is { } sorted)
            {
                sorted.Put(cargo);
                return;
            }
            Put(cargo);
        }

        /// <summary>
        /// 선반에 빈자리가 남은 품목만 꺼낸다 (선반 빈자리 − 이미 들고 가는 수, GDD 7.2 확정 규칙).
        /// 최근에 들어온 것부터 찾는다 (착지한 것 먼저). 없으면 null.
        /// </summary>
        /// <param name="who">집는 사람 — 그 사람이 at 존에 잡아 둔 예약은 빼지 않는다 (2026-11-26). 벨트 · 플레이어 확인은 null.</param>
        public Cargo TakeForShelves(APC.Interaction.Interactor who = null, APC.Interaction.InteractionZone at = null)
        {
            var i = FindForShelves(who, at);
            if (i < 0) return null;

            var cargo = Take(i);
            cargo.Origin = OriginOnTake(cargo);
            cargo.TakenFrom = this;
            count.Value = pile.Count;
            return cargo;
        }

        CargoOrigin OriginOnTake(Cargo cargo) => cargo.Unsorted ? CargoOrigin.Unscanned : kind == StorageKind.Loading ? CargoOrigin.Loading : CargoOrigin.Storage;

        /// <summary>TakeForShelves로 꺼낼 화물이 있는가 (꺼내지 않음, 분류 알바용).</summary>
        public bool HasCargoForShelves(APC.Interaction.Interactor who = null, APC.Interaction.InteractionZone at = null) => FindForShelves(who, at) >= 0;

        /// <summary>
        /// 분류 알바 예약용: 지금 집으면 선반에 갈 화물을 품목별로 최대 max개까지 센다 (꺼내지 않음).
        /// TakeForShelves와 같은 순서(최근 것부터) · 같은 조건. 결과는 plan에 비우고 채운다 (알바가 재사용 — 판단마다 new 방지, 2026-11-26). 합계를 돌려준다.
        /// </summary>
        /// <param name="forklift">true = 모든 색 (지게차, 2026-12-09), false = D 말고만 (운반 알바, M31-8).</param>
        public int PlanForShelves(int max, Dictionary<ItemDefinition, int> plan, bool forklift = false)
        {
            plan.Clear();
            FillSkip(null, null);
            var total = 0;
            for (var i = pile.Count - 1; i >= 0 && total < max; i--)
            {
                var item = pile.Items[i].Item;
                if (pile.Items[i].State != CargoState.Normal || pile.Items[i].Unsorted) continue; // 미분류는 스캔해야 집는다 (GDD 7.2a)
                if (!forklift && Warehouse.IsLarge(item)) continue;
                if (SkipPlanned(item)) continue; // 다른 분류 알바가 이미 계획한 상자
                plan.TryGetValue(item, out var taken);
                if (ShelfAllowance(item) - taken <= 0) continue;
                plan[item] = taken + 1;
                total++;
            }
            return total;
        }

        int FindForShelves(APC.Interaction.Interactor who, APC.Interaction.InteractionZone at)
        {
            FillSkip(who, at);
            var flying = -1; // 아직 날아오는 중인 상자는 쌓인 상자가 없을 때만 — 하차 트럭이 방금 쏟은 상자가 먼저 집혔다 (2026-12-02)
            for (var i = pile.Count - 1; i >= 0; i--)
            {
                var candidate = pile.Items[i];
                if (candidate.State == CargoState.Normal && !candidate.Unsorted && SkipPlanned(candidate.Item)) continue;
                if (!CanGive(candidate, who, at)) continue;
                if (Time.time >= candidate.LandedAt) return i;
                if (flying < 0) flying = i;
            }
            return flying;
        }

        /// <summary>분류 알바가 이 더미에서 집을 상자를 예약한다 (출발할 때, 품목별).</summary>
        public void ReserveBoxes(ItemDefinition item, int count)
        {
            plannedBoxes.TryGetValue(item, out var n);
            plannedBoxes[item] = n + count;
        }

        public void UnreserveBoxes(ItemDefinition item, int count)
        {
            if (!plannedBoxes.TryGetValue(item, out var n)) return;
            if (n - count > 0) plannedBoxes[item] = n - count;
            else plannedBoxes.Remove(item);
        }

        /// <summary>품목별로 건너뛸 수 = 계획된 상자 − 집는 사람 자신의 예약 (같은 품목 상자는 서로 바꿔도 되므로 위에서부터 그만큼 남의 몫으로 본다).</summary>
        void FillSkip(APC.Interaction.Interactor who, APC.Interaction.InteractionZone at)
        {
            SkipScratch.Clear();
            foreach (var pair in plannedBoxes)
            {
                var skip = pair.Value - (who != null ? who.Reserved(at, pair.Key) : 0);
                if (skip > 0) SkipScratch[pair.Key] = skip;
            }
        }

        static bool SkipPlanned(ItemDefinition item)
        {
            if (item == null || !SkipScratch.TryGetValue(item, out var skip)) return false;
            if (skip > 1) SkipScratch[item] = skip - 1;
            else SkipScratch.Remove(item);
            return true;
        }

        // ── 하차 스캔 (GDD 7.2a, M17-4) ─────────────────────────────

        /// <summary>미분류 상자 수.</summary>
        public int UnsortedCount
        {
            get
            {
                var n = 0;
                foreach (var cargo in pile.Items)
                {
                    if (cargo.Unsorted) n++;
                }
                return n;
            }
        }

        /// <summary>스캔해서 색을 정할 수 있는가: 미분류가 있고, 남은 빈자리가 있는 보관 색이 하나라도 있다.</summary>
        public bool CanScan => UnsortedCount > 0 && AnyScanRoom(this);

        /// <summary>스캔 결과로 나올 수 있는 색 = 선반이 놓인 색. D 가구는 `Warehouse.LargeOpen`일 때만 (M31-8 — 옛: D 제외, D 전용 트럭).</summary>
        static void CollectScanColors(List<CompanyDefinition> into)
        {
            into.Clear();
            var warehouse = Warehouse.Instance;
            if (warehouse == null) return;
            var largeOpen = Warehouse.LargeOpen;
            foreach (var company in GameManager.Instance.Database.Companies)
            {
                if (company == null || (company.IsLarge && !largeOpen) || company.Items.Count == 0) continue;
                if (warehouse.HasShelf(company.Items[0])) into.Add(company);
            }
        }

        static readonly List<CompanyDefinition> ScanColors = new();

        /// <summary>남은 빈자리가 있는 보관 색이 하나라도 있나 (스캔 게이지가 찰 수 있나). station = 그 작업대 (분류대는 같은 모듈 것만 셈).</summary>
        public static bool AnyScanRoom(SharedStorage station = null)
        {
            CollectScanColors(ScanColors);
            foreach (var company in ScanColors)
            {
                if (ScanRoom(company.Items[0], station) > 0) return true;
            }
            return false;
        }

        /// <summary>
        /// 그 색으로 더 스캔해 줄 수 있는 수 = 선반 빈자리 − 하차 칸 공간에 그 색으로 스캔돼 있는 상자 − 들고 가는 상자 (선반행 · 회차 되돌릴 상차용).
        /// 보관 알바 예약은 공간에 있는 상자를 예약한 것이라 따로 빼지 않는다 (두 번 빠지지 않게).
        /// </summary>
        /// <param name="station">스캔하는 작업대 — 분류대 빈자리는 그 작업대 모듈 것만 (2026-12-02, 스캔 구역 2개). null = 모든 분류대.</param>
        public static int ScanRoom(ItemDefinition item, SharedStorage station = null)
        {
            var warehouse = Warehouse.Instance;
            if (warehouse == null) return 0;
            var room = warehouse.GetShelfFreeSpace(item) - Warehouse.CountCarried(item, CargoOrigin.Storage) - Warehouse.CountCarried(item, CargoOrigin.Shelf);
            foreach (var storage in Registered)
            {
                if (storage.kind is StorageKind.Scan or StorageKind.Sorted) room -= storage.CountOf(item); // 작업대 · 분류대에 그 색으로 스캔돼 기다리는 상자
            }
            // 벨트 스캔 구역에서 색이 정해져 스캔 팔레트로 가는 중인 상자 (M20-5)
            var onBelt = ConveyorBelt.CountOnBelts(_ => true, c => !c.Unsorted && c.Item == item && c.State == CargoState.Normal); // 벨트는 모두 스캔 작업대로 감 — 지점 앞 구간도 (M40-5)
            room -= onBelt;
            return Mathf.Min(room, SortedFree(item, station) - onBelt); // 분류대 빈자리까지만 (M24-2)
        }

        /// <summary>
        /// 벨트 스캔 구역 (GDD 7.2a M20-5): 상자 1개의 색을 정한다 — `RevealUnsorted`와 같은 규칙(남은 빈자리 ≥ 1인 색 가중치).
        /// 정할 색이 없으면 false (상자는 미분류로 남아 기다린다).
        /// </summary>
        public static bool RevealOne(Cargo cargo, int accuracy = 100)
        {
            if (!cargo.Unsorted) return false;
            CollectScanColors(ScanColors);
            var room = new Dictionary<CompanyDefinition, int>();
            var total = 0f;
            foreach (var company in ScanColors)
            {
                room[company] = ScanRoom(company.Items[0]);
                if (room[company] > 0) total += company.Weight;
            }
            if (total <= 0f) return false;
            var truth = PickColor(ScanColors, room);
            RevealAs(cargo, truth, MisscanColor(truth, accuracy, room), 0f);
            return true;
        }

        /// <summary>
        /// 스캔 완료 (GDD 7.2a): 지금 공간에 있는 미분류 상자 전부의 색을 정한다.
        /// 남은 빈자리 ≥ 1인 지어진 보관 색 중에서 색 가중치(6.2)로. 남은 빈자리가 모두 0이면 나머지는 미분류로 남는다.
        /// 겉모습은 상자마다 `scanRevealInterval` 간격으로 바뀐다. 정한 수를 돌려준다.
        /// </summary>
        /// <param name="accuracy">스캔한 사람 정확도 % (M25-1). 100 − 정확도 확률로 다른 색으로 잘못 정한다.</param>
        /// <param name="max">이번에 정할 최대 수 (한 번 스캔 상한 `ScanMaxBoxes`, 2026-12-09).</param>
        public int RevealUnsorted(int accuracy = 100, int max = int.MaxValue)
        {
            var config = GameManager.Instance.Database.Logistics;
            CollectScanColors(ScanColors);
            var room = new Dictionary<CompanyDefinition, int>();
            foreach (var company in ScanColors) room[company] = ScanRoom(company.Items[0], this);
            var revealed = 0;
            foreach (var cargo in pile.Items)
            {
                if (revealed >= max) break;
                if (!cargo.Unsorted) continue;
                var total = 0f;
                foreach (var company in ScanColors)
                {
                    if (room[company] > 0) total += company.Weight;
                }
                if (total <= 0f) break; // 넣을 선반이 없음 → 남은 상자는 미분류
                var delay = revealed * config.ScanRevealInterval;
                var picked = PickColor(ScanColors, room);
                var shown = MisscanColor(picked, accuracy, room);
                room[shown]--;
                RevealAs(cargo, picked, shown, delay);
                revealed++;
            }
            MoveRevealedToSorted();
            return revealed;
        }

        /// <summary>
        /// 오분류 (M25-1): (100 − 정확도)% 확률로 진짜 색 대신 보여 줄 다른 색 (남은 빈자리 ≥ 1인 다른 보관 색 중 가중치). 맞으면 진짜 색 그대로.
        /// 다른 색이 없으면 틀릴 수 없다.
        /// </summary>
        static CompanyDefinition MisscanColor(CompanyDefinition truth, int accuracy, Dictionary<CompanyDefinition, int> room)
        {
            if (accuracy >= 100 || truth.IsLarge || Random.Range(0, 100) < accuracy) return truth; // D는 크기가 달라 틀리지 않음 (M31-8)
            var others = new Dictionary<CompanyDefinition, int>(room) { [truth] = 0 };
            foreach (var company in ScanColors)
            {
                if (company.IsLarge) others[company] = 0; // 일반 상자를 D로 잘못 보지도 않음
            }
            foreach (var company in ScanColors)
            {
                if (others[company] > 0) return PickColor(ScanColors, others);
            }
            return truth;
        }

        static void RevealAs(Cargo cargo, CompanyDefinition truth, CompanyDefinition shown, float delay)
            => cargo.Reveal(shown.Items[0], CargoState.Normal, delay, shown == truth ? null : truth.Items[0]);

        /// <summary>작업대에서 색이 정해진 상자를 그 색 분류대로 옮긴다 (M24-2). 분류대가 없는 색은 남긴다.</summary>
        void MoveRevealedToSorted()
        {
            if (kind != StorageKind.Scan) return;
            for (var i = pile.Count - 1; i >= 0; i--)
            {
                var cargo = pile.Items[i];
                if (cargo.Unsorted || cargo.State != CargoState.Normal || SortedNear(cargo.Item) is not { } sorted) continue;
                pile.RemoveAt(i);
                sorted.Put(cargo);
            }
            count.Value = pile.Count;
        }

        /// <summary>그 색 분류대가 하나라도 놓였나 (M31-8 — 보라 분류대가 있어야 D가 열림).</summary>
        public static bool HasSorted(ItemDefinition item)
        {
            foreach (var storage in Registered)
            {
                if (storage.kind == StorageKind.Sorted && storage.item == item) return true;
            }
            return false;
        }

        /// <summary>놓인 모듈 (같은 스캔 구역끼리 묶기).</summary>
        Site.SiteModule Module => GetComponentInParent<Site.SiteModule>();

        /// <summary>그 분류대가 이 작업대 몫인가: 같은 모듈에 그 색 분류대가 있으면 그것만, 없으면 모든 모듈 것.</summary>
        static bool Serves(SharedStorage sorted, ItemDefinition item, Site.SiteModule module, bool ownExists)
            => sorted.kind == StorageKind.Sorted && sorted.item == item && (!ownExists || sorted.Module == module);

        static bool HasOwnSorted(ItemDefinition item, Site.SiteModule module)
        {
            if (module == null) return false;
            foreach (var storage in Registered)
            {
                if (storage.kind == StorageKind.Sorted && storage.item == item && storage.Module == module) return true;
            }
            return false;
        }

        /// <summary>
        /// 이 작업대에서 스캔한 그 색 상자를 보낼 분류대 (자리 있는 것 먼저). 없으면 null.
        /// 같은 모듈 분류대 먼저 — 스캔 구역이 2개면 두 번째 작업대 상자가 첫 번째 구역 분류대로 갔다 (2026-12-02).
        /// </summary>
        SharedStorage SortedNear(ItemDefinition item)
        {
            var module = Module;
            var own = HasOwnSorted(item, module);
            SharedStorage fallback = null;
            foreach (var storage in Registered)
            {
                if (!Serves(storage, item, module, own)) continue;
                if (storage.pile.Count < storage.capacity) return storage;
                fallback ??= storage;
            }
            return fallback;
        }

        /// <summary>그 색 분류대 빈자리 합 (station이 있으면 그 작업대 몫만). 분류대가 하나도 없으면 int.MaxValue (작업대에 남는다).</summary>
        static int SortedFree(ItemDefinition item, SharedStorage station)
        {
            var module = station != null ? station.Module : null;
            var own = HasOwnSorted(item, module);
            var free = 0;
            var any = false;
            foreach (var storage in Registered)
            {
                if (!Serves(storage, item, module, own)) continue;
                any = true;
                free += storage.capacity - storage.pile.Count;
            }
            return any ? free : int.MaxValue;
        }

        /// <summary>색 가중치 비율로 무작위, 남은 빈자리 ≥ 1인 색만.</summary>
        static CompanyDefinition PickColor(List<CompanyDefinition> colors, Dictionary<CompanyDefinition, int> room)
        {
            var total = 0f;
            foreach (var company in colors)
            {
                if (room == null || room[company] > 0) total += company.Weight;
            }
            var roll = Random.value * total;
            CompanyDefinition last = null;
            foreach (var company in colors)
            {
                if (room != null && room[company] <= 0) continue;
                last = company;
                roll -= company.Weight;
                if (roll < 0f) return company;
            }
            return last;
        }

        /// <summary>
        /// 이 화물을 지금 내줘도 되는가. 하차 칸 공간 = 미분류 상자만, 스캔 팔레트에 자리가 있을 때 (스캔은 스캔 모듈에서만, 2026-11-24).
        /// 그 밖 = 스캔된 일반 상자만, 선반 여유가 있을 때.
        /// </summary>
        bool CanGive(Cargo candidate, APC.Interaction.Interactor who = null, APC.Interaction.InteractionZone at = null) => kind switch
        {
            // 플레이어가 이미 든 수는 한도에서 뺀다 — 놓을 곳 없는 상자를 들지 않게 (CarriedIndex.HeldByPlayer, 2026-12-02)
            StorageKind.Pallet => candidate.Unsorted && ScanAllowance() - CarriedIndex.HeldByPlayer(who, null, default, unsortedOnly: true) > 0,
            StorageKind.Loading => candidate.State == CargoState.Normal && LoadingAllowance(candidate.Item) - CarriedIndex.HeldByPlayer(who, candidate.Item, CargoOrigin.Loading) > 0, // 정차 트럭이 남은 만큼 (M24-3)
            _ => !candidate.Unsorted && candidate.State == CargoState.Normal
                 && (who != null ? Warehouse.CanHandle(who, candidate.Item) : !Warehouse.IsLarge(candidate.Item)) // 스캔된 D는 지게차만(벨트도 안 됨), 지게차는 모든 색 (2026-12-09)
                 && ShelfAllowance(candidate.Item) + (who != null ? who.Reserved(at, candidate.Item) : 0)
                    - CarriedIndex.HeldByPlayer(who, candidate.Item, CargoOrigin.Storage) - CarriedIndex.HeldByPlayer(who, candidate.Item, CargoOrigin.Shelf) > 0,
        };

        /// <summary>중간 공간에서 더 꺼내 트럭에 실을 수 있는 수 = 정차 트럭 남은 수 − 이미 꺼내 들고 가는(Loading) 수.</summary>
        static int LoadingAllowance(ItemDefinition item)
        {
            var orders = Orders.OrderService.Instance;
            return orders == null ? 0 : orders.GetDockedRemaining(item) - Warehouse.CountCarried(item, CargoOrigin.Loading);
        }

        /// <summary>중간 공간(Loading)에 있는 그 품목 수 (주문 수요에서 뺀다, M24-3).</summary>
        public static int CountInLoading(ItemDefinition item)
        {
            var n = 0;
            foreach (var storage in Registered)
            {
                if (storage.kind == StorageKind.Loading) n += storage.CountOf(item);
            }
            return n;
        }

        /// <summary>중간 공간 빈자리 합 (보관 알바가 선반에서 옮겨 올지, M24-3).</summary>
        public static int LoadingRoom()
        {
            var free = 0;
            foreach (var storage in Registered)
            {
                if (storage.kind == StorageKind.Loading) free += storage.capacity - storage.pile.Count;
            }
            return free;
        }

        /// <summary>스캔 팔레트에 더 보낼 수 있는 미분류 상자 수 = 스캔 팔레트 빈자리 합 − 들고 가는 · 벨트 위 미분류.</summary>
        public static int ScanAllowance()
        {
            var free = 0;
            foreach (var storage in Registered)
            {
                if (storage.kind == StorageKind.Scan) free += storage.capacity - storage.pile.Count;
            }
            if (free <= 0) return 0;
            free -= ConveyorBelt.CountOnBelts(_ => true, c => c.Unsorted);
            return free - CarriedIndex.Unsorted;
        }

        /// <summary>
        /// 그 품목을 선반에 더 보낼 수 있는 수 = 선반 빈자리 − 이미 들고 가는 수 − 분류 알바 예약
        /// − 선반에서 꺼내 들고 있는 상차용 상자 수(회차하면 되돌릴 자리, M17-1).
        /// </summary>
        public static int ShelfAllowance(ItemDefinition item)
        {
            var warehouse = Warehouse.Instance;
            return warehouse.GetShelfFreeSpace(item) - Warehouse.CountCarried(item, CargoOrigin.Storage) - Warehouse.CountCarried(item, CargoOrigin.Shelf) - warehouse.GetReservedShelfSpace(item);
        }
    }
}
