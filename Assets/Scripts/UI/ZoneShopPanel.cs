using System.Collections.Generic;
using APC.Core;
using APC.Site;
using DG.Tweening;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// B책상 `구역` 탭 (M28-2, 기획 발표 PPT): PPT 레벨표 구역(하차 2 · 상차 2 · 보관 + 초록 …)을 한 줄씩 — 레벨이 되면 [₩가격]으로 한 번만 산다.
    /// 산 구역은 보관함에 들어가고, 화면 오른쪽 아래 HUD [배치] 버튼의 배치 화면에서 빈 칸에 놓아야 지어진다.
    /// 줄 모양은 `설비` 탭과 같다 (`rowTemplate` = Name · Value · Buy). 목록은 레벨 순서.
    /// </summary>
    public sealed class ZoneShopPanel : MonoBehaviour
    {
        [SerializeField, Tooltip("줄 원본 (꺼진 채). 자식 Name · Value(TMP) · Buy(Button + Label)")] RectTransform rowTemplate;
        [SerializeField, Min(10f)] float rowSpacing = 100f;
        [SerializeField, Min(1), Tooltip("한 번에 보이는 줄 수 (스크롤 없음). 지은 구역은 빼고 레벨 순서로 `임시`")] int maxRows = 5;

        readonly List<RectTransform> rows = new();
        readonly List<string> ids = new();
        const string ForkliftRow = "#forklift"; // 지게차 구매 줄 (M28-5)

        void Start()
        {
            GameManager.Instance.Wallet.Cash.Subscribe(_ => Refresh()).AddTo(this);
            GameManager.Instance.Level.Level.Subscribe(_ => { if (isActiveAndEnabled) Rebuild(); }).AddTo(this);
            if (SiteExpansion.Instance != null) SiteExpansion.Instance.OnShopChanged.Subscribe(_ => { if (isActiveAndEnabled) Rebuild(); }).AddTo(this);
        }

        void OnEnable() => Rebuild();

        void Rebuild()
        {
            foreach (var row in rows) Destroy(row.gameObject);
            rows.Clear();
            ids.Clear();
            rowTemplate.gameObject.SetActive(false);
            var shop = SiteExpansion.Instance;
            if (shop == null) return;
            // 아직 안 지은 구역만, 레벨 순서로 maxRows개 (보관함 · 살 수 있는 것 · 다음 잠긴 것)
            var catalog = new List<Data.SiteLayout.ModulePlacement>();
            foreach (var placement in shop.Catalog)
            {
                if (!SiteGrid.Instance.IsUnlocked(placement.id)) catalog.Add(placement);
            }
            catalog.Sort((a, b) => a.unlockLevel.CompareTo(b.unlockLevel));
            var rowIds = new List<string>();
            if (SiteGrid.Instance.IsUnlocked(SiteExpansion.ForkliftZoneId)) rowIds.Add(ForkliftRow); // 지게차 구역을 놓았으면 맨 위에 지게차 줄
            foreach (var placement in catalog) rowIds.Add(placement.id);
            if (rowIds.Count > maxRows) rowIds.RemoveRange(maxRows, rowIds.Count - maxRows);
            for (var i = 0; i < rowIds.Count; i++)
            {
                var row = Instantiate(rowTemplate, rowTemplate.parent);
                row.gameObject.SetActive(true);
                row.anchoredPosition = rowTemplate.anchoredPosition + Vector2.down * (rowSpacing * i);
                var id = rowIds[i];
                row.Find("Buy").GetComponent<Button>().onClick.AddListener(() => Buy(id));
                rows.Add(row);
                ids.Add(id);
            }
            Refresh();
        }

        void Buy(string id)
        {
            var shop = SiteExpansion.Instance;
            if (shop == null || !(id == ForkliftRow ? shop.BuyForklift() : shop.Buy(id))) return;
            var row = rows[ids.IndexOf(id)];
            row.DOKill(true);
            row.DOPunchScale(Vector3.one * 0.08f, 0.3f, 6, 0.5f).SetUpdate(true).SetLink(gameObject);
            Refresh();
        }

        void Refresh()
        {
            var shop = SiteExpansion.Instance;
            if (shop == null || rows.Count == 0) return;
            var layout = GameManager.Instance.Database.Site;
            var level = GameManager.Instance.Level.Level.CurrentValue;
            var cash = GameManager.Instance.Wallet.Cash.CurrentValue;
            var inventory = shop.Inventory();
            for (var i = 0; i < rows.Count; i++)
            {
                var id = ids[i];
                var row = rows[i];
                if (id == ForkliftRow)
                {
                    row.Find("Name").GetComponent<TMP_Text>().text = "지게차";
                    row.Find("Value").GetComponent<TMP_Text>().text = $"{shop.Forklifts}/{shop.ForkliftMax}대 — 1대 = 지게차 알바 1명";
                    var fbuy = row.Find("Buy").GetComponent<Button>();
                    fbuy.GetComponentInChildren<TMP_Text>().text = shop.CanBuyForklift ? $"₩{shop.ForkliftCost:N0}" : "최대";
                    fbuy.interactable = shop.CanBuyForklift && cash >= shop.ForkliftCost;
                    continue;
                }
                layout.TryGetPlacement(id, out var placement);
                row.Find("Name").GetComponent<TMP_Text>().text = string.IsNullOrEmpty(placement.content) ? id : placement.content; // "보관 (초록 선반)"처럼 괄호까지
                var value = row.Find("Value").GetComponent<TMP_Text>();
                var buy = row.Find("Buy").GetComponent<Button>();
                var label = buy.GetComponentInChildren<TMP_Text>();
                if (shop.Owns(id))
                {
                    value.text = inventory.Contains(id) ? "보관함에 있음 — [배치]에서 놓으세요" : "지음";
                    label.text = "구매함";
                    buy.interactable = false;
                }
                else if (level < placement.unlockLevel)
                {
                    value.text = $"Lv.{placement.unlockLevel}에 열림";
                    label.text = "잠김";
                    buy.interactable = false;
                }
                else
                {
                    value.text = "구매하면 보관함으로";
                    label.text = $"₩{placement.cost:N0}";
                    buy.interactable = cash >= placement.cost;
                }
            }
        }
    }
}
