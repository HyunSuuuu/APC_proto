using System;
using System.Collections;
using System.Collections.Generic;
using APC.Core;
using APC.Site;
using UnityEngine;

namespace APC.UI
{
    /// <summary>
    /// 열림 안내 (M48, `튜토리얼_1` `열림 목록` · `열림 단계`): 새로 열리는 모듈 · 오브젝트 · 기능 · 지역마다 짧은 튜토리얼.
    /// 첫 튜토리얼이 끝난 뒤(또는 세이브를 이어 하면) 0.5초마다 목록을 순서대로 보고, 열린(레벨 + 돈 조건) 첫 안내를 돌린다 — 한 번에 하나, 같이 열리면 목록 순서.
    /// 잠금은 첫 튜토리얼과 같다(그 컴퓨터 탭만 · 닫기 · HUD 카메라 버튼, 걷기 자유), 게임 시간은 흐른다(첫 단계 강조만 잠깐 멈춤).
    /// 이미 가진 것(`Owned`)은 해 본 것으로 치고 건너뛴다(옛 세이브). 끝낸 안내 키는 세이브 `progress.guides`. 같은 안내 두 번째부터는 `Short`.
    /// </summary>
    public sealed partial class TutorialGuide
    {
        sealed class Unlock
        {
            public string Id;                 // 엑셀 번호 (E02 …)
            public Func<bool> Opened;         // 열리는 순간 = 레벨 조건 + 돈 조건
            public Func<bool> Owned;          // 이미 가진 것 = 해 본 것 (null = 없음)
            public Func<List<Step>> Steps;    // 처음
            public Func<List<Step>> Short;    // 같은 Id를 해 본 뒤 (null = Steps)
            public Func<string> Key;          // 다시 열리는 안내의 저장 키 (예: E10@2). null = Id
        }

        static readonly HashSet<string> doneGuides = new();
        string currentUnlock; // 돌리는 중인 안내의 키 (null = 없음)

        /// <summary>세이브: 끝낸 열림 안내 키.</summary>
        public static List<string> ExportGuides() => new(doneGuides);

        public static void RestoreGuides(List<string> keys)
        {
            doneGuides.Clear();
            if (keys != null) doneGuides.UnionWith(keys);
        }

        /// <summary>지금 열림 안내를 돌리는 중인가 (디버그 메뉴 표시).</summary>
        public string CurrentUnlock => currentUnlock;

        static bool SeenBefore(string id)
        {
            foreach (var key in doneGuides)
            {
                if (key == id || key.StartsWith(id + "@")) return true;
            }
            return false;
        }

        IEnumerator RunUnlocks()
        {
            var list = CreateUnlocks();
            var wait = new WaitForSecondsRealtime(0.5f);
            while (true)
            {
                yield return wait;
                if (Disabled || GameManager.Instance.State.CurrentValue != GameState.Playing) continue; // 팝업 · 연출 중엔 시작 안 함
                Unlock next = null;
                string nextKey = null;
                foreach (var u in list)
                {
                    var key = u.Key?.Invoke() ?? u.Id;
                    if (key == null || doneGuides.Contains(key) || !u.Opened()) continue;
                    if (u.Owned != null && u.Owned())
                    {
                        doneGuides.Add(key); // 이미 가짐 = 해 본 것
                        continue;
                    }
                    next = u;
                    nextKey = key;
                    break;
                }
                if (next == null) continue;

                currentUnlock = nextKey;
                var steps = SeenBefore(next.Id) && next.Short != null ? next.Short() : next.Steps();
                LockCameraButtons();
                yield return RunSteps(steps, false, null);
                EndUnlock();
            }
        }

        /// <summary>지금 안내를 끝낸 것으로 저장하고 잠금 · 배너를 푼다.</summary>
        void EndUnlock()
        {
            if (currentUnlock != null) doneGuides.Add(currentUnlock);
            currentUnlock = null;
            stepIndex = -1;
            ShowGlow(null);
            if (ContractPopup.Instance != null) ContractPopup.Instance.SetTutorialTab(null);
            UnlockCameraButtons();
            GuideArrow.TutorialTarget = null;
            bannerOn = false;
        }

