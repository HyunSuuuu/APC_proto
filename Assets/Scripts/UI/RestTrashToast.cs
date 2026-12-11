using APC.Staff;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// 휴게실 쓰레기 캡슐 토스트 (M46-5, 2026-12-11 사용자): 가장 나쁜 휴게실이 노랑 · 빨강이고 그 휴게실이 화면 밖이며
    /// 플레이어가 휴게실 안이 아니면 화면 왼쪽에 띄운다.
    /// 모양 = 기획 `토스트메세지 샘플UI.html` Ver 1 '원형 → 캡슐 확장형'(별 반짝임 뺌): 그라데이션 캡슐 + 흰 테두리 + 아래 단단한 그림자,
    /// 숨 쉬는 글로우 · 퍼지는 고리(접힘만) · 지나가는 광택. 누르면 캡슐이 옆으로 늘어나며 제목 · 부제 + 오른쪽 반원 자리에 원형 X.
    /// 펼친 뒤 4초 `임시`면 저절로 접힘, 펼친 캡슐을 누르면 접힘. X로 끄면 상태(노랑 ↔ 빨강)가 바뀔 때 다시 뜬다.
    /// **씬 프리팹** `HUD Canvas/RestTrashToast`(Assets/Prefabs/UI, 메뉴 APC/UI/Build Rest Trash Toast) 아래 **가로 `Landscape` · 세로 `Portrait`**를
    /// 따로 두고 화면 방향에 맞는 쪽만 SetActive로 켠다 — 위치 · 크기는 씬에서 손으로 (코드는 폭 늘이기 · 나타날 때 미끄러짐만).
    /// </summary>
    public sealed class RestTrashToast : MonoBehaviour
    {
        /// <summary>가로 · 세로 토스트 하나 (씬 오브젝트). 접힌 크기 = root 높이 정사각.</summary>
        [System.Serializable]
        sealed class View
        {
            public RectTransform root;
            public CanvasGroup group;
            public Button body;
            public UIShape shadow;
            public RectTransform fill;
            public UIVerticalGradient gradient;
            public Image glow;
            public UIShape ring;
            public Image glint;
            public Image icon;
            public RectTransform textBox;
            public CanvasGroup textGroup;
            public TMP_Text title;
            public TMP_Text sub;
            public Button close;

            [System.NonSerialized] public Vector2 home;     // 씬에 놓인 자리
            [System.NonSerialized] public float textHome;   // 글자 시작 x (펼칠 때 미끄러져 옴)
        }

        struct Theme
        {
            public Color Top, Bottom, Shadow, Glow, Ring;
            public string Sub;
        }

        [SerializeField] View landscape = new();
        [SerializeField] View portrait = new();
        [SerializeField, Min(0.1f), Tooltip("펼친 뒤 저절로 접히는 시간 (초) `임시` — 샘플 '펼침 후 4초 자동 복귀'")] float autoCollapseSeconds = 4f;

        const float ExpandSeconds = 0.5f;
        const float PulseSeconds = 2.2f;
        const float GlintSeconds = 3f;

        static readonly Theme Yellow = new()
        {
            Top = Hex(0xFBBF24), Bottom = Hex(0xEA580C), Shadow = Hex(0x9A3412),
            Glow = new Color(0.98f, 0.75f, 0.14f), Ring = new Color(0.98f, 0.75f, 0.14f, 0.85f),
            Sub = "쓰레기를 치워 주세요",
        };

        static readonly Theme Red = new()
        {
            Top = Hex(0xFF5252), Bottom = Hex(0xBE123C), Shadow = Hex(0x881337),
            Glow = new Color(1f, 0.27f, 0.27f), Ring = new Color(1f, 0.32f, 0.32f, 0.85f),
            Sub = "휴게실 사용 불가",
        };

        bool expanded;
        bool shown;
        bool dismissed;
        bool fontSet;
        float collapseAt = float.MaxValue;
        int shownCount = -1;
        RestArea.TrashLevel lastLevel;
        View current;

        static Color Hex(int rgb) => new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);

        void Awake()
        {
            foreach (var view in Views)
            {
                if (view.root == null) continue;
                view.home = view.root.anchoredPosition;
                view.textHome = view.textBox.anchoredPosition.x;
                view.body.onClick.AddListener(() => SetExpanded(!expanded, false));
                view.close.onClick.AddListener(Dismiss);
                view.root.gameObject.SetActive(false);
            }
        }

        View[] Views => new[] { landscape, portrait };

        void Dismiss()
        {
            dismissed = true;
            Hide();
        }

        // 접힘 = 높이 정사각 원, 펼침 = 글자 + X가 들어가는 폭 (모두 씬에 놓인 크기에서 잼)
        static float ExpandedWidth(View view)
        {
            var height = view.root.rect.height;
            var border = view.fill.offsetMin.x;
            var textWidth = Mathf.Max(view.title.GetPreferredValues(view.title.text).x, view.sub.GetPreferredValues(view.sub.text).x);
            var closeRect = (RectTransform)view.close.transform;
            var closeFromRight = -closeRect.anchoredPosition.x + closeRect.rect.width * 0.5f;
            return border * 2f + view.textHome + textWidth + height * 0.12f + closeFromRight;
        }

        void SetExpanded(bool value, bool instant)
        {
            expanded = value;
            collapseAt = value ? Time.unscaledTime + autoCollapseSeconds : float.MaxValue;
            foreach (var view in Views)
            {
                if (view.root == null) continue;
                ApplyExpanded(view, value, instant || view != current);
            }
        }

        static void ApplyExpanded(View view, bool value, bool instant)
        {
            var height = view.root.rect.height;
            var width = value ? ExpandedWidth(view) : height;
            var textX = view.textHome;
            view.root.DOKill();
            view.textBox.DOKill();
            view.textGroup.DOKill();
            view.close.gameObject.SetActive(value); // 접기 시작하자마자 X를 숨김
            if (instant)
            {
                view.root.sizeDelta = new Vector2(width, view.root.sizeDelta.y);
                view.textBox.anchoredPosition = new Vector2(textX, view.textBox.anchoredPosition.y);
                view.textGroup.alpha = value ? 1f : 0f;
                return;
            }
            // 샘플 cubic-bezier(0.22, 1, 0.36, 1) ≈ OutQuint
            view.root.DOSizeDelta(new Vector2(width, view.root.sizeDelta.y), ExpandSeconds).SetEase(Ease.OutQuint).SetUpdate(true);
            if (value)
            {
                var slide = height * 0.15f;
                view.textBox.anchoredPosition = new Vector2(textX - slide, view.textBox.anchoredPosition.y);
                view.textBox.DOAnchorPosX(textX, 0.45f).SetDelay(0.06f).SetEase(Ease.OutQuint).SetUpdate(true);
                view.textGroup.DOFade(1f, 0.34f).SetDelay(0.1f).SetUpdate(true);
            }
            else view.textGroup.DOFade(0f, 0.2f).SetUpdate(true);
        }

        void Show()
        {
            shown = true;
            SetExpanded(false, true);
            Activate(ScreenLayout.Portrait ? portrait : landscape, true);
        }

        void Hide()
        {
            if (!shown) return;
            shown = false;
            var view = current;
            current = null;
            if (view == null) return;
            view.group.DOKill();
            view.group.DOFade(0f, 0.26f).SetUpdate(true).OnComplete(() => view.root.gameObject.SetActive(false));
        }

        // 방향에 맞는 쪽만 켬 (다른 쪽은 끔). slideIn = 샘플 v1FadeSlideIn (왼쪽에서 미끄러지며 페이드)
        void Activate(View view, bool slideIn)
        {
            foreach (var other in Views)
            {
                if (other != view && other.root != null) other.root.gameObject.SetActive(false);
            }
            current = view;
            if (view.root == null) return;
            view.root.gameObject.SetActive(true);
            view.group.DOKill();
            view.root.DOKill();
            ApplyExpanded(view, expanded, true);
            view.root.anchoredPosition = view.home;
            if (!slideIn)
            {
                view.group.alpha = 1f;
                return;
            }
            view.group.alpha = 0f;
            view.root.anchoredPosition = view.home - new Vector2(view.root.rect.height * 0.26f, 0f);
            view.group.DOFade(1f, 0.34f).SetUpdate(true);
            view.root.DOAnchorPos(view.home, 0.34f).SetEase(Ease.OutQuint).SetUpdate(true);
        }

        void Update()
        {
            RestArea worst = null;
            foreach (var area in RestArea.Open)
            {
                if (worst == null || area.TrashCount > worst.TrashCount) worst = area;
            }
            var level = worst != null ? worst.Level : RestArea.TrashLevel.Green;
            if (level != lastLevel)
            {
                lastLevel = level;
                dismissed = false; // 상태가 바뀌면 다시 띄운다
                if (shown) SetExpanded(false, false);
                if (level != RestArea.TrashLevel.Green) ApplyTheme(level == RestArea.TrashLevel.Red ? Red : Yellow, level);
            }
            var want = level != RestArea.TrashLevel.Green && !dismissed && !OnScreen(worst.transform.position) && !PlayerInRest();
            if (want && !shown) Show();
            else if (!want && shown) Hide();
            if (!shown) return;

            var wanted = ScreenLayout.Portrait ? portrait : landscape;
            if (wanted != current) Activate(wanted, false); // 화면을 돌리면 다른 쪽으로

            if (!fontSet && Core.GameManager.Instance != null)
            {
                fontSet = true;
                var font = Core.GameManager.Instance.Database.Logistics.ScanFont;
                if (font != null)
                {
                    foreach (var view in Views)
                    {
                        if (view.root == null) continue;
                        view.title.font = font;
                        view.sub.font = font;
                    }
                }
            }
            if (worst.TrashCount != shownCount)
            {
                shownCount = worst.TrashCount;
                foreach (var view in Views)
                {
                    if (view.root != null) view.title.text = shownCount >= RestArea.TrashCapacity ? "휴게실 쓰레기 가득 참" : $"휴게실 쓰레기 {shownCount}/{RestArea.TrashCapacity}";
                }
            }
            if (expanded && Time.unscaledTime >= collapseAt) SetExpanded(false, false);
            if (current != null && current.root != null) Animate(current);
        }

        void ApplyTheme(Theme theme, RestArea.TrashLevel level)
        {
            foreach (var view in Views)
            {
                if (view.root == null) continue;
                view.gradient.SetColors(theme.Top, theme.Bottom);
                view.shadow.color = theme.Shadow;
                view.glow.color = theme.Glow;
                view.ring.color = theme.Ring;
                view.sub.text = theme.Sub;
                view.icon.sprite = RestArea.LevelIcon(level);
            }
        }

        // 숨 쉬는 글로우 · 퍼지는 고리 · 지나가는 광택 (샘플 auraBreathe · auraRippleRing · glintPass, 멈춤 화면에서도 돌게 unscaled)
        void Animate(View view)
        {
            var now = Time.unscaledTime;
            var breathe = 0.5f - 0.5f * Mathf.Cos(now / PulseSeconds * Mathf.PI * 2f); // 0 → 1 → 0
            var glowColor = view.glow.color;
            if (expanded)
            {
                view.glow.rectTransform.localScale = Vector3.one;
                glowColor.a = 0.62f;
            }
            else
            {
                view.glow.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.92f, 1.32f, breathe);
                glowColor.a = Mathf.Lerp(0.8f, 0.28f, breathe);
            }
            view.glow.color = glowColor;

            view.ring.enabled = !expanded;
            if (!expanded)
            {
                var r = Mathf.Repeat(now, PulseSeconds) / PulseSeconds;
                var eased = 1f - Mathf.Pow(1f - r, 4f); // ≈ cubic-bezier(0.16, 1, 0.3, 1)
                view.ring.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.96f, 1.7f, eased);
                var ringColor = view.ring.color;
                ringColor.a = Mathf.Lerp(0.65f, 0f, eased);
                view.ring.color = ringColor;
            }

            var g = Mathf.Repeat(now, GlintSeconds) / GlintSeconds;
            if (g < 0.58f)
            {
                view.glint.enabled = false;
                return;
            }
            view.glint.enabled = true;
            var u = (g - 0.58f) / 0.42f;
            var move = u * u * (3f - 2f * u); // ease-in-out
            var width = view.root.rect.width;
            var pad = view.glint.rectTransform.rect.width * 1.5f;
            view.glint.rectTransform.anchoredPosition = new Vector2(Mathf.Lerp(-pad, width + pad, move), 0f);
            view.glint.color = new Color(1f, 1f, 1f, u < 0.4f ? u / 0.4f * 0.78f : (1f - u) / 0.6f * 0.78f);
        }

        // 플레이어가 휴게실 어느 곳에라도 있으면 안 띄움 (2026-12-11 사용자)
        static bool PlayerInRest()
        {
            if (Logistics.CashCollector.All.Count == 0) return false;
            var position = Logistics.CashCollector.All[0].transform.position;
            foreach (var area in RestArea.Open)
            {
                if (area.Contains(position)) return true;
            }
            return false;
        }

        static bool OnScreen(Vector3 position)
        {
            var camera = Camera.main;
            if (camera == null) return true;
            var view = camera.WorldToViewportPoint(position);
            return view.z > 0f && view.x >= 0f && view.x <= 1f && view.y >= 0f && view.y <= 1f;
        }
    }
}
