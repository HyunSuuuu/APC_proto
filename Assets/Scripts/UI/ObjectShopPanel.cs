using System.Collections.Generic;
using APC.Core;
using APC.Data;
using APC.Site;
using DG.Tweening;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// 사무실 컴퓨터 `오브젝트` 탭 = 오브젝트 구매 페이지 (M31-4, GDD 19b 2026-11-30).
    /// 하위 탭 [기능] [꾸미기] + 스크롤 카드 격자. 카드 = 아이콘 · 이름 · 크기 · 놓을 구역 · 가진 개수 · [구매].
    /// 잠긴 카드는 해금 레벨, 최대 개수 · 돈 부족이면 [구매] 막힘. 사면 보관함(`GameManager.Objects`)에만 — 놓기는 HUD [배치].
    /// 필수 오브젝트(방 컴퓨터 · 확장 저금통)는 안 보임. 테두리(`Frame`)는 상점이라 늘 흰색 (강화 색은 보관함 카드, M31-5).
    /// 카드는 `cardTemplate`(자식 Frame · Icon · Name · Info · Owned · Buy(+Label))을 복제해 만든다.
    /// </summary>
    public sealed class ObjectShopPanel : MonoBehaviour
    {
        [SerializeField, Tooltip("카드 원본 (꺼진 채, 격자 Content 아래)")] RectTransform cardTemplate;
        [SerializeField] Button functionTab;
        [SerializeField] Button decorTab;
        [SerializeField] Color tabOn = new(1f, 0.85f, 0.4f);
        [SerializeField] Color tabOff = new(0.85f, 0.85f, 0.85f);
        [SerializeField, Tooltip("잠긴 카드 아이콘 색")] Color lockedTint = new(0.55f, 0.55f, 0.55f, 1f);

        readonly List<RectTransform> cards = new();
        readonly List<ObjectDefinition> shown = new();
        ObjectKind kind = ObjectKind.Function;

        void Awake()
        {
            functionTab.onClick.AddListener(() => SelectKind(ObjectKind.Function));
            decorTab.onClick.AddListener(() => SelectKind(ObjectKind.Decor));
        }

        void Start()
        {
            var gm = GameManager.Instance;
            gm.Wallet.Cash.Subscribe(_ => Refresh()).AddTo(this);
            gm.Level.Level.Subscribe(_ => Refresh()).AddTo(this);
            gm.Objects?.Changed.Subscribe(_ => Refresh()).AddTo(this);
        }

        void OnEnable() => Rebuild();

        void SelectKind(ObjectKind value)
        {
            if (kind == value) return;
            kind = value;
            Rebuild();
        }

        void Rebuild()
        {
            foreach (var card in cards) Destroy(card.gameObject);
            cards.Clear();
            shown.Clear();
            cardTemplate.gameObject.SetActive(false);
            functionTab.image.color = kind == ObjectKind.Function ? tabOn : tabOff;
            decorTab.image.color = kind == ObjectKind.Decor ? tabOn : tabOff;
            var catalog = GameManager.Instance.Database.Objects;
            if (catalog == null) return;

            foreach (var definition in catalog.Objects)
            {
                if (definition.kind == kind && !definition.required) shown.Add(definition);
            }
            shown.Sort((a, b) => a.unlockLevel != b.unlockLevel ? a.unlockLevel.CompareTo(b.unlockLevel) : a.price.CompareTo(b.price)); // 열리는 순서

            foreach (var definition in shown)
            {
                var card = Instantiate(cardTemplate, cardTemplate.parent);
                card.gameObject.SetActive(true);
                card.name = definition.id;
                var id = definition.id;
                card.Find("Buy").GetComponent<Button>().onClick.AddListener(() => Buy(id));
                card.Find("Name").GetComponent<TMP_Text>().text = definition.displayName;
                card.Find("Info").GetComponent<TMP_Text>().text = $"{definition.size.x}×{definition.size.y - definition.workRows}칸 · {ZoneText(definition.zones)}";
                var icon = card.Find("Icon").GetComponent<Image>();
                icon.sprite = definition.icon;
                icon.enabled = definition.icon != null;
                card.Find("Frame").GetComponent<Image>().color = Color.white; // 상점 = 강화 전 흰 테두리
                cards.Add(card);
            }
            ((RectTransform)cardTemplate.parent).anchoredPosition = Vector2.zero; // 탭을 바꾸면 맨 위부터
            Refresh();
        }

        void Buy(string id)
        {
            var inventory = GameManager.Instance.Objects;
            if (inventory == null || !inventory.Buy(id)) return;
            var card = cards[shown.FindIndex(d => d.id == id)];
            card.DOKill(true);
            card.DOPunchScale(Vector3.one * 0.08f, 0.3f, 6, 0.5f).SetUpdate(true).SetLink(gameObject);
        }

        void Refresh()
        {
            var inventory = GameManager.Instance.Objects;
            if (inventory == null) return;
            for (var i = 0; i < cards.Count; i++)
            {
                var definition = shown[i];
                var card = cards[i];
                var block = inventory.CanBuy(definition.id);
                var locked = block == ObjectInventory.BuyBlock.Locked;
                card.Find("Owned").GetComponent<TMP_Text>().text = locked ? $"Lv.{definition.unlockLevel}에 열림" : $"가진 개수 {inventory.Owned(definition.id)}/{definition.maxCount}";
                card.Find("Icon").GetComponent<Image>().color = locked ? lockedTint : Color.white;
                var buy = card.Find("Buy").GetComponent<Button>();
                buy.interactable = block == ObjectInventory.BuyBlock.None;
                buy.GetComponentInChildren<TMP_Text>().text = block switch
                {
                    ObjectInventory.BuyBlock.Locked => "잠김",
                    ObjectInventory.BuyBlock.Max => "최대",
                    _ => $"₩{definition.price:N0}",
                };
            }
        }

        static string ZoneText(ObjectZone zones)
        {
            if (zones == ObjectZone.All) return "어디든";
            var names = new List<string>();
            if ((zones & ObjectZone.Inbound) != 0) names.Add("하차");
            if ((zones & ObjectZone.Outbound) != 0) names.Add("상차");
            if ((zones & ObjectZone.Scan) != 0) names.Add("스캔");
            if ((zones & ObjectZone.Storage) != 0) names.Add("보관");
            if ((zones & ObjectZone.Office) != 0) names.Add("사무실");
            if ((zones & ObjectZone.Rest) != 0) names.Add("휴게실");
            if ((zones & ObjectZone.Forklift) != 0) names.Add("지게차");
            if ((zones & ObjectZone.Empty) != 0) names.Add("빈 칸");
            return string.Join(" · ", names) + " 구역";
        }
    }
}
