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
        [SerializeField, Tooltip("켜면 `트럭` 탭: carryRow 하나만 상차 트럭 단계 줄로 쓰고 speedRow는 숨김 (M46-5, 옛 하차 트럭 M16-4)")] bool truckPage;

        PlayerUpgradeKind FirstKind => truckPage ? PlayerUpgradeKind.Truck : PlayerUpgradeKind.Carry;

        Row workRow; // 작업 속도 줄 (M46-7) — 씬에 없어 Row1을 복제해 한 줄 아래에

        void Awake()
        {
            if (!truckPage)
            {
                workRow = CloneRow();
                workRow.buyButton.onClick.AddListener(() => Buy(PlayerUpgradeKind.WorkSpeed));
            }
            carryRow.buyButton.onClick.AddListener(() => Buy(FirstKind));
            speedRow.buyButton.onClick.AddListener(() => Buy(PlayerUpgradeKind.MoveSpeed));
        }

        void Start()
        {
            var gm = GameManager.Instance;
            gm.Wallet.Cash.Subscribe(_ => Refresh()).AddTo(this);
            gm.Level.Level.Subscribe(_ => Refresh()).AddTo(this);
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
                // 상차 트럭 (M46-5): 표시 값 = 갈색 기준 싣는 수 (색마다 실제 수 · 돌아오는 시간은 CompanyDefinition). 0단계 = 아직 안 삼
                var stage = gm.Upgrades.TruckStep.CurrentValue;
                Fill(carryRow, PlayerUpgradeKind.Truck, gm, stage == 0 ? "" : gm.Database.Companies[0].GetOutboundCapacity(stage).ToString(), stage == 0 ? "" : "상자");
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
