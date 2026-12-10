using System;
using System.Collections;
using System.Collections.Generic;
using APC.Cameras;
using APC.Contracts;
using APC.Core;
using APC.Data;
using APC.Economy;
using APC.Interaction;
using APC.Logistics;
using APC.Site;
using APC.Staff;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// 튜토리얼 (GDD 13, M29-1 2026-12-01). 사무실 3방만 지은 채 시작 — 하차 · 스캔 · 보관 · 상차 구역을 사무실 `구역` 탭에서 사서 사장실 `배치`로 놓기
    /// → 선반 갈 · 초 · 파를 `오브젝트` 탭에서 사서 `오브젝트 배치`로 놓기 → (트럭 열림) 하차(튜토리얼 1파트) → 작업대 · 스캔 → 선반(→ 2파트 교대) → 검수 → 상차 → 돈 줍기
    /// → 튜토리얼 정산(→ 진짜 1파트) → 무료 하차 알바 → 한 명 더 고용(팝업 닫으면 넘어감) → 알바 끌어 배치.
    /// 그동안 `StartSequence.HoldForTutorial`로 파트 시계 · 트럭을 멈추고(Awake), 영수증 확인 때 `ReleaseTutorial`.
    /// 단계가 시작할 때 게임을 멈추고 카메라가 대상으로 날아가 확대 → `holdTime`초(또는 탭) 뒤 돌아와 재개, 그 뒤로는 가이드 화살표가 대상을 가리킨다.
    /// 안내 글은 화면 위 한 줄 배너 (단계가 끝날 때까지). 첫 고용은 무료 · 픽업 3 · 이동속도 1 고정 하차 알바 (기본 옷).
    /// 저장이 없으므로 새 게임마다 처음부터. 씬 `Site/Logistics`에 하나. UI는 실행 중 만든다.
    /// </summary>
    public sealed class TutorialGuide : MonoBehaviour
    {
        sealed class Step
        {
            public string Message;
            public Func<Transform> Target; // null이면 강조 · 화살표 없음 (대상이 아직 없으면 생길 때까지 기다림)
            public Func<bool> Done;
        }

        public static TutorialGuide Instance { get; private set; }

        /// <summary>디버그 메뉴: 시작할 때 튜토리얼을 건너뛴다.</summary>
        public static bool Disabled;

        [SerializeField, Tooltip("끄면 튜토리얼 없이 시작")] bool runOnStart = true;
        [SerializeField, Min(0.05f), Tooltip("카메라가 대상으로 날아가는 시간 (초, 실제 시간)")] float flyDuration = 0.6f;
        [SerializeField, Min(0f), Tooltip("대상을 비추는 시간 (초, GDD 13 임시 1.5~2). 화면을 누르면 바로 돌아온다")] float holdTime = 1.8f;
        [SerializeField, Range(0.2f, 1.5f), Tooltip("확대 = 기본 거리 × 이 값")] float zoom = 0.7f;
        [SerializeField, Tooltip("첫 고용 무료 알바 스탯 (GDD 13: 픽업 3 · 이동속도 1)")] StaffStats freeHireStats = new(1, 3);
        [SerializeField, Min(0f), Tooltip("끝 안내를 띄워 두는 시간 (초)")] float finishDuration = 3f;
        [SerializeField, Min(0f), Tooltip("단계가 시작하고 강조(게임 멈춤)까지 기다리는 시간 (초, 실제 시간) — 해금 팝 연출이 멈춘 채 작게 남지 않게")] float spotlightDelay = 1f;

        [Header("하이어라키 참조 — 배너")]
        [SerializeField] TMP_Text banner;
        [SerializeField] GameObject bannerRoot;
        [SerializeField] CanvasScaler bannerScaler;
        bool portrait; // 배너 배치에 적용된 화면 방향 (세로 = true)
        Interactor player;
        int stepIndex = -1;
        bool skipStep;
        bool bannerOn;
        bool spotlighting;

        public bool Running => stepIndex >= 0;
        public int StepIndex => stepIndex;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        void Awake()
        {
            Instance = this;
            if (runOnStart && !Disabled) StartSequence.HoldForTutorial(); // 구역을 다 놓을 때까지 시계 · 트럭 멈춤 (세이브를 이어 하면 Start에서 풂)
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            GuideArrow.TutorialTarget = null;
        }

        // 배너는 팝업(정산 · 책상)이 열려 있으면 숨긴다 — 팝업 위를 가리지 않게. 강조 중(게임 멈춤)에는 보인다
        void Update()
        {
            if (bannerRoot == null) return;
            if (IsPortrait() != portrait) ApplyBannerLayout(IsPortrait()); // 화면 회전
            var show = bannerOn && (spotlighting || GameManager.Instance.State.CurrentValue != GameState.Popup);
            if (bannerRoot.activeSelf != show) bannerRoot.SetActive(show);
        }

        IEnumerator Start()
        {
            if (!runOnStart || Disabled) yield break;
            yield return null; // 모듈 · 선반 · 알바 서비스가 Start를 마칠 때까지
            if (Core.GameSave.Instance != null && Core.GameSave.Instance.Loaded)
            {
                StartSequence.ReleaseTutorial(); // 세이브를 이어 하면 튜토리얼 없음 (M31-9)
                yield break;
            }
            if (bannerRoot != null)
            {
                ApplyBannerLayout(IsPortrait());
                bannerRoot.SetActive(false);
            }
            foreach (var who in Interactor.All)
            {
                if (who.GetComponent<StaffWorker>() == null) player = who;
            }
            StartCoroutine(ShowPiggyOnFirstCash());
            yield return Run();
        }

        /// <summary>
        /// 튜토리얼 중 저금통에 처음 돈이 들어오면(사무실을 지은 뒤 첫 돈 줍기) 저금통을 한 번 비춘다 (2026-11-27 피드백).
        /// 단계 강조와 겹치지 않게 화면이 비었을 때(게임 중 · 강조 없음).
        /// </summary>
        IEnumerator ShowPiggyOnFirstCash()
        {
            var piggy = GameManager.Instance.Wallet.Piggy;
            yield return new WaitUntil(() => piggy.CurrentValue > 0); // 사무실 전에는 돈이 바로 지갑으로 가서 0
            if (!Running) yield break; // 튜토리얼이 이미 끝났으면 비추지 않음
            yield return new WaitUntil(() => !spotlighting && GameManager.Instance.State.CurrentValue == GameState.Playing);
            var view = FindFirstObjectByType<PiggyBankView>();
            if (view != null) yield return Spotlight(view.transform.position);
        }

        /// <summary>디버그: 지금 단계를 끝난 것으로 친다.</summary>
        public void SkipStep() => skipStep = true;

        /// <summary>디버그: 튜토리얼을 끝낸다.</summary>
        public void Stop()
        {
            StopAllCoroutines();
            Finish(false);
        }

        IEnumerator Run()
        {
            var steps = CreateSteps();
            for (stepIndex = 0; stepIndex < steps.Count; stepIndex++)
            {
                var step = steps[stepIndex];
                skipStep = false;
                ShowBanner(step.Message);

                // 대상이 생길 때까지 (레벨 · 건설 타일 등) 기다렸다가, 화면이 비어 있을 때(팝업 · 연출 없음) 한 번 강조한다
                Transform target = null;
                var spotlit = step.Target == null;
                var stepStart = Time.unscaledTime;
                while (!skipStep && !step.Done())
                {
                    if (step.Target != null) target = step.Target() ?? target; // 단계 안에서 대상이 바뀔 수 있음 (사무실 PC에서 사고 → 사장실 PC에서 놓기)
                    GuideArrow.TutorialTarget = target;
                    if (!spotlit && target != null && GameManager.Instance.State.CurrentValue == GameState.Playing
                        && Time.unscaledTime - stepStart >= spotlightDelay)
                    {
                        spotlit = true;
                        yield return Spotlight(target.position);
                        continue;
                    }
                    yield return new WaitForSecondsRealtime(0.2f);
                }
                Server.Metrics.Log(Server.MetricEvents.TutorialStep, ("step", stepIndex + 1), ("total", steps.Count)); // 끝낸 단계 — step == total이면 튜토리얼 완료
            }
            Finish(true);
        }

        void Finish(bool completed)
        {
            stepIndex = -1;
            StartSequence.ReleaseTutorial(); // 디버그로 멈춰도 게임은 보통대로
            GuideArrow.TutorialTarget = null;
            if (bannerRoot == null) return;
            if (!completed)
            {
                bannerOn = false;
                return;
            }
            ShowBanner("튜토리얼 끝! 물류센터를 키워 보세요");
            StartCoroutine(HideLater());
        }

        IEnumerator HideLater()
        {
            yield return new WaitForSecondsRealtime(finishDuration);
            bannerOn = false;
        }

        /// <summary>게임 멈춤 → 카메라 대상으로 이동 · 확대 → `holdTime`초 또는 탭 → 돌아와 재개.</summary>
        IEnumerator Spotlight(Vector3 point)
        {
            var rig = Camera.main != null ? Camera.main.GetComponent<CameraRig>() : null;
            if (rig == null) yield break;
            var gm = GameManager.Instance;
            gm.OpenPopup();
            spotlighting = true;
            yield return rig.Spotlight(point, zoom, flyDuration).WaitForCompletion();
            for (var t = 0f; t < holdTime && !Tapped(); t += Time.unscaledDeltaTime) yield return null;
            rig.EndSpotlight();
            spotlighting = false;
            gm.ClosePopup();
        }

        static bool Tapped()
        {
            var pointer = Pointer.current;
            return pointer != null && pointer.press.wasPressedThisFrame;
        }

        List<Step> CreateSteps()
        {
            var staff = StaffService.Instance;
            var deskOpened = false; // 고용 팝업을 열었다 닫으면 넘어감
            var assignedBefore = -1; // 배치 단계 시작 때 StaffService.Assigned
            return new List<Step>
            {
                // 구역 사기 · 놓기 (M29-1): 처음 하나는 나눠서 자세히, 나머지는 한 단계로
                new()
                {
                    Message = "사무실 컴퓨터 [구역] 탭에서 하차 구역을 사세요",
                    Target = () => DeskPc(ContractPopup.Desk.Office),
                    Done = () => Owns("In1"),
                },
                new()
                {
                    Message = "사장실 컴퓨터 [배치] 탭에서 하차 구역을 바깥 테두리 빈 칸에 놓고 [배치 적용]하세요",
                    Target = () => DeskPc(ContractPopup.Desk.Boss),
                    Done = () => Built("In1"),
                },
                ZoneStep("스캔 구역", "Scan"),
                ZoneStep("보관 구역", "Store1"),
                ZoneStep("상차 구역", "Out1"),
                new()
                {
                    Message = "사무실 컴퓨터 [오브젝트] 탭에서 갈색 · 초록 · 파랑 선반을 하나씩 사세요",
                    Target = () => DeskPc(ContractPopup.Desk.Office),
                    Done = () => ShelfIds.TrueForAll(id => GameManager.Instance.Objects.Owned(id) > 0),
                },
                new()
                {
                    Message = "사장실 컴퓨터 [배치] → [오브젝트 배치]에서 선반 3개를 보관 구역에 놓고 [적용]하세요",
                    Target = () => ObjectPlacer.Instance != null && ObjectPlacer.Instance.IsActive ? null : DeskPc(ContractPopup.Desk.Boss),
                    Done = () =>
                    {
                        if (!ShelfIds.TrueForAll(id => PlacedObject.CountPlaced(id) > 0) || (ObjectPlacer.Instance != null && ObjectPlacer.Instance.IsActive)) return false;
                        StartSequence.OpenTrucks(); // 준비 끝 → 튜토리얼 하차 트럭이 온다
                        return true;
                    },
                },
                new()
                {
                    Message = "트럭이 팔레트에 쏟은 상자를 집으세요", // M24-1: 트럭이 하차 팔레트에 쏟고 떠남 (엑셀)
                    Target = () => Find<StorageZone>(z => z.Storage != null && z.Storage.Kind == StorageKind.Pallet),
                    Done = () =>
                    {
                        PartService.Instance?.BeginTutorialPart(); // 튜토리얼 1파트(하차) — 시계 없음
                        return player != null && player.Stack != null && player.Stack.Items.Count > 0;
                    },
                },
                new()
                {
                    Message = "팔레트의 상자를 스캔 작업대로 옮기세요",
                    Target = () => Find<StorageZone>(z => z.Storage != null && z.Storage.Kind == StorageKind.Pallet),
                    Done = () => ScanPalletHasBoxes() || StorageZone.ScanCount > 0,
                },
                new()
                {
                    Message = "스캔 작업대 앞에 서서 스캔하세요",
                    Target = () => Find<StorageZone>(z => z.Storage != null && z.Storage.Kind == StorageKind.Scan),
                    Done = () => StorageZone.ScanCount > 0,
                },
                new()
                {
                    Message = $"분류대의 상자 {PartService.TutorialBoxes}개를 모두 같은 색 선반에 올리세요", // 작업대 · 스캔 → 분류대 → 선반 (M24)
                    Target = () => Find<Shelf>(s => s.Item != null),
                    Done = () =>
                    {
                        if (ShelvedCount() < PartService.TutorialBoxes) return false;
                        PartService.Instance?.ShiftTutorial(); // 튜토리얼 상자가 모두 선반에 오르면 2파트(상차)로 교대
                        return true;
                    },
                },
                new()
                {
                    // 검수된 상자만 상차로 나간다 (M25-2)
                    Message = "선반 앞에 서서 상자를 검수하세요",
                    Target = () => Find<Shelf>(s => s.CountUninspected > 0) ?? Find<Shelf>(s => s.Item != null),
                    Done = () => InspectedCount() > 0,
                },
                new()
                {
                    Message = "상차 트럭에 주문한 상자를 실으세요",
                    Target = () => Find<TruckLoadZone>(_ => true),
                    Done = () => Find<CashZone>(c => c.StoredCash > 0) != null,
                },
                new()
                {
                    Message = "돈을 주우세요",
                    Target = () => Find<CashZone>(c => c.StoredCash > 0) ?? Find<CashZone>(_ => true),
                    Done = () => Find<CashZone>(c => c.StoredCash > 0) == null,
                },
                new()
                {
                    // 튜토리얼 상차 파트를 끝내 영수증을 보여 주고, [확인]하면 진짜 1일 오전 (2026-11-20, M26)
                    Message = "하루가 끝났어요. 영수증을 확인하세요",
                    Target = null,
                    Done = () =>
                    {
                        var parts = PartService.Instance;
                        if (parts == null) return true;
                        if (parts.Tutorial && parts.IsRunning) parts.EndPart();
                        if (parts.Tutorial || !parts.IsRunning) return false;
                        StartSequence.ReleaseTutorial(); // 이제 보통 게임 (트럭 · 건설 타일)
                        return true;
                    },
                },
                new()
                {
                    Message = "인사 담당실 컴퓨터에서 하차 알바를 고용하세요 (무료)",
                    Target = () => DeskPc(ContractPopup.Desk.Hr),
                    Done = () =>
                    {
                        if (staff == null) return true;
                        if (staff.Workers.Count > 0) return true;
                        staff.OfferFreeCandidate(StaffRole.Unload, freeHireStats); // 파트가 바뀌어 후보가 새로 뽑혀도 다시 넣는다
                        return false;
                    },
                },
                new()
                {
                    Message = "원하는 알바를 한 명 더 고용하세요",
                    Target = () => DeskPc(ContractPopup.Desk.Hr),
                    Done = () =>
                    {
                        if (staff == null || staff.Workers.Count >= Mathf.Min(2, staff.MaxStaff)) return true;
                        // 돈이 모자라도 막히지 않게: 고용 팝업을 닫으면 넘어간다
                        var popup = GameManager.Instance.State.CurrentValue == GameState.Popup;
                        if (popup && !spotlighting) deskOpened = true;
                        return deskOpened && !popup;
                    },
                },
                new()
                {
                    // 알바 직무 = 인사실 명부 탭에서 대기실 → 직무 칸 (M35-1, 옛 끌어서 배치 M24-5 삭제)
                    Message = "인사 담당실 컴퓨터 [명부]에서 대기실 알바를 누르고 직무 칸을 눌러 배치하세요",
                    Target = () => DeskPc(ContractPopup.Desk.Hr),
                    Done = () =>
                    {
                        if (staff == null || staff.Workers.Count == 0) return true;
                        if (assignedBefore < 0) assignedBefore = StaffService.Assigned;
                        return StaffService.Assigned > assignedBefore;
                    },
                },
            };
        }

        static readonly List<string> ShelfIds = new() { "ShelfBrown", "ShelfGreen", "ShelfBlue" };

        /// <summary>구역 하나 사서 놓기 (사무실 `구역` 탭 → 사장실 `배치`): 사기 전엔 사무실 PC, 산 뒤엔 사장실 PC를 가리킨다.</summary>
        static Step ZoneStep(string name, string placementId) => new()
        {
            Message = $"{name}도 사서 놓으세요 — 사무실 [구역] → 사장실 [배치]",
            Target = () => DeskPc(Owns(placementId) ? ContractPopup.Desk.Boss : ContractPopup.Desk.Office),
            Done = () => Built(placementId),
        };

        static Transform DeskPc(ContractPopup.Desk desk) => Find<ContractPC>(pc => pc.Room == desk);

        static bool Owns(string id) => Built(id) || (SiteExpansion.Instance != null && SiteExpansion.Instance.Owns(id));

        static int InspectedCount()
        {
            var n = 0;
            foreach (var shelf in FindObjectsByType<Shelf>(FindObjectsSortMode.None)) n += shelf.Count.CurrentValue - shelf.CountUninspected;
            return n;
        }

        static int ShelvedCount()
        {
            var n = 0;
            foreach (var shelf in FindObjectsByType<Shelf>(FindObjectsSortMode.None)) n += shelf.Count.CurrentValue;
            return n;
        }

        static bool Built(string id) => SiteGrid.Instance == null || SiteGrid.Instance.IsUnlocked(id);

        static bool ScanPalletHasBoxes()
        {
            foreach (var storage in SharedStorage.All)
            {
                if (storage.Kind == StorageKind.Scan && storage.UnsortedCount > 0) return true;
            }
            return false;
        }

        static Transform Find<T>(Predicate<T> match) where T : Component
        {
            foreach (var c in FindObjectsByType<T>(FindObjectsSortMode.None))
            {
                if (match(c)) return c.transform;
            }
            return null;
        }

        void ShowBanner(string text)
        {
            if (banner == null) return;
            banner.text = text;
            bannerOn = true;
        }

        static bool IsPortrait() => ScreenLayout.Portrait; // 화면 방향 플래그 (M21-1)

        /// <summary>
        /// 가로: 1920×1080 높이 기준, 가운데 고정 너비 1100.
        /// 세로: 1080×2340 너비 기준, 좌우 여백 20으로 화면 너비를 따라 늘어남, 화면 위에서 1/5 지점.
        /// </summary>
        void ApplyBannerLayout(bool toPortrait)
        {
            portrait = toPortrait;
            var r = (RectTransform)bannerRoot.transform;
            if (portrait)
            {
                bannerScaler.referenceResolution = new Vector2(1080f, 2340f);
                bannerScaler.matchWidthOrHeight = OrientationCanvasScaler.ComputeMatch(Screen.width, Screen.height, bannerScaler.referenceResolution);
                r.anchorMin = new Vector2(0f, 0.8f); // 화면 위에서 1/5 지점 (기기 비율과 상관없이)
                r.anchorMax = new Vector2(1f, 0.8f);
                r.pivot = new Vector2(0.5f, 0.5f);
                r.anchoredPosition = Vector2.zero;
                r.sizeDelta = new Vector2(-40f, 84f);
            }
            else
            {
                bannerScaler.referenceResolution = new Vector2(1920f, 1080f);
                bannerScaler.matchWidthOrHeight = OrientationCanvasScaler.ComputeMatch(Screen.width, Screen.height, bannerScaler.referenceResolution);
                r.anchorMin = r.anchorMax = new Vector2(0.5f, 1f);
                r.pivot = new Vector2(0.5f, 1f);
                r.anchoredPosition = new Vector2(0f, -110f); // HUD 돈 · 저금통 줄 아래
                r.sizeDelta = new Vector2(1100f, 84f);
            }
        }
    }
}
