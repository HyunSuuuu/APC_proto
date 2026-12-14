using System.Collections;
using System.Collections.Generic;
using APC.Core;
using APC.Data;
using APC.Site;
using UnityEngine;
using UnityEngine.InputSystem;

namespace APC.Debugging
{
    /// <summary>
    /// 테스트용 메뉴 (GDD 14.5). 에디터 · Development 빌드, 그리고 `releaseBuild`가 켜져 있으면 일반 빌드에서도 동작한다 (2026-11-20).
    /// 왼쪽 아래 작은 톱니 버튼을 누르면 버튼 두 개가 펼쳐진다 (2026-12-14). 둘로 나눠 연다 (2026-11-29): [CHEAT] = 게임 진행을 바꾸는 것(돈 · 레벨 · 무료 알바 · 해금 · 파트 종료 · 오프라인 지급),
    /// [DEBUG](F1) = 진행은 그대로인 확인 · 측정 도구(배속 · 일시정지 · 튜토리얼 · 시작 건너뛰기 · 제자리 복귀 · 성능 토글 · 알바 목록). 한 번에 하나만 열린다.
    /// 마일스톤마다 항목을 추가한다.
    /// </summary>
    public sealed class DebugMenu : MonoBehaviour
    {
        const float ReferenceHeight = 1080f;
        const float PanelWidth = 460f;
        static readonly float[] Speeds = { 1f, 2f, 4f };
        static readonly int[] CashAmounts = { 100, 1000, 10000 };

        [SerializeField] bool openOnStart;
        [SerializeField] Key toggleKey = Key.F1;
        [SerializeField, Tooltip("일반(Release) 빌드에서도 보인다 — 출시 전에 끈다")] bool releaseBuild = true;

        static DebugMenu active;
        static Rect toggleScreenRect;
        static Rect cheatToggleScreenRect;
        static Rect panelScreenRect;

        enum Tab { None, Cheat, Debug }

        Tab tab;
        bool expanded; // 톱니 버튼으로 [DEBUG] [CHEAT]를 펼쳤다
        Vector2 scroll;
        Texture2D gearIcon;
        GUIStyle labelStyle;
        GUIStyle buttonStyle;
        GUIStyle headerStyle;

        /// <summary>
        /// 화면 좌표(Input System 기준, 왼쪽 아래 원점)가 디버그 메뉴 위인가.
        /// IMGUI는 EventSystem 레이캐스트에 잡히지 않으므로 조이스틱이 따로 확인한다.
        /// </summary>
        public static bool ContainsScreenPoint(Vector2 screenPosition)
        {
            if (active == null) return false;
            return toggleScreenRect.Contains(screenPosition) || cheatToggleScreenRect.Contains(screenPosition) || (active.tab != Tab.None && panelScreenRect.Contains(screenPosition));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            active = null;
            StaffRules.ForceCostume = false;
        }

        void Awake()
        {
            if (!Debug.isDebugBuild && !releaseBuild)
            {
                Destroy(this);
                return;
            }
            active = this;
            tab = openOnStart ? Tab.Debug : Tab.None;
            expanded = openOnStart;
        }

        /// <summary>톱니 그림 (그림 파일 없이 코드로 한 번 그린다).</summary>
        Texture2D GearIcon
        {
            get
            {
                if (gearIcon != null) return gearIcon;
                const int size = 64;
                gearIcon = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
                var pixels = new Color32[size * size];
                for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var dx = x - size * 0.5f + 0.5f;
                    var dy = y - size * 0.5f + 0.5f;
                    var r = Mathf.Sqrt(dx * dx + dy * dy) / (size * 0.5f);
                    var tooth = Mathf.Cos(Mathf.Atan2(dy, dx) * 8f) > 0.3f; // 이 8개
                    var outer = tooth ? 0.95f : 0.72f;
                    var on = r <= outer && r >= 0.3f;
                    pixels[y * size + x] = on ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                }
                gearIcon.SetPixels32(pixels);
                gearIcon.Apply();
                return gearIcon;
            }
        }

