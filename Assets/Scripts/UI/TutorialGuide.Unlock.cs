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

        /// <summary>디버그 [최종 형태]: 지금 레벨 · 장의 열림 안내를 모두 끝낸 것으로 친다.</summary>
        public void SkipGuides()
        {
            foreach (var u in CreateUnlocks())
            {
                var key = u.Key?.Invoke() ?? u.Id;
                if (key != null) doneGuides.Add(key);
            }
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
                if (startStage == int.MaxValue && SiteExpansion.Instance != null)
                {
                    startStage = SiteExpansion.Instance.Stage.CurrentValue; // 세이브를 불러온 뒤
                    startLevel = Level();
                }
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
            ModulePanel.ClearDragHint();
            if (ContractPopup.Instance != null)
            {
                ContractPopup.Instance.SetTutorialTab(null);
                ContractPopup.Instance.SetCloseForMoney(false); // 디버그로 단계 중간에 끊긴 경우
            }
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
                    Owned = () => SiteExpansion.Instance.Pad.Paid > 0, // 이미 넣기 시작함 (옛 세이브)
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
                    Id = "E11", // 넓히기 (레벨 업) — 저금통이 다 차서 장이 오른 직후 (넓히는 연출은 SiteExpansion이 먼저 함)
                    Key = () => SiteExpansion.Instance != null && SiteExpansion.Instance.Stage.CurrentValue >= 2 ? "E11@" + SiteExpansion.Instance.Stage.CurrentValue : null,
                    Opened = () => SiteExpansion.Instance != null && SiteExpansion.Instance.Stage.CurrentValue >= 2, // 1장에서 열리면 키 "E11"로 끝나 2장이 짧게 나옴
                    Owned = () => SiteExpansion.Instance.Stage.CurrentValue <= startStage, // 이번 실행 전에 이미 넓힌 장 (옛 세이브)
                    Steps = () => new List<Step>
                    {
                        TapStep("땅이 넓어졌어요! (화면을 누르세요)", null),
                        NewCellStep("새 칸에 모듈을 놓아요 (화면을 누르세요)"),
                    },
                    Short = () => new List<Step> { NewCellStep("땅이 넓어졌어요! 새 칸에 모듈을 놓아요 (화면을 누르세요)") },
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
                        PlaceModuleStep("사무실을 끌어 놓고 [적용]", "Office"),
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
                        new() { Message = "선반마다 따로 올려요 — 선반 하나를 [올리기]", Done = () => UpgradedShelf() != null, Cost = () => db.Economy.ShelfStageCosts[0] },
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
                        new() { Message = "한 번에 더 많이 들어요 — [힘]을 올려요", Done = BossUpgraded, Cost = () => db.Player.CarrySteps[0].cost },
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
                            PlaceModuleStep("인사 담당실을 끌어 놓고 [적용]", "HrRoom"),
                            DeskStep("후보 3명이 와요 — 인사 담당실 컴퓨터 앞에 서세요", ContractPopup.Desk.Hr, ContractPopup.Tab.Hire),
                            new()
                            {
                                Message = "능력치를 보고 골라요 — 1명을 고용해요",
                                Begin = () => hired = staff.Workers.Count,
                                Done = () => staff.Workers.Count > hired,
                                Cost = CheapestCandidate,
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
                        PlaceModuleStep("휴게실을 끌어 놓고 [적용]", "Rest"),
                        new()
                        {
                            Message = "쉴 곳을 놓아요 — [오브젝트]에서 소파를 사서 휴게실 안에",
                            Begin = () => ContractPopup.Instance.SetTutorialTab(ContractPopup.Tab.Object),
                            Target = () => Placing() ? null : DeskPc(ContractPopup.Desk.Boss),
                            Done = () => !Placing() && PlacedObject.CountPlaced("Sofa") > 0,
                            Cost = () => db.Objects.Get("Sofa").price,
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
                        new() { Message = "[설비]에서 휴게 물건 하나를 올려요", Done = () => Find<Staff.RestSeat>(s => s.Stage >= 2) != null, Cost = () => db.Economy.RestStageCosts[0] },
                    },
                },

                // ── Lv.2 (M48-3) — 엑셀의 '스캔'은 지금 '분류'(M45) ──
                new()
                {
                    Id = "E12", // 옮기기 (짧게)
                    Opened = () => Level() >= 2 && (doneGuides.Contains("E11@2") || startStage >= 2),
                    Owned = () => startStage >= 2, // 이번 실행 전에 Lv.2가 됨 (옛 세이브)
                    Steps = () => new List<Step>
                    {
                        DeskStep("놓인 것을 옮길 수 있어요 — 사장실 컴퓨터 앞에 서세요", ContractPopup.Desk.Boss, ContractPopup.Tab.Module),
                        new()
                        {
                            Message = "옮기는 건 무료예요 — 끌어서 옮기고 [적용] (안 옮기려면 닫기)",
                            Begin = () => ContractPopup.Instance.SetTutorialTab(null),
                            Done = () => !ContractPopup.Instance.IsOpen && !Placing(),
                        },
                    },
                },
                new()
                {
                    Id = "E13", // 새 지역 초록 (자세히)
                    Opened = () => Level() >= Region(1).UnlockLevel && doneGuides.Contains("E12"),
                    Owned = () => RegionReady(1),
                    Steps = () => new List<Step>
                    {
                        TapStep($"새 지역 '{Region(1).DisplayName}'{Josa(Region(1).DisplayName, "이", "가")} 열렸어요 (화면을 누르세요)", null),
                        TapStep("이제 색이 섞여 와요 (화면을 누르세요)", () => StorageOf(Logistics.StorageKind.Pallet, _ => true)),
                        TapStep("색을 나누려면 분류가 필요해요 (화면을 누르세요)", () => DeskPc(ContractPopup.Desk.Boss)),
                    },
                },
                new()
                {
                    Id = "E14", // 분류 (옛 스캔, 자세히)
                    Opened = () => doneGuides.Contains("E13") && CashAtLeast(ModuleCost("Scan")),
                    Owned = () => Owns("Scan"),
                    Steps = () => new List<Step>
                    {
                        BuyModuleStep("색을 나눠 주는 곳이에요 — [구역]에서 분류 구역을 사요", "Scan"),
                        PlaceModuleStep("분류 구역을 끌어 놓고 [적용]", "Scan"),
                        new()
                        {
                            Message = "하차 상자를 분류 대기 칸에 놓아요",
                            Begin = () => ContractPopup.Instance.SetTutorialTab(null),
                            Target = () => StorageOf(Logistics.StorageKind.Scan, _ => true),
                            Done = () => StorageOf(Logistics.StorageKind.Scan, s => s.Stored > 0) != null || SortedAny() != null,
                        },
                        new()
                        {
                            Message = "분류 자리에 서 있으면 1개씩 분류돼요",
                            Target = () => StorageOf(Logistics.StorageKind.Scan, _ => true),
                            Done = () => SortedAny() != null,
                        },
                        TapStep("색마다 나뉘어 모여요 (화면을 누르세요)", SortedAny),
                    },
                },
                new()
                {
                    Id = "E15", // 초록 상차 · 초록 선반 (자세히) — 끝나야 초록 상자가 섞여 온다 (SharedStorage.PickInboundItem)
                    Opened = () => Built("Scan") && CashAtLeast(ModuleCost(OutboundId(1)) + ShelfPrice(1)),
                    Owned = () => RegionReady(1),
                    Steps = () => new List<Step>
                    {
                        BuyModuleStep($"{Region(1).DisplayName} 트럭이 오는 곳 — [구역]에서 상차 {Region(1).DisplayName}{Josa(Region(1).DisplayName, "을", "를")} 사요", OutboundId(1)),
                        PlaceModuleStep($"상차 {Region(1).DisplayName}{Josa(Region(1).DisplayName, "을", "를")} 끌어 놓고 [적용]", OutboundId(1)),
                        ShelfStep($"{Region(1).DisplayName} 선반을 놓아요 — [오브젝트]에서 사서 보관 안에", 1),
                        new()
                        {
                            Message = "같은 색만 같이 들어요 — 색 칸의 상자를 그 색 선반에",
                            Begin = () => ContractPopup.Instance.SetTutorialTab(null),
                            Target = () => Find<Logistics.Shelf>(s => s.Item == Region(1).Items[0]),
                            Done = () => Find<Logistics.Shelf>(s => s.Item == Region(1).Items[0] && s.Count.CurrentValue > 0) != null,
                        },
                    },
                },
                new()
                {
                    Id = "E16", // 컨베이어 벨트 (짧게)
                    Opened = () => Built("Scan") && Level() >= db.Logistics.BeltUnlockLevel && CashAtLeast(BeltPrice),
                    Owned = () => Logistics.ConveyorBelt.All.Count > 0,
                    Steps = () => new List<Step>
                    {
                        DeskStep("상자를 나르는 벨트예요 — 사장실 컴퓨터 앞에 서세요", ContractPopup.Desk.Boss, ContractPopup.Tab.Belt),
                        new()
                        {
                            Message = "하차에서 분류 대기 칸까지 이어요",
                            Target = () => Placing() ? null : DeskPc(ContractPopup.Desk.Boss),
                            Done = () => Logistics.ConveyorBelt.All.Count > 0 && !Placing(),
                            Cost = () => BeltPrice,
                        },
                        new()
                        {
                            Message = "올리면 저절로 가요 — 벨트 시작점에 상자를 올려요",
                            Begin = () => ContractPopup.Instance.SetTutorialTab(null),
                            Target = () => Logistics.ConveyorBelt.All.Count > 0 ? Logistics.ConveyorBelt.All[0].transform : null,
                            Done = () => Logistics.ConveyorBelt.CountOnBelts(_ => true, _ => true) > 0,
                        },
                    },
                },
                new()
                {
                    Id = "E17", // 상차 트럭 강화 2단계 (자세히) — 3 · 4단계는 E22 알림. 2026-12-12: 색마다 따로 → 첫 색(빨강) 기준
                    Opened = () => GameManager.Instance.Upgrades.TruckCount(0) > 0 && GameManager.Instance.Upgrades.TruckStage(0) == 1 && Level() >= db.Player.TruckSteps[1].unlockLevel && CashAtLeast(db.Player.TruckSteps[1].cost),
                    Owned = () => GameManager.Instance.Upgrades.TruckStage(0) >= 2,
                    Steps = () => new List<Step>
                    {
                        DeskStep("트럭을 키울 수 있어요 — 사무실 컴퓨터 앞에 서세요", ContractPopup.Desk.Office, ContractPopup.Tab.Truck),
                        new() { Message = "트럭은 색마다 따로 올려요 — 빨강 [강화]", Done = () => GameManager.Instance.Upgrades.TruckStage(0) >= 2, Cost = () => db.Player.TruckSteps[1].cost },
                        TapStep("더 많이 싣고 더 빨리 와요 (화면을 누르세요)", () => Find<Logistics.OutboundBay>(_ => true)),
                    },
                },
                new()
                {
                    Id = "E18", // 꾸미기 (짧게, 안 사도 됨) — Lv.2 안내가 다 끝난 뒤
                    Opened = () => Level() >= 2 && AllDone("E12", "E13", "E14", "E15", "E16", "E17") && CashAtLeast(CheapestDecor()),
                    Owned = () => DecorPlaced(),
                    Steps = () => new List<Step>
                    {
                        DeskStep("센터를 꾸며 봐요 — 사장실 컴퓨터 앞에 서세요", ContractPopup.Desk.Boss, ContractPopup.Tab.Object),
                        new()
                        {
                            Message = "보기만 하는 물건이에요 — 놓거나 닫아요",
                            Begin = () => ContractPopup.Instance.SetTutorialTab(null),
                            Done = () => !ContractPopup.Instance.IsOpen && !Placing(),
                        },
                    },
                },
                NewRegion(2),
                NewRegion(3),
                MoreInbound("In2"),
                MoreInbound("In3"),
                new()
                {
                    Id = "E21", // 지게차 구역 · 지게차 (자세히)
                    Opened = () => Level() >= UnlockOf(SiteExpansion.ForkliftZoneId) && CashAtLeast(ModuleCost(SiteExpansion.ForkliftZoneId) + SiteExpansion.Instance.ForkliftCost),
                    Owned = () => SiteExpansion.Instance.Forklifts > 0,
                    Steps = () => new List<Step>
                    {
                        BuyModuleStep("지게차가 서는 곳이에요 — [구역]에서 지게차 구역을 사요", SiteExpansion.ForkliftZoneId),
                        PlaceModuleStep("지게차 구역을 끌어 놓고 [적용]", SiteExpansion.ForkliftZoneId),
                        new()
                        {
                            Message = "지게차를 사요 — 사장실 [구역]",
                            Begin = () => ContractPopup.Instance.SetTutorialTab(ContractPopup.Tab.Zone),
                            Target = () => Placing() ? null : DeskPc(ContractPopup.Desk.Boss),
                            Done = () => SiteExpansion.Instance.Forklifts > 0,
                            Cost = () => SiteExpansion.Instance.ForkliftCost,
                        },
                        DeskStep("지게차는 알바만 몰아요 — 인사 담당실 컴퓨터 앞에 서세요", ContractPopup.Desk.Hr, ContractPopup.Tab.Roster),
                        new()
                        {
                            Message = "[명부]에서 알바를 지게차 칸으로 끌어요 (알바가 없으면 [고용]부터)",
                            Begin = () => ContractPopup.Instance.SetTutorialTab(null), // 알바 0명이면 고용 탭으로 갈 수 있게
                            Done = ForkliftAssigned,
                        },
                        TapStep("같은 색을 한꺼번에 옮겨요 (화면을 누르세요)", () => Find<Staff.ForkliftYard>(_ => true)),
                    },
                },
                new()
                {
                    Id = "E22", // 최대 개수 · 단계만 늘어난 것 (짧게) — 목록 맨 끝 = 그 레벨 안내가 다 끝난 뒤
                    Key = () => "E22@" + Level(),
                    Opened = () => Level() >= 2 && Gains(Level()) != null,
                    Owned = () => Level() <= startLevel,
                    Steps = () => new List<Step> { TapStep($"더 놓을 수 있는 게 생겼어요 — {Gains(Level())} (화면을 누르세요)", () => DeskPc(ContractPopup.Desk.Boss)) },
                },
            };
        }

        /// <summary>E19 새 지역 (파랑 · 보라, 짧게) — 그 색 상차 + 그 색 선반. 두 번째 지역부터 알림 없이.</summary>
        Unlock NewRegion(int i) => new()
        {
            Id = "E19",
            Key = () => "E19@" + i,
            Opened = () => Level() >= Region(i).UnlockLevel && CashAtLeast(ModuleCost(OutboundId(i)) + ShelfPrice(i)),
            Owned = () => RegionReady(i),
            Steps = () => new List<Step>
            {
                TapStep($"새 지역 '{Region(i).DisplayName}'{Josa(Region(i).DisplayName, "이", "가")} 열렸어요 (화면을 누르세요)", null),
                BuyModuleStep($"[구역]에서 상차 {Region(i).DisplayName}{Josa(Region(i).DisplayName, "을", "를")} 사요", OutboundId(i)),
                PlaceModuleStep($"상차 {Region(i).DisplayName}{Josa(Region(i).DisplayName, "을", "를")} 끌어 놓고 [적용]", OutboundId(i)),
                ShelfStep($"{Region(i).DisplayName} 선반도 놓아요 — [오브젝트]에서 사서 보관 안에", i),
            },
            Short = () => new List<Step>
            {
                BuyModuleStep($"새 지역 '{Region(i).DisplayName}' — [구역]에서 상차 {Region(i).DisplayName}{Josa(Region(i).DisplayName, "을", "를")} 사요", OutboundId(i)),
                PlaceModuleStep($"상차 {Region(i).DisplayName}{Josa(Region(i).DisplayName, "을", "를")} 끌어 놓고 [적용]", OutboundId(i)),
                ShelfStep($"{Region(i).DisplayName} 선반도 놓아요 — [오브젝트]에서 사서 보관 안에", i),
            },
        };

        /// <summary>E20 하차 하나 더 (짧게, 하차 트럭은 사지 않음).</summary>
        Unlock MoreInbound(string id) => new()
        {
            Id = "E20",
            Key = () => "E20@" + id,
            Opened = () => Level() >= UnlockOf(id) && CashAtLeast(ModuleCost(id)),
            Owned = () => Owns(id) || Built(id),
            Steps = () => new List<Step>
            {
                BuyModuleStep("하차를 하나 더 — [구역]에서 하차를 사요", id),
                PlaceModuleStep("하차를 끌어 놓고 [적용]", id),
                TapStep("트럭 줄이 하나 더 생겨요 (화면을 누르세요)", () => Find<SiteModule>(m => m.name == "Module_" + id)),
            },
            Short = () => new List<Step>
            {
                BuyModuleStep("하차를 하나 더 — [구역]에서 하차를 사요", id),
                PlaceModuleStep("하차를 끌어 놓고 [적용]", id),
            },
        };

        /// <summary>받침 있으면 a(을 · 이), 없으면 b(를 · 가) — 지역 이름(초록 · 파랑 · 보라)이 바뀌어도 맞게.</summary>
        static string Josa(string word, string a, string b)
        {
            var c = string.IsNullOrEmpty(word) ? ' ' : word[^1];
            return c >= '가' && c <= '힣' && (c - 0xAC00) % 28 != 0 ? a : b;
        }

        static int UnlockOf(string id) => GameManager.Instance.Database.Site.TryGetPlacement(id, out var p) ? p.unlockLevel : int.MaxValue;

        static bool ForkliftAssigned()
        {
            foreach (var w in Staff.StaffService.Instance.Workers)
            {
                if (w != null && w.Role == Data.StaffRole.Forklift) return true;
            }
            return false;
        }

        /// <summary>
        /// E22 말풍선: 그 레벨에서 최대 개수 · 단계만 늘어난 것 (예 `보관 +2 · 휴게실 +1 · 선반 +2 · 상차 트럭 3단계`). 없으면 null.
        /// 따로 안내가 있는 것(상차 · 하차 · 지게차 구역 · 분류, 트럭 2단계)은 뺀다.
        /// </summary>
        static string Gains(int level)
        {
            var db = GameManager.Instance.Database;
            var parts = new List<string>();
            int store = 0, rest = 0;
            foreach (var m in db.Site.Modules)
            {
                if (m.unlockLevel != level) continue;
                if (m.id.StartsWith("Store")) store++;
                else if (m.id.StartsWith("Rest")) rest++;
            }
            if (store > 0) parts.Add($"보관 +{store}");
            if (rest > 0) parts.Add($"휴게실 +{rest}");
            var groups = new HashSet<string>();
            foreach (var o in db.Objects.Objects)
            {
                if (o.maxPerLevel == null || o.maxPerLevel.Length < level || level < 2) continue;
                var more = o.maxPerLevel[level - 1] - o.maxPerLevel[level - 2];
                if (more <= 0 || (!string.IsNullOrEmpty(o.limitGroup) && !groups.Add(o.limitGroup))) continue;
                parts.Add($"{(o.limitGroup == "Shelf" ? "선반" : o.displayName)} +{more}"); // 선반 4색은 합계 하나 (M46-10)
            }
            var steps = db.Player.TruckSteps;
            for (var k = 2; k < steps.Length; k++)
            {
                if (steps[k].unlockLevel == level) parts.Add($"상차 트럭 {k + 1}단계");
            }
            return parts.Count > 0 ? string.Join(" · ", parts) : null;
        }

        int startStage = int.MaxValue; // 열림 안내를 시작할 때의 장 (그 전 넓히기는 해 본 것)
        int startLevel = int.MaxValue; // 열림 안내를 시작할 때의 레벨 (그 전 E22 알림은 해 본 것)

        const int BeltPrice = 200; // 레벨디자인 `가격` 컨베이어 벨트 ₩200 — 실제는 1m 단가(`beltCostPerMeter`)라 대략 `임시`

        static int Level() => GameManager.Instance.Level.Level.CurrentValue;

        static Data.CompanyDefinition Region(int index) => GameManager.Instance.Database.Companies[index];

        static string OutboundId(int index) => "Out" + (index + 1); // 상차 칸 = 지역 1색 (M48-0)

        static int ShelfPrice(int index)
        {
            foreach (var o in GameManager.Instance.Database.Objects.Objects)
            {
                if (o.company == Region(index)) return o.price;
            }
            return 0;
        }

        /// <summary>그 지역이 다 갖춰졌나 = 그 색 상차 칸 + 그 색 선반 (옛 세이브 건너뛰기).</summary>
        static bool RegionReady(int index) => Built(OutboundId(index)) && Find<Logistics.Shelf>(s => s.Item == Region(index).Items[0]) != null;

        static bool AllDone(params string[] ids)
        {
            foreach (var id in ids)
            {
                if (!doneGuides.Contains(id)) return false;
            }
            return true;
        }

        /// <summary>지금 후보 중 가장 싼 고용금 (후보가 없으면 0 — 닫기를 풀지 않음).</summary>
        static int CheapestCandidate()
        {
            var staff = Staff.StaffService.Instance;
            if (staff == null || staff.Candidates.Count == 0) return 0;
            var min = int.MaxValue;
            foreach (var c in staff.Candidates) min = Mathf.Min(min, staff.GetHireCost(c));
            return min;
        }

        static int CheapestDecor()
        {
            var min = int.MaxValue;
            foreach (var o in GameManager.Instance.Database.Objects.Objects)
            {
                if (o.kind == Data.ObjectKind.Decor && o.unlockLevel <= Level()) min = Mathf.Min(min, o.price);
            }
            return min;
        }

        static bool DecorPlaced()
        {
            foreach (var placed in PlacedObject.All)
            {
                var def = GameManager.Instance.Database.Objects.Get(placed.Id);
                if (def != null && def.kind == Data.ObjectKind.Decor) return true;
            }
            return false;
        }

        static Transform StorageOf(Logistics.StorageKind kind, Predicate<Logistics.SharedStorage> match)
        {
            foreach (var s in Logistics.SharedStorage.All)
            {
                if (s.Kind == kind && match(s)) return s.transform;
            }
            return null;
        }

        static Transform SortedAny() => StorageOf(Logistics.StorageKind.Sorted, s => s.Stored > 0);

        /// <summary>그 지역 선반을 사서 놓는다 (사장실 [오브젝트]).</summary>
        Step ShelfStep(string message, int region) => new()
        {
            Message = message,
            Begin = () => ContractPopup.Instance.SetTutorialTab(ContractPopup.Tab.Object),
            Target = () => Placing() ? null : DeskPc(ContractPopup.Desk.Boss),
            Done = () => !Placing() && Find<Logistics.Shelf>(s => s.Item == Region(region).Items[0]) != null,
            Cost = () => ShelfPrice(region),
        };

        /// <summary>새로 열린 빈 칸을 반짝이고 누르면 끝.</summary>
        Step NewCellStep(string message) => new()
        {
            Message = message,
            Begin = () =>
            {
                ContractPopup.Instance.SetTutorialTab(null);
                var boss = SiteGrid.Instance.IsUnlocked(BossId) ? SiteGrid.Instance.WorldToCell(DeskPc(ContractPopup.Desk.Boss)?.position ?? Vector3.zero) : Vector2Int.zero;
                if (SiteGrid.Instance.TryFindEmptyCell(boss, out var cell)) ShowGlow(cell);
            },
            Target = () => glow != null ? glow.transform : null,
            Done = () =>
            {
                if (!tapped) return false;
                ShowGlow(null);
                return true;
            },
        };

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
            Cost = () => ModuleCost(id),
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
                if (!SiteGrid.Instance.TryFindEmptyCell(preferred, out var cell)) return;
                ShowGlow(cell);
                ModulePanel.SetDragHint(id, cell);
            },
            Target = () => Placing() ? null : DeskPc(ContractPopup.Desk.Boss),
            Done = () =>
            {
                if (!Built(id) && !ModulePanel.IsPendingPlace(id)) return false; // [적용]으로 저장만 해도 (창을 닫으면 지어짐)
                ShowGlow(null);
                ModulePanel.ClearDragHint();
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
