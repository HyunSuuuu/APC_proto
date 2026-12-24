using APC.Controls;
using APC.Core;
using APC.Logistics;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace APC.UI
{
    /// <summary>
    /// 장난감 블록 선반 패널 (2026-12-24 사용자 `확정`, 전체 맵): 선반을 짧게 누르면 화면 아래에 이름 블록 · 물방울 고리 게이지 · 적재율 · n/m박스.
    /// 보기만 — 게임은 멈추지 않는다. ✕ · 빈 바닥 · 같은 선반 다시 누르기 · 팝업이면 닫힘.
    /// 씬에 놓인 프리팹(`Prefabs/UI/ShelfPanel`)이라 자리 · 크기는 `Card`를 옮기고 Scale을 바꿔 조절한다. 편집 화면에서는 켜져 있고 시작하면 숨는다.
    /// </summary>
    public sealed class ShelfPanel : MonoBehaviour
    {
        const float TapTime = 0.4f; // TeamShow와 같게
        const float CloseDelay = 0.15f; // ✕가 눌렸다 올라오는 모습이 보이게 `임시`
        const int NoPointer = int.MinValue;

        static ShelfPanel instance;

        [SerializeField, Tooltip("패널 몸통 — 이것을 옮기면 자리, Scale이 크기")] RectTransform card;
        [SerializeField] DropletDial dial;
        [SerializeField] TextMeshProUGUI percentLabel, countLabel;
        [SerializeField] Button closeButton;
        [SerializeField, Tooltip("이름 블록 (0 = 글자 · 1 = 번호). 놓인 자리로 떨어진다")] RectTransform[] cubes = new RectTransform[2];
        [SerializeField] CanvasGroup[] cubeGroups = new CanvasGroup[2];
        [SerializeField] TextMeshProUGUI[] cubeLabels = new TextMeshProUGUI[2];
        readonly UIShape[][] cubeShapes = new UIShape[2][]; // 옆면 · 테두리 · 앞면 (그리는 순서)
        readonly Vector2[] cubeRests = new Vector2[2];
        readonly float[] cubeTilts = new float[2];
        Vector3 cardScale;
        bool popping;
        Shelf shelf;
        float openedAt, closeAt, shownFill;
        int shownStored = -1, shownCapacity;

        int tapId = NoPointer;
        Vector2 tapFrom;
        float tapAt;
        Shelf tapShelf;

        public static Shelf Shown => instance != null ? instance.shelf : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => instance = null;

        void Awake()
        {
            instance = this;
            cardScale = card.localScale;
            for (var i = 0; i < 2; i++)
            {
                cubeRests[i] = cubes[i].anchoredPosition;
                cubeShapes[i] = cubes[i].GetComponentsInChildren<UIShape>(true);
                cubeTilts[i] = Mathf.DeltaAngle(0f, cubes[i].localEulerAngles.z);
            }
            closeButton.onClick.AddListener(() => closeAt = Time.unscaledTime + CloseDelay);
            card.gameObject.SetActive(false);
        }

        /// <summary>편집하며 하이어라키에서 꺼 둔 패널도 쓴다 (첫 간판이 설 때).</summary>
        internal static void Wake()
        {
            if (instance != null) return;
            var panel = FindFirstObjectByType<ShelfPanel>(FindObjectsInactive.Include);
            if (panel != null) panel.gameObject.SetActive(true);
        }

        public static void Show(Shelf target)
        {
            if (instance == null || target == null) return;
            instance.Open(target);
        }

        public static void Hide()
        {
            if (instance == null) return;
            instance.shelf = null;
            instance.closeAt = 0f;
            instance.card.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        void Update()
        {
            if (GameManager.Instance == null || GameManager.Instance.IsGameplayInputBlocked || Camera.main == null)
            {
                tapId = NoPointer;
                if (card.gameObject.activeSelf) Hide();
                return;
            }
            ReadTap();
            if (closeAt > 0f && Time.unscaledTime >= closeAt) Hide();
            if (shelf != null) Refresh();
            else if (card.gameObject.activeSelf) Hide(); // 선반이 치워짐
        }

        // ── 누르기 ──

        void ReadTap()
        {
            foreach (var pointer in PointerInput.Active)
            {
                if (pointer.Phase == TouchPhase.Began && !UiHitTest.IsOverUi(pointer.Position))
                {
                    tapId = pointer.Id;
                    tapFrom = pointer.Position;
                    tapAt = Time.unscaledTime;
                    tapShelf = ShelfAt(pointer.Position);
                    if (shelf != null && tapShelf != shelf) Hide();
                }
                if (pointer.Id != tapId) continue;
                if (StaffDragger.Holds(pointer.Id) || StaffInfoSheet.Shown != null) // 선반 앞 알바를 누른 것
                {
                    tapId = NoPointer;
                    if (shelf != null) Hide();
                    continue;
                }
                if (!pointer.IsEnding) continue;
                tapId = NoPointer;
                var still = (pointer.Position - tapFrom).magnitude < Mathf.Min(Screen.width, Screen.height) * 0.03f; // 조이스틱 끌기는 누르기가 아니다
                if (pointer.Phase != TouchPhase.Ended || !still || Time.unscaledTime - tapAt > TapTime || tapShelf == null) continue;
                if (tapShelf == shelf) Hide();
                else Open(tapShelf);
            }
        }

        static Shelf ShelfAt(Vector2 screen)
        {
            var ray = Camera.main.ScreenPointToRay(screen);
            Shelf best = null;
            var nearest = float.MaxValue;
            foreach (var one in Warehouse.Instance.Shelves)
            {
                if (one == null || one.Sign == null || !one.Sign.Hit(ray, out var distance) || distance >= nearest) continue;
                nearest = distance;
                best = one;
            }
            return best;
        }

        // ── 열기 · 내용 ──

        void Open(Shelf target)
        {
            shelf = target;
            closeAt = 0f;
            openedAt = Time.unscaledTime;
            popping = true;
            shownFill = 0f;
            shownStored = -1;
            var scaler = GetComponent<CanvasScaler>();
            scaler.referenceResolution = Screen.width > Screen.height ? new Vector2(1920f, 1080f) : new Vector2(1080f, 1920f);
            cubeLabels[0].text = target.Item.Id;
            cubeLabels[1].text = target.Number.ToString();
            var tint = target.Item.TapeColor;
            for (var i = 0; i < 2; i++) // 상자와 같은 색 (2026-12-24 사용자)
            {
                cubeShapes[i][0].color = Color.Lerp(tint, Color.black, 0.25f);
                cubeShapes[i][1].color = Color.Lerp(tint, Color.white, 0.4f);
                cubeShapes[i][2].color = tint;
                cubeLabels[i].color = ShelfSign.NameColor(tint);
            }
            card.gameObject.SetActive(true);
            Refresh();
            if (target.Sign != null) target.Sign.Nod();
        }

        void Refresh()
        {
            var percent = ShelfSign.Percent(shelf.Stored, shelf.Capacity);
            if (shelf.Stored != shownStored || shelf.Capacity != shownCapacity)
            {
                shownStored = shelf.Stored;
                shownCapacity = shelf.Capacity;
                percentLabel.text = $"{percent}<size=55%>%</size>";
                countLabel.text = $"{shownStored}/{shownCapacity}박스";
            }
            // 고리는 비율까지 부드럽게 차오른다 — 마지막에 물방울이 붙는 모습이 보임
            var goal = shelf.Capacity > 0 ? Mathf.Clamp01((float)shelf.Stored / shelf.Capacity) : 0f;
            shownFill = Mathf.Lerp(shownFill, goal, 1f - Mathf.Exp(-7f * Time.unscaledDeltaTime));
            if (Mathf.Abs(shownFill - goal) < 0.001f) shownFill = goal;
            dial.Show(shownFill, ShelfSign.Level(percent));

            if (!popping) return; // 다 튀면 손대지 않는다 — Play 중에도 Inspector로 옮길 수 있게
            var t = Time.unscaledTime - openedAt;
            popping = t < 0.6f;
            card.localScale = cardScale * (t < 0.4f ? 1f - 0.38f * Mathf.Exp(-13f * t) * Mathf.Cos(21f * t) : 1f); // 고고 창 튀기
            for (var i = 0; i < 2; i++) // 이름 블록이 하나씩 떨어져 쌓인다
            {
                var k = Mathf.Clamp01((t - i * 0.09f) / 0.45f) - 1f;
                var drop = 1f + 2.7f * k * k * k + 1.7f * k * k; // OutBack
                cubes[i].anchoredPosition = cubeRests[i] + Vector2.up * (46f * (1f - drop));
                cubes[i].localRotation = Quaternion.Euler(0f, 0f, Mathf.LerpUnclamped(-24f, cubeTilts[i], drop));
                cubeGroups[i].alpha = Mathf.Clamp01((k + 1f) * 4f);
            }
        }
    }
}