        List<Unlock> CreateUnlocks()
        {
            // 목록 순서 = 같이 열릴 때 순서 (튜토리얼_1 `열림 목록` F칸: 넓히기 E10 · E11 → 그 레벨 안내 → E22 알림)
            // E01 상차 트럭 더 사기 · E09 상하차 설비는 뺌 (M46-5 · GDD 18장 99, 2026-12-11 사용자)
            var db = GameManager.Instance.Database;
            var staff = Staff.StaffService.Instance;
            return new List<Unlock>
            {
                // ── Lv.1 (M48-2) ──
                new()
                {
                    Id = "E10", // 저금통 — 넓히기 조건(번 돈)이 된 순간, 장마다 (2번째부터 1단계)
                    Key = () => SiteExpansion.Instance != null && SiteExpansion.Instance.Pad != null ? "E10@" + SiteExpansion.Instance.Stage.CurrentValue : null,
                    Opened = () => SiteExpansion.Instance.EarnedReady,
                    Steps = () => new List<Step>
                    {
                        TapStep("저금통이 켜졌어요! (화면을 누르세요)", Pad),
                        PaidStep("서 있으면 돈이 들어가요 — 저금통 앞에 서세요"),
                        TapStep("다 채우면 땅이 넓어져요 (화면을 누르세요)", Pad),
                    },
                    Short = () => new List<Step> { TapStep("저금통이 켜졌어요! 다 채우면 땅이 넓어져요 (화면을 누르세요)", Pad) },
                },
                new()
                {
                    Id = "E08", // 쓰레기 — 1210 규칙(쓰레기통 무제한)이라 '휴게실 바닥 쓰레기가 처음 가득 찼을 때'로 맞춤
                    Opened = () => FullRestArea() != null,
                    Steps = () => new List<Step>
                    {
                        TapStep("쓰레기가 꽉 차면 알바가 못 쉬어요 (화면을 누르세요)", FullRestArea),
                        new()
                        {
                            Message = "지나가면 주워요 — 쓰레기 옆을 걸어요",
                            Target = () => Find<Staff.RestTrash>(_ => true),
                            Done = () => Staff.RestTrash.Carried > 0 || Find<Staff.RestTrash>(_ => true) == null,
                        },
                        new()
                        {
                            Message = "쓰레기통 앞에 서 있으면 버려요",
                            Target = () => Find<Staff.TrashBinZone>(_ => true),
                            Done = () => Staff.RestTrash.Carried == 0,
                        },
                    },
                },
                new()
                {
                    Id = "E02", // 사무실 (자세히)
                    Opened = () => CashAtLeast(ModuleCost("Office")),
                    Owned = () => Owns("Office"),
                    Steps = () => new List<Step>
                    {
                        BuyModuleStep("업그레이드하는 곳이에요 — [구역]에서 사무실을 사요", "Office"),
                        PlaceModuleStep("반짝이는 칸에 사무실을 놓고 [적용]", "Office"),
                        DeskStep("여기서 물건을 키워요 — 사무실 컴퓨터 앞에 서세요", ContractPopup.Desk.Office),
                    },
                },
                new()
                {
                    Id = "E03", // 선반 강화 (자세히)
                    Opened = () => Built("Office") && Find<Logistics.Shelf>(_ => true) != null && CashAtLeast(db.Economy.ShelfStageCosts[0]),
                    Owned = () => UpgradedShelf() != null,
                    Steps = () => new List<Step>
                    {
                        DeskStep("선반을 키울 수 있어요 — 사무실 컴퓨터 앞에 서세요", ContractPopup.Desk.Office, ContractPopup.Tab.Facility),
                        new() { Message = "선반마다 따로 올려요 — 선반 하나를 [올리기]", Done = () => UpgradedShelf() != null },
                        TapStep("상자가 더 많이 들어가요 (화면을 누르세요)", UpgradedShelf),
                    },
                },
                new()
                {
                    Id = "E04", // 사장 강화 (자세히) — 사장실 [스탯]
                    Opened = () => CashAtLeast(Mathf.Min(db.Player.CarrySteps[0].cost, Mathf.Min(db.Player.SpeedSteps[0].cost, db.Player.WorkSteps[0].cost))),
                    Owned = BossUpgraded,
                    Steps = () => new List<Step>
                    {
                        DeskStep("사장님도 강해질 수 있어요 — 사장실 컴퓨터 앞에 서세요", ContractPopup.Desk.Boss, ContractPopup.Tab.Upgrade),
                        new() { Message = "한 번에 더 많이 들어요 — [힘]을 올려요", Done = BossUpgraded },
                        TapStep("걷기 · 일 속도도 올릴 수 있어요 (화면을 누르세요)", null),
                    },
                },
                new()
                {
                    Id = "E05", // 인사 담당실 · 알바 고용 (자세히)
                    Opened = () => CashAtLeast(ModuleCost("HrRoom") + db.Staff.GetHireCost(12)), // 고용금 = 능력치 합 평균 12 기준 (레벨디자인 '알바 고용금 (평균)')
                    Owned = () => Owns("HrRoom"),
                    Steps = () =>
                    {
                        var hired = 0;
                        var assigned = 0;
                        return new List<Step>
                        {
                            BuyModuleStep("알바를 뽑는 곳이에요 — [구역]에서 인사 담당실을 사요", "HrRoom"),
                            PlaceModuleStep("반짝이는 칸에 인사 담당실을 놓고 [적용]", "HrRoom"),
                            DeskStep("후보 3명이 와요 — 인사 담당실 컴퓨터 앞에 서세요", ContractPopup.Desk.Hr, ContractPopup.Tab.Hire),
                            new()
                            {
                                Message = "능력치를 보고 골라요 — 1명을 고용해요",
                                Begin = () => hired = staff.Workers.Count,
                                Done = () => staff.Workers.Count > hired,
                            },
                            new()
                            {
                                Message = "일할 곳을 정해요 — [명부]에서 직무 칸으로 끌어요",
                                Begin = () =>
                                {
                                    assigned = Staff.StaffService.Assigned;
                                    ContractPopup.Instance.SetTutorialTab(ContractPopup.Tab.Roster);
                                },
                                Done = () => Staff.StaffService.Assigned > assigned,
                            },
                            TapStep("일급은 하루마다 나가요 (화면을 누르세요)", NewestWorker),
                        };
                    },
                },
                new()
                {
                    Id = "E06", // 휴게실 · 스트레스 (자세히) — 휴게실이 생긴 뒤부터 스트레스가 오른다 (이미 그 규칙, M27)
                    Opened = () => staff != null && staff.Workers.Count > 0 && CashAtLeast(ModuleCost("Rest")),
                    Owned = () => Owns("Rest"),
                    Steps = () => new List<Step>
                    {
                        BuyModuleStep("알바가 쉬는 곳이에요 — [구역]에서 휴게실을 사요", "Rest"),
                        PlaceModuleStep("반짝이는 칸에 휴게실을 놓고 [적용]", "Rest"),
                        new()
                        {
                            Message = "쉴 곳을 놓아요 — [오브젝트]에서 소파를 사서 휴게실 안에",
                            Begin = () => ContractPopup.Instance.SetTutorialTab(ContractPopup.Tab.Object),
                            Target = () => Placing() ? null : DeskPc(ContractPopup.Desk.Boss),
                            Done = () => !Placing() && PlacedObject.CountPlaced("Sofa") > 0,
                        },
                        TapStep("일하면 스트레스가 쌓여요 (화면을 누르세요)", NewestWorker),
                        TapStep("쉬면 다시 줄어요 (화면을 누르세요)", () => Find<Staff.RestArea>(_ => true)),
                    },
                },
                new()
                {
                    Id = "E07", // 휴게 물건 강화 (짧게)
                    Opened = () => Find<Staff.RestSeat>(_ => true) != null && CashAtLeast(db.Economy.RestStageCosts[0]),
                    Owned = () => Find<Staff.RestSeat>(s => s.Stage >= 2) != null,
                    Steps = () => new List<Step>
                    {
                        DeskStep("휴게실 물건도 키워요 — 사무실 컴퓨터 앞에 서세요", ContractPopup.Desk.Office, ContractPopup.Tab.Facility),
                        new() { Message = "[설비]에서 휴게 물건 하나를 올려요", Done = () => Find<Staff.RestSeat>(s => s.Stage >= 2) != null },
                    },
                },
            };
        }

