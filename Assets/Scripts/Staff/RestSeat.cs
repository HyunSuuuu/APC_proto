using DG.Tweening;
using TMPro;
using UnityEngine;

namespace APC.Staff
{
    /// <summary>
    /// 휴게실 의자 · 간식 오브젝트 (M31-2 3단계, 2026-11-30): 자리들 + 회복 속도. 같은 모듈의 `RestArea`가 모아 쓴다.
    /// **M44 (2026-12-10, 규칙 1210)**: `vending` = 간식(자판기 음료 · 간식 바구니 과자, 효과 같음) — 앉는 자리가 아니라 쉬러 온 알바가 들러 1개 꺼내는 곳.
    /// 재고 `stockMax`(임시), 비면 플레이어가 `RefillRadius` 안에 들어오면 무료로 가득 채운다. 의자 = 앉는 자리(쓰레기가 놓이면 못 씀).
    /// </summary>
    public sealed class RestSeat : MonoBehaviour
    {
        const float RefillRadius = 1.6f; // `임시` (자리 점에서)
        const float LabelHeight = 2.4f;

        [SerializeField, Tooltip("앉는(서는) 자리. 앞(forward)이 보는 방향")] Transform[] points;
        [SerializeField, Min(0f), Tooltip("간식: 먹으면 바로 줄어드는 스트레스 (1단계, 단계마다 +restStageBonus → 10 · 12 · 14, M50-8 `임시`). 의자(소파)는 안 씀")] float snackRelief = 10f;
        [SerializeField, Tooltip("간식 (자판기 · 간식 바구니): 쉬러 오면 먼저 들러 하나 꺼낸다")] bool vending;
        [SerializeField, Min(1), Tooltip("간식 재고 최대 (M44-4 임시)")] int stockMax = 10;

        TextMeshPro label;

        static readonly System.Collections.Generic.List<RestSeat> all = new();

        /// <summary>켜진 소파 · 간식 전부 (M53-3: 휴게실 방 없이 부지 어디든).</summary>
        public static System.Collections.Generic.IReadOnlyList<RestSeat> All => all;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => all.Clear();

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        public Transform[] Points => points;
        /// <summary>강화 단계 (M46-8, 사무실 PC [설비]). 1 = 처음.</summary>
        public int Stage { get; set; } = 1;

        /// <summary>그 단계 회복 +비율 (0 = 처음, 단계마다 `EconomyConfig.restStageBonus`).</summary>
        public float BonusAt(int stage) => Core.GameManager.Instance.Database.Economy.RestStageBonus * (stage - 1);

        /// <summary>간식: 먹으면 바로 줄어드는 스트레스 (M50-8, 단계 10 · 12 · 14).</summary>
        public float SnackRelief => snackRelief * (1f + BonusAt(Stage));

        /// <summary>소파: 앉아 있으면 회복 배율 (M50-8, 단계 1.0 · 1.2 · 1.4).</summary>
        public float SofaMultiplier => 1f + BonusAt(Stage);
        public bool Vending => vending;
        public int Stock { get; private set; }

        void Awake()
        {
            Stock = stockMax;
            if (vending) label = BuildLabel();
            UpdateLabel();
        }

        /// <summary>간식 1개를 꺼낸다 (재고 없으면 false).</summary>
        public bool TakeOne()
        {
            if (!vending || Stock <= 0) return false;
            Stock--;
            UpdateLabel();
            return true;
        }

        void Update()
        {
            if (!vending || Stock >= stockMax || Logistics.CashCollector.All.Count == 0 || points.Length == 0 || points[0] == null) return;
            var offset = Logistics.CashCollector.All[0].transform.position - points[0].position;
            offset.y = 0f;
            if (offset.sqrMagnitude > RefillRadius * RefillRadius) return;
            Stock = stockMax; // 플레이어가 앞에 오면 무료로 가득 (M44-4)
            UpdateLabel();
            transform.DOKill(true);
            transform.DOPunchScale(Vector3.one * 0.12f, 0.3f, 6, 0.5f).SetLink(gameObject);
        }

        void UpdateLabel()
        {
            if (label == null) return;
            label.text = $"{Stock}/{stockMax}";
            label.color = Stock > 0 ? Color.white : new Color(0.9f, 0.15f, 0.15f);
        }

        TextMeshPro BuildLabel()
        {
            var text = new GameObject("StockLabel").AddComponent<TextMeshPro>();
            text.transform.SetParent(transform, false);
            text.transform.localPosition = Vector3.up * LabelHeight;
            var font = Core.GameManager.Instance != null ? Core.GameManager.Instance.Database.Logistics.ScanFont : null;
            if (font != null) text.font = font;
            text.fontSize = 4f;
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.outlineWidth = 0.2f;
            text.outlineColor = Color.black;
            text.gameObject.AddComponent<UI.Billboard>();
            return text;
        }
    }
}
