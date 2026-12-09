using APC.Data;
using DG.Tweening;
using R3;
using TMPro;
using UnityEngine;

namespace APC.Logistics
{
    /// <summary>
    /// 선반 오브젝트 하나의 보관함 (GDD 7.3 · 19b, M31-2 2026-11-30: 랙 1개 = 선반 오브젝트 1개 — 옛 M20-2는 구역 하나에 랙 4개 통합).
    /// 선반 모델(`ShelfModel`, 바로 아래 자식)에 상자가 실제로 올라가고 수량(3/6)을 표시한다. 앞 작업 줄의 ShelfZone으로 넣고 꺼낸다.
    /// 모델이 여럿이면 칸 순서 = 모델을 돌아가며 하나씩.
    /// </summary>
    public sealed class Shelf : MonoBehaviour, IOverflowStorage
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField, Tooltip("상자 부모 (Shelf 로컬 원점 · 회전 · 크기 그대로인 자식)")] Transform boxRoot;
        [SerializeField] TMP_Text countLabel;
        [SerializeField, Range(0.3f, 1f), Tooltip("선반에 올라간 상자 크기 배율 (선반 칸 밖으로 안 튀어나오게, 2026-12-02)")] float boxScale = 0.8f;

        readonly ReactiveProperty<int> count = new(0);
        CargoPile pile;
        ShelfModel[] models;
        int capacity;

        public ItemDefinition Item { get; private set; }
        public int Capacity => capacity;
        public ReadOnlyReactiveProperty<int> Count => count;
        public bool HasSpace => pile.Count < capacity;
        public int FreeSpace => Mathf.Max(0, capacity - pile.Count);

        /// <summary>선반 모델 수 (A~C 4 · D 랙 4).</summary>
        public int ModelCount => models.Length;

        /// <summary>수량 글자 (떠오르는 알림 글자의 원본으로도 쓴다).</summary>
        public TMP_Text CountLabel => countLabel;

        void Awake()
        {
            models = GetComponentsInChildren<ShelfModel>(true);
            if (models.Length == 0) Debug.LogWarning($"[Shelf] {name} 아래에 선반 모델이 없습니다.", this);
            pile = new CargoPile(boxRoot, SlotPosition);
            StorageOverflow.Attach(gameObject, this, boxRoot, isShelf: true); // 90% 떨림 · 가득 5초 뒤 연기 내며 터짐 (2026-12-09)
        }

        public int Stored => pile.Count;
        public System.Collections.Generic.List<Cargo> Items => pile.Items; // 읽기만

        /// <summary>제자리 칸 수 합 — 넘으면 안에 우겨넣는다.</summary>
        int NaturalSlots
        {
            get
            {
                var n = 0;
                foreach (var model in models) n += model.NaturalSlots;
                return n;
            }
        }

        /// <summary>넘침으로 올라간 상자를 모두 뺀다 (StorageOverflow가 흩뿌린 뒤 Release).</summary>
        public void DumpAll(System.Collections.Generic.List<Cargo> into)
        {
            for (var i = pile.Count - 1; i >= 0; i--) into.Add(pile.RemoveAt(i));
            count.Value = 0;
        }

        void OnDestroy()
        {
            count.Dispose();
            if (Warehouse.Instance != null) Warehouse.Instance.Unregister(this);
        }

        /// <summary>1단계 용량 (랙 1개 = 선반 6 · 팔레트 랙 4, M31-2). 단계 용량은 `CapacityAt`.</summary>
        public int BaseCapacity { get; private set; }

        /// <summary>이 선반의 강화 단계 (M31-2: 선반마다 따로, 1부터). 보관함에 들어가도 유지 (M31-3).</summary>
        public int Stage { get; set; } = 1;

        /// <summary>단계 용량 (GDD 7.3): 단계마다 모델 1개당 `shelfStageStepPerModel`(2)칸씩 → 랙 1개 6 · 8 · 10.</summary>
        public int CapacityAt(int stage) => BaseCapacity + Core.GameManager.Instance.Database.Logistics.ShelfStageStepPerModel * ModelCount * (stage - 1);

        /// <summary>선반 단계 (GDD 7.3): 용량만 바뀌고 모양 · 상자는 그대로.</summary>
        public void SetCapacity(int value)
        {
            capacity = value;
            countLabel.text = $"{count.Value}/{capacity}";
        }

        public void Setup(ItemDefinition item, int shelfCapacity)
        {
            Item = item;
            capacity = shelfCapacity;
            BaseCapacity = shelfCapacity;

            var block = new MaterialPropertyBlock();
            foreach (var model in models)
            {
                if (model.IconRenderer == null) continue;
                model.IconRenderer.GetPropertyBlock(block);
                block.SetColor(BaseColorId, item.TapeColor);
                model.IconRenderer.SetPropertyBlock(block);
            }

            count.Subscribe(n => countLabel.text = $"{n}/{capacity}").AddTo(this);
            Cameras.CameraRig.HideWhenZoomedOut(countLabel, this); // 줌아웃하면 용량 글자 숨김 (2026-11-30)
            if (countLabel.TryGetComponent<UI.Billboard>(out var billboard)) billboard.PullToCamera = StorageOverflow.LabelPull; // 높이 쌓인 상자에 안 가리게
        }

        public void Store(Cargo cargo)
        {
            pile.Add(cargo);
            cargo.transform.DOScale(boxScale, Core.GameManager.Instance.Database.Carry.FlyDuration);
            // 제자리가 다 차면 비뚤게 우겨넣은 모양 (2026-12-09) — 꺼내면 CargoPile.RemoveAt이 되돌림
            if (pile.Count > NaturalSlots) cargo.Visual.localRotation = Quaternion.Euler(Random.Range(-18f, 18f), Random.Range(-35f, 35f), Random.Range(-18f, 18f));
            count.Value = pile.Count;
        }

        // 꺼낸 상자는 원래 크기로, 남은 상자는 당겨지며 크기 트윈이 끊겼으니 선반 크기로 맞춘다
        Cargo Remove(int index)
        {
            var cargo = pile.RemoveAt(index);
            cargo.transform.localScale = Vector3.one;
            cargo.TakenFrom = this;
            foreach (var rest in pile.Items) rest.transform.localScale = Vector3.one * boxScale;
            count.Value = pile.Count;
            return cargo;
        }

        /// <summary>올라간 상자를 모두 없앤다 (배치에서 빼고 [적용], M31-5 — 남은 상자는 삭제).</summary>
        public void ClearCargo()
        {
            Cargo cargo;
            while ((cargo = TakeOne()) != null) cargo.Release();
        }

        /// <summary>맨 마지막에 넣은 상자를 꺼낸다 (M4 수거 존).</summary>
        public Cargo TakeOne()
        {
            if (pile.Count == 0) return null;
            return Remove(pile.Count - 1);
        }

        /// <summary>검수 안 된 상자 수 (M25-2).</summary>
        public int CountUninspected
        {
            get
            {
                var n = 0;
                foreach (var cargo in pile.Items)
                {
                    if (!cargo.Inspected) n++;
                }
                return n;
            }
        }

        /// <summary>검수가 끝난 이 색 상자 수 = 상차로 내보낼 수 있는 수 (M25-2).</summary>
        public int CountReady
        {
            get
            {
                var n = 0;
                foreach (var cargo in pile.Items)
                {
                    if (cargo.Inspected && cargo.Item == Item) n++;
                }
                return n;
            }
        }

        /// <summary>먼저 넣은 상자부터 하나 검수한다 (M25-2). 검수할 것이 없으면 false.</summary>
        public bool InspectNext()
        {
            foreach (var cargo in pile.Items)
            {
                if (cargo.Inspected) continue;
                cargo.Inspect();
                return true;
            }
            return false;
        }

        /// <summary>검수 끝난 이 색 상자를 뒤에서부터 꺼낸다 (상차용, M25-2).</summary>
        public Cargo TakeReady() => TakeLast(c => c.Inspected && c.Item == Item);

        /// <summary>검수에서 색이 틀렸다고 나온 상자 하나의 진짜 색 (M25-3). 없으면 null.</summary>
        public ItemDefinition MisplacedItem
        {
            get
            {
                foreach (var cargo in pile.Items)
                {
                    if (cargo.Inspected && cargo.Item != Item) return cargo.Item;
                }
                return null;
            }
        }

        /// <summary>검수에서 색이 틀렸다고 나온 상자 수 (M25-3).</summary>
        public int CountMisplaced
        {
            get
            {
                var n = 0;
                foreach (var cargo in pile.Items)
                {
                    if (cargo.Inspected && cargo.Item != Item) n++;
                }
                return n;
            }
        }

        /// <summary>색이 틀린 상자 중 그 색을 꺼낸다 (운반이 맞는 선반으로, M25-3).</summary>
        public Cargo TakeMisplaced(ItemDefinition item) => TakeLast(c => c.Inspected && c.Item != Item && c.Item == item);

        Cargo TakeLast(System.Predicate<Cargo> match)
        {
            for (var i = pile.Count - 1; i >= 0; i--)
            {
                if (!match(pile.Items[i])) continue;
                return Remove(i);
            }
            return null;
        }

        // 모델을 돌아가며 한 칸씩 (빈 선반에 하나씩). boxRoot는 Shelf 로컬 원점이라 모델 로컬 TRS로 바로 계산한다
        Vector3 SlotPosition(int index)
        {
            if (models.Length == 0) return Vector3.zero;
            return models[index % models.Length].SlotInParent(index / models.Length);
        }
    }
}