        static Transform Pad() => SiteExpansion.Instance != null && SiteExpansion.Instance.Pad != null ? SiteExpansion.Instance.Pad.transform : null;

        static Transform FullRestArea() => Find<Staff.RestArea>(r => !r.Usable);

        static Transform UpgradedShelf() => Find<Logistics.Shelf>(s => s.Stage >= 2);

        static bool BossUpgraded()
        {
            var up = GameManager.Instance.Upgrades;
            return up.CarryStep.CurrentValue > 0 || up.SpeedStep.CurrentValue > 0 || up.WorkStep.CurrentValue > 0;
        }

        static Transform NewestWorker()
        {
            var workers = Staff.StaffService.Instance != null ? Staff.StaffService.Instance.Workers : null;
            return workers != null && workers.Count > 0 && workers[^1] != null ? workers[^1].transform : null;
        }

        // ── 안내 조각 ──

        static bool CashAtLeast(int amount) => GameManager.Instance.Wallet.Cash.CurrentValue >= amount;

        static int ModuleCost(string id) => GameManager.Instance.Database.Site.TryGetPlacement(id, out var p) ? p.cost : int.MaxValue;

        static bool Owns(string id) => SiteExpansion.Instance != null && SiteExpansion.Instance.Owns(id);

        /// <summary>사장실 컴퓨터 [구역]에서 산다 (보관함에 들어갈 때까지).</summary>
        Step BuyModuleStep(string message, string id) => new()
        {
            Message = message,
            Begin = () => ContractPopup.Instance.SetTutorialTab(ContractPopup.Tab.Zone),
            Target = () => Placing() ? null : DeskPc(ContractPopup.Desk.Boss),
            Done = () => Owns(id) || Built(id),
        };

