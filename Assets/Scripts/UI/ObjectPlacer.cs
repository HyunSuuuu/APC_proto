using System.Collections.Generic;
using APC.Cameras;
using APC.Controls;
using APC.Core;
using APC.Site;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// 오브젝트 배치 화면 (M31-5, GDD 19b 2026-11-30): HUD [배치] 팝업의 [오브젝트] → 팝업을 닫고 3D 부지를 비스듬히 위에서(`PlacementCameraConfig`) 본다. 게임은 멈춘다.
    /// 위 = [구역](칸 지도 팝업으로) · [되돌리기] · [적용] · [닫기], 아래 = 보관함 카드 줄(테두리 = 강화 단계 흰 → 동 → 은 → 금).
    /// 빈 곳을 끌면 카메라 이동, 두 손가락 · 휠 = 줌. 놓기 · 옮기기 · 돌리기 · 빼기 · 검사 · 격자 = ObjectPlacer.Edit.cs, 적용 · 되돌리기 · 동선 검사 = ObjectPlacer.Apply.cs.
    /// 적용 안 한 변경이 있으면 [닫기] · [구역]에서 확인창 → [버리기]면 되돌리고 나간다.
    /// </summary>
    public sealed partial class ObjectPlacer : MonoBehaviour
    {
        public static ObjectPlacer Instance { get; private set; }

        [SerializeField, Tooltip("위 버튼 줄 · 아래 카드 줄 묶음 (꺼진 채)")] GameObject ui;
        [SerializeField, Tooltip("[구역 | 오브젝트] 알약형 세그먼트 토글")] PlacementModeToggle placementToggle;
        [SerializeField] Button undoButton;
        [SerializeField] Button applyButton;
        [SerializeField] Button closeButton;
        [SerializeField] TMP_Text hintLabel;
        [SerializeField, Tooltip("보관함 카드 원본 (꺼진 채, 가로 줄 Content 아래). 자식 Frame · Icon · Name · Count")] RectTransform cardTemplate;
        [SerializeField, Tooltip("보관함이 비었을 때 안내")] TMP_Text emptyLabel;
        [SerializeField, Tooltip("배치 화면 동안 숨길 HUD")] GameObject[] hideWhileActive;
        [SerializeField, Tooltip("강화 단계 테두리 색 (1단계부터, 넘치면 마지막)")] Color[] stageColors =
        {
            Color.white, new(0.80f, 0.50f, 0.25f), new(0.78f, 0.80f, 0.86f), new(1f, 0.80f, 0.20f),
        };
        [SerializeField, Min(0.1f), Tooltip("휠 한 칸 줌 배율")] float wheelZoom = 1.12f;
        [Header("적용 안 한 변경 확인창 (3단계)")]
        [SerializeField] GameObject confirmPanel;
        [SerializeField] Button confirmYes;
        [SerializeField] Button confirmNo;

        System.Action pendingLeave;
        System.Action pendingCancel;

        /// <summary>[닫기] · [구역]: 적용 안 한 변경이 있으면 확인창 → [버리기]면 되돌리고 진행, [취소]면 onCancel 후 유지.</summary>
        void ConfirmLeave(System.Action leave, System.Action onCancel = null)
        {
            if (!HasChanges)
            {
                leave();
                return;
            }
            pendingLeave = leave;
            pendingCancel = onCancel;
            confirmPanel.SetActive(true);
        }

        public bool IsActive { get; private set; }

        CameraRig rig;
        readonly List<RectTransform> cards = new();
        readonly List<bool> hiddenWasActive = new();
        System.IDisposable inventorySub;
        readonly HashSet<int> uiPointers = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        void Awake()
        {
            Instance = this;
            if (placementToggle != null) placementToggle.OnModeRequested += OnPlacementToggleRequested;
            closeButton.onClick.AddListener(() => ConfirmLeave(End));
            undoButton.onClick.AddListener(Revert);
            applyButton.onClick.AddListener(Apply);
            confirmYes.onClick.AddListener(() =>
            {
                confirmPanel.SetActive(false);
                var then = pendingLeave;
                pendingLeave = null;
                pendingCancel = null;
                then?.Invoke();
            });
            confirmNo.onClick.AddListener(() =>
            {
                confirmPanel.SetActive(false);
                var cancel = pendingCancel;
                pendingLeave = null;
                pendingCancel = null;
                cancel?.Invoke();
            });
            confirmPanel.SetActive(false);
            rotateButton.onClick.AddListener(RotateSelected);
            removeButton.onClick.AddListener(RemoveSelected);
            selectPanel.SetActive(false);
            ui.SetActive(false);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            inventorySub?.Dispose();
        }

        /// <summary>배치 화면 시작 — 지금 화면 가운데의 구역으로 카메라를 옮긴다.</summary>
        public void Begin()
        {
            if (IsActive || Camera.main == null) return;
            rig = Camera.main.GetComponent<CameraRig>();
            if (rig == null) return;
            IsActive = true;
            GameManager.Instance.OpenPopup(); // 게임 멈춤 + 이동 · 상호작용 막음
            var banner = FindFirstObjectByType<LevelUpBanner>();
            if (banner != null) banner.Dismiss();
            hiddenWasActive.Clear();
            foreach (var go in hideWhileActive)
            {
                hiddenWasActive.Add(go.activeSelf);
                go.SetActive(false);
            }

            var config = GameManager.Instance.Database.PlacementCamera;
            rig.ScreenToGround(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f), out var center);
            rig.BeginTopDown(ZoneBounds(center), config.MoveDuration, config.Pitch, config.Yaw);

            ui.SetActive(true);
            if (placementToggle != null) placementToggle.SetMode(PlacementModeToggle.Mode.Object, true);
            BeginEditing();
            var inventory = GameManager.Instance.Objects;
            inventorySub = inventory?.Changed.Subscribe(_ => BuildCards());
            BuildCards();
            Hint("보관함 카드를 눌러 놓으세요 · 빈 곳을 끌면 화면 이동");
        }

        /// <summary>[닫기] — 게임으로. 적용 안 한 변경은 되돌린다 (확인은 ConfirmLeave가 먼저 받음).</summary>
        public void End()
        {
            if (!IsActive) return;
            if (HasChanges) Revert();
            IsActive = false;
            confirmPanel.SetActive(false);
            pendingLeave = null;
            pendingCancel = null;
            inventorySub?.Dispose();
            inventorySub = null;
            uiPointers.Clear();
            EndEditing();
            ui.SetActive(false);
            for (var i = 0; i < hideWhileActive.Length; i++) hideWhileActive[i].SetActive(hiddenWasActive[i]);
            rig.EndTopDown();
            GameManager.Instance.ClosePopup();
        }

        void OnPlacementToggleRequested(PlacementModeToggle.Mode mode)
        {
            if (mode != PlacementModeToggle.Mode.Zone) return;
            ConfirmLeave(ToZones, () =>
            {
                if (placementToggle != null) placementToggle.SetMode(PlacementModeToggle.Mode.Object, false);
            });
        }

        /// <summary>[구역] — 칸 지도(구역 배치) 팝업으로.</summary>
        void ToZones()
        {
            End();
            if (ContractPopup.Instance != null) ContractPopup.Instance.OpenPlacement();
        }

        /// <summary>그 지점이 든 모듈 칸 (없으면 그 지점 둘레 한 칸) — 카메라가 이 칸을 채운다.</summary>
        static Bounds ZoneBounds(Vector3 point)
        {
            var grid = SiteGrid.Instance;
            var size = GameManager.Instance.Database.Site.CellSize;
            if (grid != null)
            {
                SiteModule best = null;
                var bestDistance = float.MaxValue;
                foreach (var entry in grid.Entries)
                {
                    if (entry.instance == null || !entry.instance.gameObject.activeInHierarchy) continue;
                    var d = (entry.instance.transform.position - point).sqrMagnitude;
                    if (d >= bestDistance) continue;
                    bestDistance = d;
                    best = entry.instance;
                }
                if (best != null) point = best.transform.position;
            }
            return new Bounds(new Vector3(point.x, 0f, point.z), new Vector3(size, 0f, size));
        }

        void BuildCards()
        {
            foreach (var card in cards) Destroy(card.gameObject);
            cards.Clear();
            cardTemplate.gameObject.SetActive(false);
            var inventory = GameManager.Instance.Objects;
            var entries = inventory != null ? inventory.Entries() : new List<(Data.ObjectDefinition, int, int)>();
            if (emptyLabel != null) emptyLabel.gameObject.SetActive(entries.Count == 0);
            foreach (var (definition, stage, count) in entries)
            {
                var card = Instantiate(cardTemplate, cardTemplate.parent);
                card.gameObject.SetActive(true);
                card.name = $"{definition.id}_{stage}";
                card.Find("Frame").GetComponent<Image>().color = stageColors[Mathf.Clamp(stage - 1, 0, stageColors.Length - 1)];
                var icon = card.Find("Icon").GetComponent<Image>();
                icon.sprite = definition.icon;
                icon.enabled = definition.icon != null;
                card.Find("Name").GetComponent<TMP_Text>().text = stage > 1 ? $"{definition.displayName} {stage}단계" : definition.displayName;
                card.Find("Count").GetComponent<TMP_Text>().text = $"×{count}";
                var id = definition.id;
                card.GetComponent<Button>().onClick.AddListener(() => PickCard(id, stage));
                cards.Add(card);
            }
        }

        void Hint(string text)
        {
            if (hintLabel != null) hintLabel.text = text;
        }

        void Update()
        {
            if (!IsActive) return;
            if (confirmPanel.activeSelf) return; // 확인창: 지도 입력 안 받음
            var drag = new List<PointerSample>(2);
            var released = false;
            foreach (var pointer in PointerInput.Active)
            {
                if (pointer.Phase == UnityEngine.InputSystem.TouchPhase.Began && UiHitTest.IsOverUi(pointer.Position)) uiPointers.Add(pointer.Id);
                if (pointer.IsEnding)
                {
                    released |= !uiPointers.Contains(pointer.Id);
                    uiPointers.Remove(pointer.Id);
                    continue;
                }
                if (!uiPointers.Contains(pointer.Id)) drag.Add(pointer);
            }
            if (released && drag.Count == 0) EndDrag();
            if (drag.Count == 1)
            {
                // 누른 순간: 오브젝트 위면 고르고 끌기, 빈 곳이면 고르기 풀고 카메라 (2단계)
                if (drag[0].Phase == UnityEngine.InputSystem.TouchPhase.Began) Press(drag[0].Position);
                if (draggingObject) DragTo(drag[0].Position);
                else if (drag[0].Delta.sqrMagnitude > 0f) rig.PanTopDown(drag[0].PreviousPosition, drag[0].Position);
            }
            else if (drag.Count >= 2)
            {
                var before = Vector2.Distance(drag[0].PreviousPosition, drag[1].PreviousPosition);
                var now = Vector2.Distance(drag[0].Position, drag[1].Position);
                if (before > 1f && now > 1f) rig.ZoomTopDown(before / now);
            }
            var mouse = Mouse.current;
            if (mouse != null && !UiHitTest.IsOverUi(mouse.position.ReadValue()))
            {
                var scroll = mouse.scroll.ReadValue().y;
                if (!Mathf.Approximately(scroll, 0f)) rig.ZoomTopDown(scroll > 0f ? 1f / wheelZoom : wheelZoom);
            }
            DrawOverlay();
            PlaceSelectPanel();
        }
    }
}
