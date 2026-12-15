using APC.Core;
using DG.Tweening;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// 계약 PC 팝업의 업그레이드 탭 (GDD 5.1 · 9.4). 줄마다 `지금 → 다음` 값과 비용 버튼.
    /// 레벨이 모자라면 `Lv.N 해금`, 돈이 모자라면 버튼이 꺼진다 (보유 재화만, 저금통은 못 씀). 최대면 `최대`.
    /// 열고 닫기 · 게임 멈춤은 ContractPopup이 한다.
    /// </summary>
    public sealed class UpgradePanel : MonoBehaviour
    {
        [System.Serializable]
        struct Row
        {
            public TMP_Text valueLabel;
            public Button buyButton;
            public TMP_Text buyLabel;
        }

        [SerializeField, Tooltip("적재 도구 줄")] Row carryRow;
        [SerializeField, Tooltip("이동 속도 줄")] Row speedRow;
        [SerializeField, Tooltip("켜면 `트럭` 탭: 상차 칸이 있는 색마다 한 줄 — 대수 · 단계, [+1대] · [강화] (2026-12-12 사용자: 구매와 업그레이드 분리, 옛 M46-5 공용 단계 한 줄). speedRow는 숨김")] bool truckPage;

        Row workRow; // 작업 속도 줄 (M46-7) — 씬에 없어 Row1을 복제해 한 줄 아래에

        /// <summary>트럭 탭 한 줄 = 한 색.</summary>
        struct TruckRow
        {
            public TMP_Text name;
            public Row buy;
            public Row upgrade;
            public System.Collections.Generic.List<GameObject> parts; // 켜고 끄기
        }

        readonly System.Collections.Generic.List<TruckRow> truckRows = new();

        void Awake()
        {
            if (truckPage) return; // 트럭 줄은 Refresh에서 색마다 만든다
            workRow = CloneRow();
            workRow.buyButton.onClick.AddListener(() => Buy(PlayerUpgradeKind.WorkSpeed));
            carryRow.buyButton.onClick.AddListener(() => Buy(PlayerUpgradeKind.Carry));
            speedRow.buyButton.onClick.AddListener(() => Buy(PlayerUpgradeKind.MoveSpeed));
        }

        void Start()
        {
            var gm = GameManager.Instance;
            gm.Wallet.Cash.Subscribe(_ => Refresh()).AddTo(this);
            gm.Level.Level.Subscribe(_ => Refresh()).AddTo(this);
            if (truckPage) gm.Upgrades.TrucksChanged.Subscribe(_ => Refresh()).AddTo(this);
        }

        void OnEnable() => Refresh();

        void Buy(PlayerUpgradeKind kind)
        {
            if (!GameManager.Instance.Upgrades.TryBuy(kind)) return;
            var row = kind == PlayerUpgradeKind.MoveSpeed ? speedRow : kind == PlayerUpgradeKind.WorkSpeed ? workRow : carryRow;
            row.valueLabel.rectTransform.DOKill(true);
            row.valueLabel.rectTransform.DOPunchScale(Vector3.one * 0.15f, 0.3f, 6, 0.5f).SetUpdate(true).SetLink(gameObject);
            Refresh();
        }

        void Refresh()
        {
            var gm = GameManager.Instance;
            if (gm == null || gm.Upgrades == null) return;
            if (truckPage)
            {
                RefreshTrucks(gm);
                return;
            }
            // 적재량 · 이동 속도 따로 (M33-2, 2026-12-01 — M32-1의 한 줄 합침을 되돌림)
            Fill(carryRow, PlayerUpgradeKind.Carry, gm, gm.Upgrades.Capacity.ToString(), "개");
            Fill(speedRow, PlayerUpgradeKind.MoveSpeed, gm, gm.Upgrades.MoveSpeed.ToString("0.0"), " m/s");
            Fill(workRow, PlayerUpgradeKind.WorkSpeed, gm, $"+{Mathf.RoundToInt((gm.Upgrades.WorkSpeed - 1f) * 100f)}", "%");
        }

        static void Fill(Row row, PlayerUpgradeKind kind, GameManager gm, string current, string unit)
        {
            var upgrades = gm.Upgrades;
            var name = upgrades.CurrentName(kind);
            if (!upgrades.TryGetNext(kind, out var next))
            {
                row.valueLabel.text = $"{name}  {current}{unit}";
                row.buyLabel.text = "최대";
                row.buyButton.interactable = false;
                return;
            }

            var nextValue = kind == PlayerUpgradeKind.MoveSpeed ? next.value.ToString("0.0") : kind == PlayerUpgradeKind.WorkSpeed ? $"+{Mathf.RoundToInt((next.value - 1f) * 100f)}" : next.value.ToString("0");
            row.valueLabel.text = $"{name}  {current}{unit}  →  {next.name}  {nextValue}{unit}";
            var locked = gm.Level.Level.CurrentValue < next.unlockLevel;
            row.buyLabel.text = locked ? $"Lv.{next.unlockLevel} 해금" : $"₩{next.cost:N0}";
            row.buyButton.interactable = upgrades.CanBuy(kind);
        }

        // ── 트럭 탭 (2026-12-12 사용자) ──

        // 상차 트럭 한 줄 (M56-5 색 없이): `n대 · s단계 (상차장 m곳 × 최대 k대)`, [+1대 ₩] · [강화 ₩] + 하차 트럭 한 줄 (M56-6). 옛 2026-12-12: 색마다 한 줄
        void RefreshTrucks(GameManager gm)
        {
            while (truckRows.Count < 2) truckRows.Add(MakeTruckRow(truckRows.Count));
            FillTruck(truckRows[0], gm);
            FillUnloadTruck(truckRows[1], gm);
        }

        static void FillUnloadTruck(TruckRow row, GameManager gm)
        {
            var upgrades = gm.Upgrades;
            var count = upgrades.UnloadTrucks;
            row.name.text = "하차 트럭";
            row.buy.valueLabel.text = count == 0 ? "없음" : $"{count}대 · {upgrades.UnloadStage}단계  하차장 {Logistics.InboundBay.All.Count}곳 × 최대 {gm.Database.Logistics.InboundTrucksPerDock}대";
            if (count >= upgrades.UnloadTruckCap)
            {
                row.buy.buyLabel.text = "하차장 더 필요";
                row.buy.buyButton.interactable = false;
            }
            else
            {
                var cost = upgrades.UnloadTruckCost;
                row.buy.buyLabel.text = cost == 0 ? "+1대 무료" : $"+1대 ₩{cost:N0}";
                row.buy.buyButton.interactable = upgrades.CanBuyUnloadTruck;
            }
            row.upgrade.buyButton.gameObject.SetActive(false); // 하차 트럭 강화는 M56-7
        }

        static void FillTruck(TruckRow row, GameManager gm)
        {
            var upgrades = gm.Upgrades;
            var count = upgrades.LoadTrucks;
            var stage = upgrades.LoadStage;
            var docks = Logistics.OutboundBay.All.Count;
            row.name.text = "상차 트럭";
            row.buy.valueLabel.text = count == 0 ? "없음" : $"{count}대 · {stage}단계  상차장 {docks}곳 × 최대 {upgrades.LoadTrucksPerDock}대";

            if (count >= upgrades.LoadTruckCap)
            {
                row.buy.buyLabel.text = count >= upgrades.LoadTruckLevelMax ? "최대 대수" : "상차장 더 필요";
                row.buy.buyButton.interactable = false;
            }
            else
            {
                var cost = upgrades.LoadTruckCost;
                row.buy.buyLabel.text = cost == 0 ? "+1대 무료" : $"+1대 ₩{cost:N0}";
                row.buy.buyButton.interactable = upgrades.CanBuyLoadTruck;
            }

            if (!upgrades.TryGetNextLoadStage(out var next))
            {
                row.upgrade.buyLabel.text = "최대 단계";
                row.upgrade.buyButton.interactable = false;
                return;
            }
            var locked = gm.Level.Level.CurrentValue < next.unlockLevel;
            row.upgrade.buyLabel.text = locked ? $"Lv.{next.unlockLevel} 해금" : count == 0 ? "트럭 먼저" : $"강화 ₩{next.cost:N0}";
            row.upgrade.buyButton.interactable = upgrades.CanUpgradeLoadTrucks;
        }

        void BuyTruck(int index, bool upgrade)
        {
            var row = truckRows[index];
            var upgrades = GameManager.Instance.Upgrades;
            if (!(index == 1 ? upgrades.TryBuyUnloadTruck() : upgrade ? upgrades.TryUpgradeLoadTrucks() : upgrades.TryBuyLoadTruck())) return;
            row.buy.valueLabel.rectTransform.DOKill(true);
            row.buy.valueLabel.rectTransform.DOPunchScale(Vector3.one * 0.15f, 0.3f, 6, 0.5f).SetUpdate(true).SetLink(gameObject);
            Refresh();
        }

        // 줄 index: 0 = 씬의 Row0, 그 아래는 Row0을 복제해 Row0 → Row1 간격만큼씩. [강화] = [+1대] 버튼을 왼쪽에 복제
        TruckRow MakeTruckRow(int index)
        {
            var row = new TruckRow { parts = new System.Collections.Generic.List<GameObject>() };
            var parts = new System.Collections.Generic.List<RectTransform>();
            foreach (Transform child in transform) if (child.name.StartsWith("Row0")) parts.Add((RectTransform)child);
            foreach (var src in parts)
            {
                var suffix = src.name.Substring(4);
                var part = src;
                if (index > 0)
                {
                    var row1 = transform.Find("Row1" + suffix) as RectTransform;
                    part = Instantiate(src, transform);
                    part.name = $"Truck{index}{suffix}";
                    part.anchoredPosition = src.anchoredPosition + (row1 != null ? row1.anchoredPosition - src.anchoredPosition : new Vector2(0f, -150f)) * index;
                }
                row.parts.Add(part.gameObject);
                if (suffix == "Name") row.name = part.GetComponent<TMP_Text>();
                if (suffix == "Value") row.buy.valueLabel = part.GetComponent<TMP_Text>();
                if (suffix != "Buy") continue;
                row.buy.buyButton = part.GetComponent<Button>();
                row.buy.buyButton.onClick.RemoveAllListeners();
                row.buy.buyLabel = part.GetComponentInChildren<TMP_Text>(true);
                var copy = Instantiate(part, transform);
                copy.name = $"Truck{index}Upgrade";
                row.parts.Add(copy.gameObject);
                copy.anchoredPosition = part.anchoredPosition - new Vector2(part.rect.width + 16f, 0f);
                row.upgrade.buyButton = copy.GetComponent<Button>();
                row.upgrade.buyButton.onClick.RemoveAllListeners();
                row.upgrade.buyLabel = copy.GetComponentInChildren<TMP_Text>(true);
            }
            var i = index;
            row.buy.buyButton.onClick.AddListener(() => BuyTruck(i, false));
            row.upgrade.buyButton.onClick.AddListener(() => BuyTruck(i, true));
            return row;
        }

        static void SetTruckRowActive(TruckRow row, bool active)
        {
            foreach (var part in row.parts) part.SetActive(active);
        }

        /// <summary>Row1* 자식(Box · Name · Value · Buy)을 Row2*로 복제해 Row0 → Row1 간격만큼 아래에 둔다 (가로 · 세로 판 모두).</summary>
        Row CloneRow()
        {
            var row = new Row();
            var children = new System.Collections.Generic.List<Transform>();
            foreach (Transform child in transform) if (child.name.StartsWith("Row1")) children.Add(child);
            foreach (var src in children)
            {
                var suffix = src.name.Substring(4);
                var row0 = transform.Find("Row0" + suffix) as RectTransform;
                var copy = (RectTransform)Instantiate(src, transform);
                copy.name = "Row2" + suffix;
                var srcRect = (RectTransform)src;
                copy.anchoredPosition = srcRect.anchoredPosition + (row0 != null ? srcRect.anchoredPosition - row0.anchoredPosition : new Vector2(0f, -150f));
                if (suffix == "Name" && copy.TryGetComponent<TMP_Text>(out var name)) name.text = "작업 속도";
                if (suffix == "Value") row.valueLabel = copy.GetComponent<TMP_Text>();
                if (suffix == "Buy")
                {
                    row.buyButton = copy.GetComponent<Button>();
                    row.buyButton.onClick.RemoveAllListeners();
                    row.buyLabel = copy.GetComponentInChildren<TMP_Text>(true);
                }
            }
            return row;
        }
    }
}