        /// <summary>사장실 컴퓨터 [배치]에서 놓는다 — 엑셀 자리를 반짝인다.</summary>
        Step PlaceModuleStep(string message, string id) => new()
        {
            Message = message,
            Begin = () =>
            {
                ContractPopup.Instance.SetTutorialTab(ContractPopup.Tab.Module);
                // 반짝이는 칸 = 레이아웃 자리에서 가장 가까운 빈 칸 (시작 세트를 플레이어가 놓아 레이아웃 자리가 차 있을 수 있음)
                var preferred = GameManager.Instance.Database.Site.TryGetPlacement(id, out var p) ? new Vector2Int(p.column, p.row) : Vector2Int.zero;
                if (SiteGrid.Instance.TryFindEmptyCell(preferred, out var cell)) ShowGlow(cell);
            },
            Target = () => Placing() ? null : DeskPc(ContractPopup.Desk.Boss),
            Done = () =>
            {
                if (!Built(id)) return false;
                ShowGlow(null);
                return true;
            },
        };

        /// <summary>대상을 보여 주고 화면을 누르면 끝 (컴퓨터 탭 잠금을 푼다 — 컴퓨터를 닫고 볼 수 있게). target null = 화살표 없음.</summary>
        Step TapStep(string message, Func<Transform> target) => new()
        {
            Message = message,
            Begin = () => ContractPopup.Instance.SetTutorialTab(null),
            Target = target,
            Done = () => tapped,
        };

        /// <summary>저금통 발판에 돈이 들어가기 시작하면.</summary>
        Step PaidStep(string message)
        {
            var paid = 0;
            return new()
            {
                Message = message,
                Begin = () => paid = SiteExpansion.Instance.Pad != null ? SiteExpansion.Instance.Pad.Paid : 0,
                Target = Pad,
                Done = () => SiteExpansion.Instance.Pad == null || SiteExpansion.Instance.Pad.Paid > paid,
            };
        }

        /// <summary>그 방 컴퓨터 앞에 서서 연다 (tab = 잠글 탭, null = 그 컴퓨터 기본 탭).</summary>
        Step DeskStep(string message, ContractPopup.Desk desk, ContractPopup.Tab? tab = null) => new()
        {
            Message = message,
            Begin = () => ContractPopup.Instance.SetTutorialTab(tab),
            Target = () => DeskPc(desk),
            Done = () => ContractPopup.Instance.IsOpen && ContractPopup.Instance.OpenedDesk == desk,
        };
    }
}