        void OnDestroy()
        {
            if (active == this) active = null;
            if (gearIcon != null) Destroy(gearIcon);
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard[toggleKey].wasPressedThisFrame)
            {
                expanded = true;
                Toggle(Tab.Debug);
            }
        }

        void OnGUI()
        {
            EnsureStyles();
            var scale = Screen.height / ReferenceHeight;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            // 왼쪽 아래 구석에 작은 톱니 그림 버튼 하나 — 누르면 오른쪽에 [DEBUG] [CHEAT]가 펼쳐진다 (2026-12-14 사용자: 큰 버튼 둘이 보관함을 가림)
            var iconRect = new Rect(8f, ReferenceHeight - 60f, 52f, 52f);
            var toggleRect = new Rect(68f, ReferenceHeight - 60f, 128f, 52f);
            var cheatRect = new Rect(204f, ReferenceHeight - 60f, 128f, 52f);
            if (Event.current.type == EventType.Repaint)
            {
                toggleScreenRect = ToScreenRect(iconRect, scale);
                cheatToggleScreenRect = expanded ? ToScreenRect(new Rect(toggleRect.x, toggleRect.y, cheatRect.xMax - toggleRect.x, toggleRect.height), scale) : default;
            }
            if (GUI.Button(iconRect, GearIcon, buttonStyle))
            {
                expanded = !expanded;
                if (!expanded) tab = Tab.None;
            }
            if (!expanded) return;
            if (GUI.Button(toggleRect, tab == Tab.Debug ? "CLOSE" : "DEBUG", buttonStyle)) Toggle(Tab.Debug);
            if (GUI.Button(cheatRect, tab == Tab.Cheat ? "CLOSE" : "CHEAT", buttonStyle)) Toggle(Tab.Cheat);
            if (tab == Tab.None) return;

            var area = new Rect(12f, 130f, PanelWidth, ReferenceHeight - 202f); // 아래 버튼 줄 위에서 끝남
            // 아래가 잘리므로 드래그(마우스 · 터치) · 휠로 스크롤. 버튼 위에서 끌어도 스크롤된다
            var e = Event.current;
            if (e.type == EventType.MouseDrag && area.Contains(e.mousePosition))
            {
                scroll.y -= e.delta.y;
                e.Use();
            }
            GUILayout.BeginArea(area);
            scroll = GUILayout.BeginScrollView(scroll);
            GUILayout.BeginVertical(GUI.skin.box);
            var gm = GameManager.Instance;
            if (gm == null) GUILayout.Label("GameManager not found", labelStyle);
            else
            {
                DrawStatus(gm);
                if (tab == Tab.Cheat) DrawCheats(gm);
                else DrawDebug(gm);
            }
            GUILayout.EndVertical();
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            if (e.type == EventType.Repaint) panelScreenRect = ToScreenRect(area, scale); // 스크롤 영역 전체를 조이스틱에서 막는다
        }

        /// <summary>IMGUI 좌표(왼쪽 위 원점, 기준 해상도) → 화면 좌표(왼쪽 아래 원점, px)</summary>
        static Rect ToScreenRect(Rect guiRect, float scale)
            => new(guiRect.x * scale, Screen.height - guiRect.yMax * scale, guiRect.width * scale, guiRect.height * scale);

        void Toggle(Tab target)
        {
            tab = tab == target ? Tab.None : target;
            scroll = Vector2.zero;
        }

        void DrawStatus(GameManager gm)
        {
            var level = gm.Level;
            GUILayout.Label(tab == Tab.Cheat ? "CHEAT" : "DEBUG", headerStyle);
            GUILayout.Label($"State  {gm.State.CurrentValue}   timeScale {Time.timeScale:0.##}", labelStyle);
            GUILayout.Label($"Lv.{level.Level.CurrentValue}   번 돈 {level.TotalXp:N0}/{level.NextLevelXp:N0}", labelStyle);
            GUILayout.Label($"Cash  {gm.Wallet.Cash.CurrentValue:N0}   Piggy  {gm.Wallet.Piggy.CurrentValue:N0}", labelStyle);
        }

        /// <summary>치트: 게임 진행(돈 · 레벨 · 알바 · 해금 · 파트 · 오프라인 지급)을 바꾼다.</summary>
        void DrawCheats(GameManager gm)
        {
            var level = gm.Level;
            Header("Cash");
            GUILayout.BeginHorizontal();
            foreach (var amount in CashAmounts)
            {
                if (GUILayout.Button($"+{amount:N0}", buttonStyle)) gm.Wallet.Add(amount);
            }
            GUILayout.EndHorizontal();
            DrawCashZones();

            Header("Level");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Level Up", buttonStyle)) level.LevelUpNow();
            if (GUILayout.Button("Earned +100", buttonStyle)) level.AddXp(100); // 누적 번 돈만 (지갑은 그대로)
            if (GUILayout.Button("Lv.5", buttonStyle)) // 목표 레벨 · 모든 보관 구역 건설 타일 (GDD 10.3)
            {
                var table = GameManager.Instance.Database.Site.TableStageCount; // 공식 장(최대 300 × 300)까지 가지 않게 표 마지막 장까지 (2026-12-14)
                while (!level.IsMax && (table == 0 || level.Level.CurrentValue < table)) level.LevelUpNow();
            }
            GUILayout.EndHorizontal();
            if (GUILayout.Button(APC.Logistics.InboundQueue.ForceGoldenNext ? "[Golden next]" : "Golden truck", buttonStyle)) APC.Logistics.InboundQueue.ForceGoldenNext = true; // 다음 도착 = 황금 트럭 (GDD 6.4)

            DrawOverflowCheats();
            DrawPart();
            DrawOfflineCheats();
            DrawStaffCheats();
            DrawUnlock(gm);
            Header("Final");
            if (GUILayout.Button("Final form (all max)", buttonStyle)) StartCoroutine(FinalForm(gm));
        }

        /// <summary>넘침 · 수리 (2026-12-10): 플레이어에게 가장 가까운 팔레트 · 선반을 채우거나(경고 → 5초 뒤) 바로 무너뜨림, 고장 전부 고침.</summary>
        void DrawOverflowCheats()
        {
            Header($"Overflow (broken {APC.Logistics.StorageRepair.AllBroken.Count})");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Pallet fill", buttonStyle)) APC.Logistics.StorageOverflow.DebugNearest(false)?.DebugOverfill(false);
            if (GUILayout.Button("Pallet topple", buttonStyle)) APC.Logistics.StorageOverflow.DebugNearest(false)?.DebugOverfill(true);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Shelf fill", buttonStyle)) APC.Logistics.StorageOverflow.DebugNearest(true)?.DebugOverfill(false);
            if (GUILayout.Button("Shelf burst", buttonStyle)) APC.Logistics.StorageOverflow.DebugNearest(true)?.DebugOverfill(true);
            GUILayout.EndHorizontal();
            if (GUILayout.Button("Fix all broken", buttonStyle)) APC.Logistics.StorageRepair.DebugFixAll();
        }

        /// <summary>디버그: 진행은 그대로 두는 확인 · 측정 도구.</summary>
        void DrawDebug(GameManager gm)
        {
            Header("Speed");
            GUILayout.BeginHorizontal();
            foreach (var speed in Speeds)
            {
                var selected = Mathf.Approximately(gm.GameSpeed.CurrentValue, speed);
                if (GUILayout.Button(selected ? $"[x{speed:0}]" : $"x{speed:0}", buttonStyle)) gm.SetGameSpeed(speed);
            }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal(); // 목표 프레임 — 다음 실행에도 유지 (M41-1, GDD 14.5)
            foreach (var fps in FrameLimit.Options)
                if (GUILayout.Button(Application.targetFrameRate == fps ? $"[{fps}fps]" : $"{fps}fps", buttonStyle)) FrameLimit.Set(fps);
            GUILayout.EndHorizontal();
            if (GUILayout.Button(gm.IsPaused ? "Resume" : "Pause", buttonStyle)) gm.SetPaused(!gm.IsPaused);
            var save = GameSave.Instance; // 게임 세이브 (M31-9)
            if (save != null)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Save now", buttonStyle)) save.Save();
                if (GUILayout.Button("세이브 지우고 다시 시작", buttonStyle)) save.DeleteAndRestart();
                GUILayout.EndHorizontal();
                if (GUILayout.Button("튜토리얼 다시 (세이브 지움)", buttonStyle)) // M51-4: 첫 튜토리얼은 꺼져 있음
                {
                    APC.UI.TutorialGuide.ReplayFirst = true;
                    save.DeleteAndRestart();
                }
            }
            var tutorial = APC.UI.TutorialGuide.Instance; // 튜토리얼 (GDD 13)
            if (tutorial != null && tutorial.Running)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button($"Tutorial {tutorial.StepIndex + 1} → next", buttonStyle)) tutorial.SkipStep();
                if (GUILayout.Button("Tutorial off", buttonStyle)) tutorial.Stop();
                GUILayout.EndHorizontal();
            }

            DrawOffline();
            DrawStaff();
            DrawRestTrash();
            DrawSite();
        }

        /// <summary>휴게실 쓰레기 (M49, 2026-12-11): 모든 휴게실 바닥 쓰레기를 30(노랑) · 50(빨강)개까지 채움 — 확률 무시.</summary>
        void DrawRestTrash()
        {
            var areas = APC.Staff.RestArea.Open;
            if (areas.Count == 0) return;
            Header($"Rest trash ({areas[0].TrashCount}/{areas[0].TrashCapacity})");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button($"Fill {areas[0].TrashYellowAt}", buttonStyle)) foreach (var area in areas) area.DebugFillTrash(area.TrashYellowAt);
            if (GUILayout.Button($"Fill {areas[0].TrashCapacity}", buttonStyle)) foreach (var area in areas) area.DebugFillTrash(area.TrashCapacity);
            GUILayout.EndHorizontal();
        }

        static readonly int[] OfflineMinutes = { 10, 60, 360 };

        /// <summary>오프라인 수익 (GDD 9.7, 디버그): 다음 종료에 쓸 모드 · 1 · 2번 비교(로그만) · 서버 시간 · 종료 저장.</summary>
        void DrawOffline()
        {
            var offline = APC.Offline.OfflineRewardService.Instance;
            if (offline == null) return;
            Header("Offline");
            GUILayout.Label($"Mode {(int)offline.Mode + 1}.{offline.Mode}   ServerTime {(offline.HasServerTime ? "ok" : "none")}   Saved {(offline.HasPendingSnapshot ? "yes" : "no")}", labelStyle);
            GUILayout.Label(offline.Status, labelStyle);
            if (offline.LastResult is { } last) GUILayout.Label(last.ToString(), labelStyle);
            GUILayout.BeginHorizontal();
            foreach (APC.Offline.OfflineMode m in System.Enum.GetValues(typeof(APC.Offline.OfflineMode)))
            {
                var label = $"{(int)m + 1}.{m}";
                if (GUILayout.Button(offline.Mode == m ? $"[{label}]" : label, buttonStyle)) offline.Mode = m;
            }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Compare 1h", buttonStyle)) _ = offline.DebugCompareAsync(60);
            if (GUILayout.Button("Fetch server time", buttonStyle)) _ = offline.RefreshServerTimeAsync();
            GUILayout.EndHorizontal();
            if (GUILayout.Button("Save exit", buttonStyle)) offline.SaveSnapshot();
        }

        /// <summary>오프라인 수익 지급 (치트): N분 경과 시뮬 · 받기.</summary>
        void DrawOfflineCheats()
        {
            var offline = APC.Offline.OfflineRewardService.Instance;
            if (offline == null) return;
            Header("Offline");
            GUILayout.BeginHorizontal();
            foreach (var minutes in OfflineMinutes)
            {
                if (GUILayout.Button($"+{FormatMinutes(minutes)}", buttonStyle)) offline.DebugSimulate(minutes);
            }
            if (GUILayout.Button("Claim", buttonStyle)) _ = offline.ClaimAsync();
            GUILayout.EndHorizontal();
        }

        static string FormatMinutes(int minutes) => minutes >= 60 ? $"{minutes / 60}h" : $"{minutes}m";

        /// <summary>현금 존 테스트:첫 현금 존에 돈 쌓기 / 모든 현금 존의 돈을 플레이어가 줍기 (걸어가지 않고 연출 · 저금통 확인).</summary>
        void DrawCashZones()
        {
            var zones = FindObjectsByType<APC.Logistics.CashZone>(FindObjectsSortMode.None);
            if (zones.Length == 0) return;
            var stored = 0;
            foreach (var zone in zones) stored += zone.StoredCash;

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Zone +200", buttonStyle)) zones[0].AddCash(200);
            GUI.enabled = stored > 0 && APC.Logistics.CashCollector.All.Count > 0;
            if (GUILayout.Button($"Collect {stored:N0}", buttonStyle))
            {
                foreach (var zone in zones) zone.CollectBy(APC.Logistics.CashCollector.All[0]);
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        /// <summary>무료 알바 (치트): 직무 지정 생성 · 100명 섞어 생성. 고용금 · 최대 인원 없음.</summary>
        void DrawStaffCheats()
        {
            var staff = APC.Staff.StaffService.Instance;
            if (staff == null) return;

            Header($"Staff ({staff.Workers.Count})");
            // 1명씩 생성 (패널 폭에 맞춰 한 줄 3개)
            for (var r = 0; r < StressRoles.Length; r++)
            {
                if (r % RowSize == 0) GUILayout.BeginHorizontal();
                if (GUILayout.Button($"+{StressRoles[r]}", buttonStyle)) staff.Spawn(StressRoles[r]);
                if (r % RowSize == RowSize - 1 || r == StressRoles.Length - 1) GUILayout.EndHorizontal();
            }
            // 스트레스 테스트: 고른 직무(여러 개)를 돌아가며 섞어 100명 한 번에 (고용금 · 최대 인원 무시, 2026-11-25)
            GUILayout.Label("Hire 100 mixed — roles:", labelStyle);
            var picked = 0;
            for (var r = 0; r < StressRoles.Length; r++)
            {
                if (r % RowSize == 0) GUILayout.BeginHorizontal();
                if (GUILayout.Button(stressPick[r] ? $"[{StressRoles[r]}]" : StressRoles[r].ToString(), buttonStyle)) stressPick[r] = !stressPick[r];
                if (stressPick[r]) picked++;
                if (r % RowSize == RowSize - 1 || r == StressRoles.Length - 1) GUILayout.EndHorizontal();
            }
            GUI.enabled = picked > 0;
            if (GUILayout.Button($"Hire 100 mixed ({picked} roles)", buttonStyle))
            {
                for (int i = 0, r = 0; i < 100; r = (r + 1) % StressRoles.Length)
                {
                    if (!stressPick[r]) continue;
                    staff.Spawn(StressRoles[r]);
                    i++;
                }
            }
            GUI.enabled = true;
        }

        /// <summary>알바 확인 (디버그): 코스튬 강제 · 판단 간격 A/B · 앞 12명 상태.</summary>
        void DrawStaff()
        {
            var staff = APC.Staff.StaffService.Instance;
            if (staff == null) return;

            Header($"Staff ({staff.Workers.Count})");
            // 켜면 위 생성 · 고용 탭 새 후보가 모두 코스튬 (이미 뽑힌 후보는 [새로고침] 후)
            if (GUILayout.Button(StaffRules.ForceCostume ? "[Costume 100%]" : "Costume 100%", buttonStyle)) StaffRules.ForceCostume = !StaffRules.ForceCostume;
            // 성능 A/B (2026-11-26): 판단 간격 4배 — 실기기에서 알바 비용의 대부분이 일감 찾기임을 확인한 토글 (애니 · 그림자 · 해상도 토글은 효과 없어 지움)
            var slowThink = APC.Staff.StaffWorker.ThinkScale > 1f;
            if (GUILayout.Button(slowThink ? "[Think x4]" : "Think x4", buttonStyle)) APC.Staff.StaffWorker.ThinkScale = slowThink ? 1f : 4f;
            // 100명이면 줄마다 문자열 → OnGUI GC가 측정을 흐린다: 앞 12명만
            const int ListMax = 12;
            for (var i = 0; i < staff.Workers.Count && i < ListMax; i++)
            {
                var worker = staff.Workers[i];
                var stats = worker.Stats;
                GUILayout.Label($"{worker.name}  spd{stats.moveSpeed} cap{stats.carry}  {worker.State}  {worker.Stack.Count.CurrentValue}/{worker.Stack.Capacity.CurrentValue}", labelStyle);
            }
            if (staff.Workers.Count > ListMax) GUILayout.Label($"... +{staff.Workers.Count - ListMax}", labelStyle);
        }

        const int RowSize = 3;
        static readonly StaffRole[] StressRoles = { StaffRole.Unload, StaffRole.Scan, StaffRole.Sort, StaffRole.Pick };
        readonly bool[] stressPick = { true, true, true, true }; // StressRoles와 같은 길이. 하차 · 분류 · 보관 · 상차 (지게차 직무 삭제 M50-1)

        /// <summary>파트 테스트: 일차 · 남은 시간 · 밀린 공과금, 파트 즉시 종료 (새벽이면 영수증).</summary>
        void DrawPart()
        {
            var parts = APC.Economy.PartService.Instance;
            if (parts == null) return;

            Header("Part");
            GUILayout.Label($"Day {parts.Day}  Part {parts.Part.CurrentValue}   {parts.Remaining.CurrentValue:0}s   밀림 {parts.Arrears:N0}{(parts.Bankrupt ? "  파산" : "")}", labelStyle);
            GUI.enabled = parts.IsRunning;
            if (GUILayout.Button("End Part", buttonStyle)) parts.EndPart();
            GUI.enabled = true;
        }

        /// <summary>부지 (디버그): 시작 순서 건너뛰기 · 제자리 복귀.</summary>
        void DrawSite()
        {
            var grid = SiteGrid.Instance;
            if (grid == null) return;
            Header("Site");
            var start = StartSequence.Instance; // 시작 순서 (GDD 9.6)
            if (start != null && start.Running && GUILayout.Button("Skip start", buttonStyle)) start.Skip();
            // 임시: 고저차 모듈 사이 벽에 비비면 칸 밖으로 빠지는 문제(2026-11-19) — 가장 가까운 열린 칸 가운데로
            if (GUILayout.Button("Return to site", buttonStyle)) ReturnToSite(grid);
            if (GUILayout.Button(APC.Visuals.BlobShadow.Hidden ? "[Shadows off]" : "Shadows on", buttonStyle)) APC.Visuals.BlobShadow.SetHidden(!APC.Visuals.BlobShadow.Hidden);
            // 시간대 조명 (DayLighting): 고정 시간대 · 파산 불 꺼짐 확인
            GUILayout.BeginHorizontal();
            string[] times = { "Auto", "AM", "PM", "Night" };
            for (var i = 0; i < times.Length; i++)
                if (GUILayout.Button(APC.Visuals.DayLighting.ForcePart == i ? $"[{times[i]}]" : times[i], buttonStyle)) APC.Visuals.DayLighting.ForcePart = i;
            var parts = APC.Economy.PartService.Instance;
            if (parts != null && GUILayout.Button(parts.Bankrupt ? "[Bankrupt]" : "Bankrupt", buttonStyle)) parts.SetBankrupt(!parts.Bankrupt);
            GUILayout.EndHorizontal();
        }

        /// <summary>모듈 해금 (치트). 해금 레벨이 낮은 잠긴 모듈부터 연다.</summary>
        void DrawUnlock(GameManager gm)
        {
            var grid = SiteGrid.Instance;
            if (grid == null) return;

            string next = null;
            var nextLevel = int.MaxValue;
            foreach (var placement in gm.Database.Site.Modules)
            {
                // 묶인 배치는 대표와 같이 열리므로 따로 고르지 않는다
                if (placement.IsLinked || grid.IsUnlocked(placement.id) || placement.unlockLevel >= nextLevel) continue;
                next = placement.id;
                nextLevel = placement.unlockLevel;
            }

            Header("Unlock");
            var expansion = SiteExpansion.Instance; // 장 확장 (M28-1)
            if (expansion != null)
            {
                GUI.enabled = !expansion.IsMaxStage;
                if (GUILayout.Button(expansion.IsMaxStage ? $"Stage {expansion.Stage.CurrentValue} (max)" : $"Expand → stage {expansion.Stage.CurrentValue + 1}", buttonStyle)) expansion.Expand();
                GUI.enabled = true;
            }
            GUI.enabled = next != null;
            if (GUILayout.Button(next != null ? $"Unlock {next} (Lv.{nextLevel})" : "All unlocked", buttonStyle)) grid.Unlock(next);
            GUI.enabled = true;
        }

        /// <summary>
        /// [최종 형태] (치트, 2026-12-03 · 배치 2026-12-12): 튜토리얼 끝 · 최대 레벨 · 플레이어 업그레이드 최대 → 마지막 장까지 넓히고 구역을 모두 지어 정해진 자리(FinalLayout)로
        /// → 보관마다 그 줄 상차 색 선반 하나, 나머지 기능 오브젝트(휴게)는 절반까지 동선 검사하며 놓기(ObjectPlacer.DebugFill) → 열림 안내 모두 끝낸 것으로 → 지게차 최대 → 알바 파트마다 20명(HireFinalCrew) → 다음 프레임 선반 단계 최대. 돈은 그대로 (지게차 값은 넣고 뺌).
        /// </summary>
        IEnumerator FinalForm(GameManager gm)
        {
            var tutorial = APC.UI.TutorialGuide.Instance;
            if (tutorial != null) tutorial.Stop(); // 아직 안 놓은 사장실도 여기서 생긴다
            var level = gm.Level;
            var table = gm.Database.Site.TableStageCount; // 정해진 자리(FinalLayout)는 표 마지막 장(5 × 5) 기준 — 공식 장까지 넓히지 않음 (2026-12-14)
            while (!level.IsMax && (table == 0 || level.Level.CurrentValue < table)) level.LevelUpNow();
            var player = gm.Database.Player;
            gm.Upgrades.Restore(player.CarrySteps.Length, player.SpeedSteps.Length, player.WorkSteps.Length);
            var colors = gm.Database.Companies.Count; // 상차 트럭: 색마다 최대 대수 · 최대 단계 (2026-12-12)
            var truckCounts = new int[colors];
            var truckStages = new int[colors];
            for (var i = 0; i < colors; i++) { truckCounts[i] = player.TruckBuyCosts.Length; truckStages[i] = player.TruckSteps.Length; }
            gm.Upgrades.RestoreTrucks(truckCounts, truckStages);

            var grid = SiteGrid.Instance;
            var expansion = SiteExpansion.Instance;
            if (grid == null || expansion == null) yield break;
            while (!expansion.IsMaxStage && expansion.Stage.CurrentValue < table) expansion.Expand();
            foreach (var zone in expansion.Catalog)
            {
                if (gm.Database.Site.IsExtraTier(zone.id)) continue; // 최대 개수 추가분(Store10 …)은 정해진 자리(FinalLayout)가 없음
                if (!grid.IsUnlocked(zone.id)) grid.Unlock(zone.id);
            }
            ArrangeFinal(gm, grid);
            if (tutorial != null) tutorial.SkipGuides();

            var placed = 0;
            for (var row = 0; row < FinalLayout.GetLength(0); row++)
            for (var col = 0; col < FinalLayout.GetLength(1); col++)
            {
                if (FinalLayout[row, col].StartsWith("Store")) placed += APC.UI.ObjectPlacer.DebugFill(new[] { FinalShelves[row] }, 1f, grid.ModuleAt(FinalCell(row, col)));
            }
            var definitions = new List<ObjectDefinition>();
            foreach (var definition in gm.Database.Objects.Objects)
            {
                if (definition.kind == ObjectKind.Function && !definition.required) definitions.Add(definition);
            }
            var ids = definitions.ConvertAll(d => d.id);
            placed += APC.UI.ObjectPlacer.DebugFill(ids, 0.5f); // 절반 — 최대 개수는 S20에서 너무 무겁다 (2026-12-03)
            while (expansion.CanBuyForklift)
            {
                gm.Wallet.Add(expansion.ForkliftCost);
                expansion.BuyForklift();
            }
            var staff = APC.Staff.StaffService.Instance;
            if (staff != null) HireFinalCrew(staff, expansion.Forklifts);
            grid.NotifyMoved(); // 벽 · 배경 · 알바 길찾기 다시 (세이브 불러오기와 같음)

            yield return null; // 새 선반은 Start에서 1단계 용량으로 잡힌다
            var maxStage = gm.Database.Economy.ShelfStageCosts.Length + 1;
            var shelves = FindObjectsByType<APC.Logistics.Shelf>(FindObjectsSortMode.None);
            foreach (var shelf in shelves)
            {
                while (shelf.Stage < maxStage) APC.Logistics.Warehouse.Instance.RaiseShelfStage(shelf);
            }
            Debug.Log($"[DebugMenu] 최종 형태: Lv.{level.Level.CurrentValue} · {expansion.Stage.CurrentValue}장 · 오브젝트 {placed}개 놓음 · 선반 {shelves.Length}개 {maxStage}단계 · 지게차 {expansion.Forklifts}대 · 알바 {(staff != null ? staff.Workers.Count : 0)}명 · D 열림 {APC.Logistics.Warehouse.LargeOpen}");
        }

        // [최종 형태] 구역 자리 (5 × 5, 맨 위 = 행 1, M52-4 오른쪽 · 아래로 넓어짐) — 맨 위 줄 = 3 × 1 사무실(고정, 안 옮김) · 휴게실 2, 왼쪽 벽 상차 · 오른쪽 벽 하차 (M46-2) · 가운데 보관과 분류. "" = 빈 공간(가운데 통로)
        static readonly string[,] FinalLayout =
        {
            { "BossRoom", "BossRoom", "BossRoom", "Rest", "Rest2" },
            { "Out1", "Store1", "Scan", "Store2", "In1" },
            { "Out2", "Store3", "", "Store4", "In2" },
            { "Out3", "Store5", "", "Store6", "In3" },
            { "Out4", "Store7", "Store8", "Store9", "ForkliftZone" },
        };
        static readonly string[] FinalShelves = { "", "ShelfBrown", "ShelfGreen", "ShelfBlue", "ShelfPurple" }; // 줄마다 그 줄 상차 색

        static Vector2Int FinalCell(int row, int col) => new(col + 1, row + 1);

        /// <summary>지은 구역을 FinalLayout 자리로 옮긴다 (남는 빈 공간 타일은 "" 칸으로). 벨트는 자리가 어긋나므로 먼저 전액 환불, 플레이어는 사장실 문 앞으로.</summary>
        static void ArrangeFinal(GameManager gm, SiteGrid grid)
        {
            var belts = new List<APC.Logistics.ConveyorBelt>();
            var junctions = new List<APC.Logistics.BeltJunction>();
            APC.Logistics.ConveyorBelt.CollectRemoval(new List<APC.Logistics.ConveyorBelt>(APC.Logistics.ConveyorBelt.All), belts, junctions);
            gm.Wallet.Add(APC.Logistics.ConveyorBelt.Remove(belts, junctions, 1f));

            var modules = new Dictionary<string, SiteModule>();
            var empties = new Queue<SiteModule>();
            foreach (var entry in grid.Entries)
            {
                if (entry.instance == null || !entry.instance.gameObject.activeSelf) continue;
                if (entry.instance.Kind == SiteModule.ModuleKind.Empty) empties.Enqueue(entry.instance);
                else modules[entry.id] = entry.instance;
            }
            var arrangement = new Dictionary<SiteModule, (Vector2Int cell, int yaw)>();
            for (var row = 0; row < FinalLayout.GetLength(0); row++)
            for (var col = 0; col < FinalLayout.GetLength(1); col++)
            {
                var id = FinalLayout[row, col];
                var cell = FinalCell(row, col);
                if (modules.TryGetValue(id, out var module))
                {
                    if (module.Size != Vector2Int.one) continue; // 3 × 1 사무실은 고정 (M52-3)
                    arrangement[module] = (cell, id.StartsWith("In") ? 180 : 0); // 하차는 오른쪽 바깥, 방 문은 아래(회전 0)
                }
                else if (empties.Count > 0) arrangement[empties.Dequeue()] = (cell, 0);
                else Debug.LogWarning($"[DebugMenu] 최종 형태: '{id}' 구역이 없습니다.");
            }
            grid.ApplyArrangement(arrangement);
            MovePlayer(grid.CellCenter(FinalCell(1, 1))); // 사무실 문 앞
        }

        const int CrewPerPart = 20; // 40은 S20에서 너무 무겁다 (2026-12-03)
        // 파트마다 직무 인원 `임시` — 하차 4곳 · 스캔 작업대 · 상차 4곳 기준. 남는 인원(20 − 지게차 − 이 합)은 운반(분류)
        static readonly (StaffRole role, int count)[] CrewPerRole = { (StaffRole.Unload, 4), (StaffRole.Scan, 3), (StaffRole.Pick, 4) };

        /// <summary>
        /// [최종 형태] 알바: 지금 알바를 모두 내보내고 파트(교대)마다 20명. 지게차 알바는 지게차 대수만큼 세 파트 모두 근무
        /// (지게차 알바 수 ≤ 지게차 대수 — 파트를 안 가림), 나머지는 그 파트만 근무. 고용금 · 최대 인원 없음 (StaffService.Spawn).
        /// </summary>
        static void HireFinalCrew(APC.Staff.StaffService staff, int forklifts)
        {
            foreach (var worker in new List<APC.Staff.StaffWorker>(staff.Workers)) staff.Fire(worker);
            const int parts = APC.Economy.PartService.PartsPerDay;
            APC.Staff.StaffWorker Hire(StaffRole role, int shifts)
            {
                var worker = staff.Spawn(role);
                if (worker == null) return null;
                for (var p = 1; p <= parts; p++) staff.SetShift(worker, p, (shifts & (1 << (p - 1))) != 0);
                return worker;
            }
            for (var i = 0; i < forklifts; i++) // 열쇠 받은 보관 알바 (M50-1, 옛 지게차 직무)
            {
                var keyed = Hire(StaffRole.Sort, (1 << parts) - 1);
                if (keyed != null) staff.GiveKeyAllParts(keyed);
            }
            for (var part = 1; part <= parts; part++)
            {
                var sort = CrewPerPart - forklifts;
                foreach (var (role, count) in CrewPerRole)
                {
                    for (var i = 0; i < count; i++) Hire(role, 1 << (part - 1));
                    sort -= count;
                }
                for (var i = 0; i < sort; i++) Hire(StaffRole.Sort, 1 << (part - 1));
            }
        }

        /// <summary>플레이어를 가장 가까운 열린 칸 가운데로 순간이동 (CharacterController는 잠깐 꺼야 위치가 안 되돌아감).</summary>
        static void ReturnToSite(SiteGrid grid)
        {
            var mover = FindFirstObjectByType<APC.Characters.PlayerMover>();
            if (mover == null || grid.OpenedCells.Count == 0) return;
            var player = mover.transform;
            var best = Vector3.zero;
            var bestDistance = float.MaxValue;
            foreach (var cell in grid.OpenedCells)
            {
                var center = grid.CellCenter(cell);
                var distance = (center - player.position).sqrMagnitude;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                best = center;
            }
            MovePlayer(best);
        }

        static void MovePlayer(Vector3 point)
        {
            var mover = FindFirstObjectByType<APC.Characters.PlayerMover>();
            if (mover == null) return;
            var controller = mover.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            mover.transform.position = point + Vector3.up * 0.1f;
            if (controller != null) controller.enabled = true;
        }

        void Header(string text)
        {
            GUILayout.Space(10f);
            GUILayout.Label(text, headerStyle);
        }

        void EnsureStyles()
        {
            if (labelStyle != null) return;
            labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 24 };
            headerStyle = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold };
            buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 26, fixedHeight = 56f };
        }
    }
}
