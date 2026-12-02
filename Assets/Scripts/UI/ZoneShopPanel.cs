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
    /// 사무실 `구역` 탭 (통합 4열 세로 카드 UI):
    /// 같은 종류의 구역(하차 · 상차 · 보관 · 휴게실 · 스캔 · 지게차)을 1개 카드로 통합해,
    /// 해금 레벨이 낮은 구역을 구매하면 같은 카드에 다음 구역이 표시된다.
    /// Dot(20x20) 단계 진행도 · 핵심 역할 칩 · 보관함 개수 뱃지 · 구매/잠금 패널을 표시한다.
    /// </summary>
    public sealed class ZoneShopPanel : MonoBehaviour
    {
        [SerializeField, Tooltip("카드 원본 (꺼진 채, Grid Content 아래)")] RectTransform cardTemplate;

        [Header("구역별 아이콘")]
        [SerializeField] Sprite inboundIcon;
        [SerializeField] Sprite outboundIcon;
        [SerializeField] Sprite storageIcon;
        [SerializeField] Sprite restIcon;
        [SerializeField] Sprite scanIcon;
        [SerializeField] Sprite forkliftIcon;

        [Header("색상")]
        [SerializeField] Color buyReadyColor = new(0.345f, 0.604f, 0.282f, 1f);
        [SerializeField] Color buyShortColor = new(0.780f, 0.733f, 0.682f, 1f);
        [SerializeField] Color lockedBtnColor = new(0.835f, 0.784f, 0.710f, 1f);
        [SerializeField] Color doneBtnColor = new(0.875f, 0.835f, 0.765f, 1f);
        [SerializeField] Color cardNormalColor = new(1f, 0.992f, 0.965f, 1f);
        [SerializeField] Color cardLockedColor = new(0.937f, 0.906f, 0.855f, 1f);
        [SerializeField] Color dotEmptyColor = new(1f, 0.992f, 0.965f, 1f);
        [SerializeField] Color inkColor = new(0.231f, 0.153f, 0.102f, 1f);

        enum ZoneGroupKind { Inbound, Outbound, Storage, Rest, Scan, Forklift }

        sealed class ZoneGroup
        {
            public ZoneGroupKind Kind;
            public string CategoryName;
            public string RoleTag;
            public Color AccentColor;
            public Color TintColor;
            public Sprite Icon;
            public readonly List<SiteLayout.ModulePlacement> Tiers = new();
        }

        readonly List<ZoneGroup> groups = new();
        readonly List<RectTransform> cards = new();

        void Start()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.Wallet.Cash.Subscribe(_ => Refresh()).AddTo(this);
                GameManager.Instance.Level.Level.Subscribe(_ => { if (isActiveAndEnabled) Refresh(); }).AddTo(this);
            }
            if (SiteExpansion.Instance != null)
                SiteExpansion.Instance.OnShopChanged.Subscribe(_ => { if (isActiveAndEnabled) Refresh(); }).AddTo(this);
        }

        void OnEnable() => Rebuild();

        void Rebuild()
        {
            foreach (var card in cards)
            {
                if (card != null) Destroy(card.gameObject);
            }
            cards.Clear();
            groups.Clear();

            if (cardTemplate == null) return;
            cardTemplate.gameObject.SetActive(false);

            var shop = SiteExpansion.Instance;
            if (shop == null) return;

            BuildGroups(shop);

            for (var i = 0; i < groups.Count; i++)
            {
                var group = groups[i];
                var card = Instantiate(cardTemplate, cardTemplate.parent);
                card.name = $"ZoneCard_{group.Kind}";
                card.gameObject.SetActive(true);

                var buyBtn = card.Find("Buy")?.GetComponent<Button>();
                if (buyBtn != null)
                {
                    var captured = group;
                    buyBtn.onClick.AddListener(() => OnClickBuy(captured));
                }

                cards.Add(card);
            }

            if (cardTemplate.parent is RectTransform contentRt)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(contentRt);
                contentRt.anchoredPosition = Vector2.zero;
            }

            Refresh();
        }

        void BuildGroups(SiteExpansion shop)
        {
            var map = new Dictionary<ZoneGroupKind, ZoneGroup>();
            foreach (var placement in shop.Catalog)
            {
                var kind = Classify(placement.id);
                if (!map.TryGetValue(kind, out var group))
                {
                    group = CreateGroup(kind);
                    map[kind] = group;
                    groups.Add(group);
                }
                group.Tiers.Add(placement);
            }

            foreach (var g in groups)
                g.Tiers.Sort((a, b) => a.unlockLevel.CompareTo(b.unlockLevel));

            groups.Sort((a, b) =>
            {
                var la = a.Tiers.Count > 0 ? a.Tiers[0].unlockLevel : 999;
                var lb = b.Tiers.Count > 0 ? b.Tiers[0].unlockLevel : 999;
                return la.CompareTo(lb);
            });
        }

        ZoneGroup CreateGroup(ZoneGroupKind kind) => kind switch
        {
            ZoneGroupKind.Inbound => new ZoneGroup
            {
                Kind = kind, CategoryName = "하차 구역", RoleTag = "입차 +1",
                AccentColor = new Color(0.918f, 0.463f, 0.157f, 1f),
                TintColor = new Color(0.992f, 0.910f, 0.843f, 1f),
                Icon = inboundIcon
            },
            ZoneGroupKind.Outbound => new ZoneGroup
            {
                Kind = kind, CategoryName = "상차 구역", RoleTag = "출고 +1",
                AccentColor = new Color(0.231f, 0.494f, 0.631f, 1f),
                TintColor = new Color(0.851f, 0.929f, 0.969f, 1f),
                Icon = outboundIcon
            },
            ZoneGroupKind.Storage => new ZoneGroup
            {
                Kind = kind, CategoryName = "보관 구역", RoleTag = "선반 공간",
                AccentColor = new Color(0.345f, 0.604f, 0.282f, 1f),
                TintColor = new Color(0.875f, 0.949f, 0.847f, 1f),
                Icon = storageIcon
            },
            ZoneGroupKind.Rest => new ZoneGroup
            {
                Kind = kind, CategoryName = "휴게실", RoleTag = "휴식 회복",
                AccentColor = new Color(0.878f, 0.478f, 0.373f, 1f),
                TintColor = new Color(0.984f, 0.894f, 0.863f, 1f),
                Icon = restIcon
            },
            ZoneGroupKind.Scan => new ZoneGroup
            {
                Kind = kind, CategoryName = "스캔 구역", RoleTag = "스캔 +1",
                AccentColor = new Color(0.961f, 0.761f, 0.259f, 1f),
                TintColor = new Color(0.996f, 0.961f, 0.839f, 1f),
                Icon = scanIcon
            },
            _ => new ZoneGroup
            {
                Kind = kind, CategoryName = "지게차 구역", RoleTag = "대형 화물",
                AccentColor = new Color(0.482f, 0.369f, 0.655f, 1f),
                TintColor = new Color(0.925f, 0.894f, 0.969f, 1f),
                Icon = forkliftIcon
            }
        };

        static ZoneGroupKind Classify(string id)
        {
            if (id.StartsWith("In")) return ZoneGroupKind.Inbound;
            if (id.StartsWith("Out")) return ZoneGroupKind.Outbound;
            if (id.StartsWith("Store")) return ZoneGroupKind.Storage;
            if (id.StartsWith("Rest")) return ZoneGroupKind.Rest;
            if (id.StartsWith("Scan")) return ZoneGroupKind.Scan;
            return ZoneGroupKind.Forklift;
        }

        void OnClickBuy(ZoneGroup group)
        {
            var shop = SiteExpansion.Instance;
            if (shop == null) return;

            var bought = false;
            if (group.Kind == ZoneGroupKind.Forklift && SiteGrid.Instance != null && SiteGrid.Instance.IsUnlocked(SiteExpansion.ForkliftZoneId))
            {
                bought = shop.BuyForklift();
            }
            else if (TryGetNextTier(group, shop, out var next, out _))
            {
                bought = shop.Buy(next.id);
            }

            if (!bought) return;

            var idx = groups.IndexOf(group);
            if (idx >= 0 && idx < cards.Count && cards[idx] != null)
            {
                cards[idx].DOKill(true);
                cards[idx].DOPunchScale(Vector3.one * 0.06f, 0.28f, 6, 0.5f).SetUpdate(true).SetLink(gameObject);
            }
            Refresh();
        }

        void Refresh()
        {
            var shop = SiteExpansion.Instance;
            if (shop == null || GameManager.Instance == null || cards.Count == 0) return;

            var level = GameManager.Instance.Level.Level.CurrentValue;
            var cash = GameManager.Instance.Wallet.Cash.CurrentValue;

            for (var i = 0; i < cards.Count && i < groups.Count; i++)
            {
                var card = cards[i];
                var group = groups[i];
                if (card == null) continue;

                var forkliftVehicleMode = group.Kind == ZoneGroupKind.Forklift
                    && SiteGrid.Instance != null
                    && SiteGrid.Instance.IsUnlocked(SiteExpansion.ForkliftZoneId);

                int totalSteps, filledSteps;
                string displayName;
                bool allDone, isLocked, canAfford;
                int unlockLv = 1, price = 0;

                if (forkliftVehicleMode)
                {
                    totalSteps = shop.ForkliftMax;
                    filledSteps = shop.Forklifts;
                    displayName = "지게차";
                    allDone = !shop.CanBuyForklift;
                    isLocked = false;
                    price = shop.ForkliftCost;
                    canAfford = !allDone && cash >= price;
                }
                else
                {
                    totalSteps = group.Tiers.Count;
                    filledSteps = 0;
                    foreach (var tier in group.Tiers)
                    {
                        var unlocked = SiteGrid.Instance != null && SiteGrid.Instance.IsUnlocked(tier.id);
                        if (unlocked || shop.Owns(tier.id)) filledSteps++;
                    }

                    if (TryGetNextTier(group, shop, out var next, out var nextIndex))
                    {
                        allDone = false;
                        displayName = FormatCleanName(group, next, nextIndex);
                        unlockLv = next.unlockLevel;
                        price = next.cost;
                        isLocked = level < unlockLv;
                        canAfford = !isLocked && cash >= price;
                    }
                    else
                    {
                        allDone = true;
                        displayName = group.CategoryName;
                        isLocked = false;
                        canAfford = false;
                    }
                }

                // 카드 배경색
                var cardBg = card.GetComponent<Image>();
                if (cardBg != null) cardBg.color = isLocked ? cardLockedColor : cardNormalColor;

                // 1. Dot 진행도 (20 x 20)
                UpdateDots(card.Find("Dots"), totalSteps, filledSteps, group.AccentColor);

                // 2. 구역 이미지
                var iconBox = card.Find("IconBox");
                if (iconBox != null)
                {
                    var boxImg = iconBox.GetComponent<Image>();
                    if (boxImg != null) boxImg.color = isLocked ? new Color(0.878f, 0.839f, 0.776f, 1f) : group.TintColor;
                    var iconImg = iconBox.Find("Icon")?.GetComponent<Image>();
                    if (iconImg != null)
                    {
                        iconImg.sprite = group.Icon;
                        iconImg.enabled = group.Icon != null;
                        iconImg.color = isLocked ? new Color(0.6f, 0.6f, 0.6f, 0.75f) : Color.white;
                    }
                }

                // 3. 구역 이름
                var nameTmp = card.Find("Name")?.GetComponent<TMP_Text>();
                if (nameTmp != null) nameTmp.text = displayName;

                // 4. 핵심 역할 칩
                var roleChip = card.Find("RoleChip");
                if (roleChip != null)
                {
                    var chipImg = roleChip.GetComponent<Image>();
                    if (chipImg != null) chipImg.color = group.TintColor;
                    var chipTxt = roleChip.GetComponentInChildren<TMP_Text>(true);
                    if (chipTxt != null) chipTxt.text = forkliftVehicleMode ? "지게차 +1" : group.RoleTag;
                }

                // 5. 구매 / 잠금 패널
                var buyBtn = card.Find("Buy")?.GetComponent<Button>();
                if (buyBtn != null)
                {
                    var btnImg = buyBtn.GetComponent<Image>();
                    var btnTxt = buyBtn.GetComponentInChildren<TMP_Text>(true);
                    if (allDone)
                    {
                        buyBtn.interactable = false;
                        if (btnImg != null) btnImg.color = doneBtnColor;
                        if (btnTxt != null) { btnTxt.text = "완료"; btnTxt.color = inkColor; }
                    }
                    else if (isLocked)
                    {
                        buyBtn.interactable = false;
                        if (btnImg != null) btnImg.color = lockedBtnColor;
                        if (btnTxt != null)
                        {
                            btnTxt.text = $"잠김\nLv.{unlockLv} 필요";
                            btnTxt.color = new Color(0.36f, 0.29f, 0.23f, 1f);
                        }
                    }
                    else
                    {
                        buyBtn.interactable = canAfford;
                        if (btnImg != null) btnImg.color = canAfford ? buyReadyColor : buyShortColor;
                        if (btnTxt != null)
                        {
                            btnTxt.text = $"₩{price:N0}";
                            btnTxt.color = canAfford ? Color.white : new Color(0.43f, 0.37f, 0.31f, 1f);
                        }
                    }
                }
            }
        }

        void UpdateDots(Transform dotsRoot, int total, int filled, Color fillColor)
        {
            if (dotsRoot == null) return;
            var template = dotsRoot.Find("DotTemplate");
            if (template == null) return;
            template.gameObject.SetActive(false);

            // 기존 복제 Dot 재사용
            var existing = new List<Image>();
            for (var i = 0; i < dotsRoot.childCount; i++)
            {
                var ch = dotsRoot.GetChild(i);
                if (ch == template) continue;
                var img = ch.GetComponent<Image>();
                if (img != null) existing.Add(img);
            }

            while (existing.Count < total)
            {
                var go = Instantiate(template.gameObject, dotsRoot);
                go.name = $"Dot_{existing.Count}";
                existing.Add(go.GetComponent<Image>());
            }

            for (var i = 0; i < existing.Count; i++)
            {
                var active = i < total;
                existing[i].gameObject.SetActive(active);
                if (active) existing[i].color = i < filled ? fillColor : dotEmptyColor;
            }
        }

        static bool TryGetNextTier(ZoneGroup group, SiteExpansion shop, out SiteLayout.ModulePlacement next, out int index)
        {
            for (var i = 0; i < group.Tiers.Count; i++)
            {
                var tier = group.Tiers[i];
                var unlocked = SiteGrid.Instance != null && SiteGrid.Instance.IsUnlocked(tier.id);
                if (!unlocked && !shop.Owns(tier.id))
                {
                    next = tier;
                    index = i;
                    return true;
                }
            }
            next = default;
            index = -1;
            return false;
        }

        /// <summary>괄호 설명('트럭은 위에서', '빈 칸 — 선반은 따로 삼' 등)을 전부 제거하고 깔끔한 구역 이름을 반환.</summary>
        static string FormatCleanName(ZoneGroup group, SiteLayout.ModulePlacement placement, int tierIndex)
        {
            var raw = string.IsNullOrEmpty(placement.content) ? group.CategoryName : placement.content;
            var paren = raw.IndexOf('(');
            if (paren >= 0) raw = raw.Substring(0, paren);
            raw = raw.Replace("②", "2").Replace("③", "3").Replace("④", "4").Trim();

            if (group.Kind == ZoneGroupKind.Storage && !HasDigit(raw))
                return $"{raw} {tierIndex + 1}";
            if (group.Kind == ZoneGroupKind.Rest && !HasDigit(raw))
                return $"{raw} {tierIndex + 1}";
            return string.IsNullOrEmpty(raw) ? group.CategoryName : raw;
        }

        static bool HasDigit(string s)
        {
            for (var i = 0; i < s.Length; i++)
                if (char.IsDigit(s[i])) return true;
            return false;
        }
    }
}
