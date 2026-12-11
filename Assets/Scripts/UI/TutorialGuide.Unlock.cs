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
            return new List<Unlock>
            {
                new()
                {
                    Id = "E02", // 사무실 (Lv.1, 자세히)
                    Opened = () => CashAtLeast(ModuleCost("Office")),
                    Owned = () => Owns("Office"),
                    Steps = () => new List<Step>
                    {
                        BuyModuleStep("업그레이드하는 곳이에요 — [구역]에서 사무실을 사요", "Office"),
                        PlaceModuleStep("반짝이는 칸에 사무실을 놓고 [적용]", "Office"),
                        DeskStep("여기서 물건을 키워요 — 사무실 컴퓨터 앞에 서세요", ContractPopup.Desk.Office),
                    },
                },
            };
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
