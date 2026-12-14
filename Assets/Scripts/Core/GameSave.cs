using System;
using System.Collections;
using System.Collections.Generic;
using APC.Economy;
using APC.Server;
using APC.Site;
using R3;
using UnityEngine;

namespace APC.Core
{
    /// <summary>
    /// 게임 세이브 (M31-9, GDD 19b 2026-11-30): JSON 한 덩어리로 저장한다. **2026-12-09 로컬 우선**: 로컬 파일(`save_local.json`, `ServerService`)이 원본이고, 연결돼 있으면 서버에도 올린다 (서버가 더 새것이면 받아서 다시 시작).
    /// 상자 · 트럭 · 벨트 위 물건은 저장하지 않는다(불러오면 빈 상태). 저장 = 파트가 바뀔 때마다 + 앱을 내리거나 닫을 때.
    /// 불러오기 = 시작할 때 파일이 있으면, 저장한 파트를 남은 시간부터. 새로 시작 = 디버그 패널 · 에디터 메뉴 `DeleteAndRestart` · `Delete`.
    /// 경제(돈 · 레벨 · 날짜 · 파트 · 공과금 · 오브젝트 보관함)는 Start에서 바로, 구조(장 · 산 구역 · 구역 배치 · 지게차 · 발판 돈 · 놓인 오브젝트)는
    /// 다른 서비스 Start 뒤(한 프레임 뒤 — 장 확장 발판이 Start에서 생김)에 되살린다. 벨트 · 알바 · 강화는 다음 단계.
    /// Game 씬 GameManager 오브젝트에 붙는다 (TycoonTest 등 시험 씬에는 붙이지 않음).
    /// </summary>
    public sealed class GameSave : MonoBehaviour
    {
        const int Version = 6; // 6 = 사무실 3 × 1 모듈 · 맨 위 행 (M52-3, 2026-12-15), 5 = 인사 담당실 · 사무실 모듈 삭제 (M51-2, 2026-12-14), 4 = 레벨 = 장 · 누적 번 돈 (M46-1) — 옛 세이브는 안 읽고 새로 시작 (사용자)

        [SerializeField, Tooltip("끄면 시작할 때 불러오지 않는다 (저장은 그대로)")] bool loadOnStart = true;

        [Serializable]
        sealed class ModuleSave
        {
            public string id;
            public int col, row, yaw;
            public bool active;
        }

        [Serializable]
        sealed class ObjectSave
        {
            public string id;     // ObjectCatalog id
            public string module; // 놓인 모듈 배치 id
            public Vector3 position; // 모듈 Content 기준
            public float yaw;
            public int stage;
        }

        [Serializable]
        sealed class BeltSave
        {
            public List<Vector3> points;
            public Vector3 start; // 하차 팔레트 자리 (불러올 때 가장 가까운 것)
            public Vector3 end;   // 스캔 작업대 자리
            public int cost;      // 게이트 값 포함
            public List<float> gates;
            public int startNode; // 합류 · 분리 지점 번호 + 1 (0 = 하차 팔레트 — 옛 세이브도 0, M40-7)
            public int endNode;   // 0 = 스캔 작업대
        }

        [Serializable]
        sealed class JunctionSave
        {
            public Vector3 position;
            public int cost;
        }

        [Serializable]
        sealed class StaffSave
        {
            public int role;
            public APC.Data.StaffStats stats;
            public bool costume;
            public int shifts;
            public float dayShare;
            public float stress;
            public int[] partRoles; // 오전 · 오후 · 새벽 직무 (−1 = 없음, M37). 옛 세이브는 비어 있음 → role + shifts로 채움
            public int keyParts; // 지게차 열쇠 파트 비트 (M50-1). 옛 세이브 0
            public bool tomorrow; // 내일부터 출근 (M50-3)
            public int unpaid;     // 밀린 일급 (M50-11)
            public int unpaidDays; // 못 받은 날 수
        }

        [Serializable]
        sealed class CandidateSave
        {
            public int role;
            public APC.Data.StaffStats stats;
            public bool costume, free, hired;
        }

        // 덩어리 6개 (2026-12-08) = 뒤끝 DB `save` 테이블 컬럼 하나씩 (json 컬럼 12KB 한도라 구조를 셋으로 나눔).
        // 필드 이름은 v1(한 층) 세이브와 같게 둔다 — v1 JSON을 그대로 덩어리마다 FromJson해서 옮긴다.

        /// <summary>구조: 장 · 산 구역 · 지게차 · 구역 배치.</summary>
        [Serializable]
        sealed class LayoutData
        {
            public int stage;
            public List<string> owned;
            public int forklifts;
            public List<ModuleSave> modules;
        }

        /// <summary>놓인 오브젝트.</summary>
        [Serializable]
        sealed class ObjectsData
        {
            public List<ObjectSave> objects;
        }

        /// <summary>벨트 · 합류 · 분리 지점.</summary>
        [Serializable]
        sealed class BeltsData
        {
            public List<BeltSave> belts;
            public List<JunctionSave> junctions; // M40-7
        }

        /// <summary>알바 · 지원자.</summary>
        [Serializable]
        sealed class StaffData
        {
            public List<StaffSave> staff;
            public List<CandidateSave> candidates;
            public int slotVersion; // 1 = 모듈별 알바 자리(M50-2) 뒤 저장. 0(옛 세이브)이면 배치를 모두 풀어 대기 명단으로
            public int posts;       // 오늘 공고 수 (M50-5)
            public int postDay = -1;
        }

        /// <summary>성장: 레벨 · 강화.</summary>
        [Serializable]
        sealed class ProgressData
        {
            public int level;
            public int xp;
            public int carryStep, speedStep, truckStep, workStep; // truckStep = 옛 공용 트럭 단계 (2026-12-12 전 세이브만 읽음)
            public int[] truckCounts, truckStages; // 색마다 상차 트럭 대수 · 단계 (2026-12-12)
            public List<string> guides; // 끝낸 열림 안내 키 (M48, TutorialGuide)
        }

        /// <summary>경제: 돈 · 파트 · 오브젝트 보관함 · 발판에 낸 돈.</summary>
        [Serializable]
        sealed class EconomyData
        {
            public int cash;
            public PartService.State part;
            public string inventory; // ObjectInventory.Export
            public int padPaid;
        }

        [Serializable]
        sealed class Data
        {
            public int version;
            public string savedAt;
            public LayoutData layout;
            public ObjectsData objects;
            public BeltsData belts;
            public StaffData staff;
            public ProgressData progress;
            public EconomyData economy;
        }

        public static GameSave Instance { get; private set; }

        /// <summary>이번 실행에서 세이브를 불러왔나.</summary>
        public bool Loaded { get; private set; }

        bool ready;   // 불러오기를 끝냈다 — 그전에는 저장하지 않음 (시작 상태로 덮어쓰지 않게)
        bool blocked; // 세이브를 지우고 다시 시작하는 중 — 나가며 저장하지 않음

        /// <summary>디버그 · 측정 전용: 켜 두면 이번 실행은 저장하지 않는다 (사용자 세이브로 측정할 때, 2026-12-05).</summary>
        public static bool DebugBlockSave { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
            DebugBlockSave = false;
        }

        void Awake()
        {
            Instance = this;
            ServerService.OnServerSaveNewer += ReloadWithServerSave;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            ServerService.OnServerSaveNewer -= ReloadWithServerSave;
        }

        void Start()
        {
            DeleteLegacyLocalSave();

            // 로컬 우선 (2026-12-09): 로컬 세이브로 바로 시작한다. 서버는 뒤에서 연결 · 비교하고, 서버가 더 새것이면 ReloadWithServerSave
            var data = loadOnStart && ServerService.LocalSave != null ? Read(ServerService.LocalSave) : null;
            if (data != null) LoadEconomy(data);
            StartCoroutine(Finish(data));
        }

        /// <summary>서버 세이브가 로컬보다 새로워 로컬이 바뀌었다 (재설치 · 다른 기기) — 지금 상태를 저장하지 않고 씬을 다시 열어 그 세이브로 시작.</summary>
        void ReloadWithServerSave()
        {
            if (this == null) return;
            Debug.Log("[GameSave] 서버 세이브가 더 새로워 씬을 다시 엽니다");
            blocked = true;
            Time.timeScale = 1f;
            UnityEngine.SceneManagement.SceneManager.LoadScene(gameObject.scene.name);
        }

        IEnumerator Finish(Data data)
        {
            yield return null; // 다른 서비스 Start 뒤 (장 확장 발판 · 구역)
            if (data != null)
            {
                LoadStructure(data.layout, data.objects.objects, data.belts, data.economy.padPaid);
                LoadStaff(data.staff, data.progress); // 구역 · 길찾기 다음 (알바는 인사 담당실에서 나옴)
            }
            ready = true;
            Metrics.Log(MetricEvents.SessionStart, ("level", GameManager.Instance.Level.Level.CurrentValue), ("day", PartService.Instance != null ? PartService.Instance.Day : 0));
            if (PartService.Instance != null)
                PartService.Instance.Part.Skip(1).Subscribe(_ => Save(reconnect: true)).AddTo(this); // 파트가 바뀔 때마다 (교대 · 다음 날). 오프라인이면 다시 연결도 시도
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) Save(sync: true);
        }

        void OnApplicationQuit() => Save(sync: true);

        /// <summary>
        /// 배치를 저장했을 때 부른다 (모듈 · 오브젝트 · 벨트 · 게이트 · 구역 확장). 구조 덩어리(layout · objects · belts)는 이때 서버에 올라간다.
        /// 서버에는 바뀐 칼럼만 가므로 정기 저장(파트 변경 · 백그라운드 · 종료)엔 구조 칼럼이 보통 안 실린다.
        /// 배치 비용으로 바뀐 cash도 같이 올라간다 — 따로 보내면 재설치 때 돈 안 낸 배치가 서버에 남을 수 있음.
        /// </summary>
        /// kind = 지표 이벤트 `place`의 종류 (object · module · belt · belt_remove · gate · gate_remove · expand).
        public static void PlacementSaved(string kind)
        {
            Metrics.Log(MetricEvents.Place, ("kind", kind));
            if (Instance != null) Instance.Save();
        }

        /// <summary>지금 상태를 저장한다 (로컬은 바로, 서버는 연결돼 있으면 Task가 끝날 때). 게임 종료 버튼만 Task를 기다린다.</summary>
        /// reconnect = 오프라인이면 서버에 다시 연결을 시도 (파트가 바뀔 때만. 백그라운드 · 종료 직전엔 하지 않음)
        /// sync = 서버 쓰기가 끝날 때까지 멈춘다 (백그라운드 · 종료 직전만. 나머지는 비동기라 끊김 없음)
        public System.Threading.Tasks.Task Save(bool reconnect = false, bool sync = false)
        {
            var gm = GameManager.Instance;
            if (!ready || blocked || DebugBlockSave || gm == null || PartService.Instance == null || PartService.Instance.Part.CurrentValue <= 0) return System.Threading.Tasks.Task.CompletedTask; // 파트 시작 전(튜토리얼 · 시작 연출)은 저장 안 함
            var data = new Data
            {
                version = Version,
                savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                staff = CaptureStaff(),
                progress = CaptureProgress(gm),
                economy = CaptureEconomy(gm),
            };
            CaptureStructure(data);
            return ServerService.WriteSave(JsonUtility.ToJson(data), reconnect, sync); // 로컬 먼저 → 서버 (실패는 ServerService가 로그)
        }

        static EconomyData CaptureEconomy(GameManager gm)
        {
            var pad = SiteExpansion.Instance != null ? SiteExpansion.Instance.Pad : null;
            return new EconomyData
            {
                cash = gm.Wallet.Cash.CurrentValue,
                part = PartService.Instance.Capture(),
                inventory = gm.Objects != null ? gm.Objects.Export() : null,
                padPaid = pad != null ? pad.Paid : 0,
            };
        }

        static ProgressData CaptureProgress(GameManager gm) => new()
        {
            level = gm.Level.Level.CurrentValue,
            xp = gm.Level.Xp.CurrentValue,
            carryStep = gm.Upgrades.CarryStep.CurrentValue,
            speedStep = gm.Upgrades.SpeedStep.CurrentValue,
            workStep = gm.Upgrades.WorkStep.CurrentValue,
            truckCounts = gm.Upgrades.TruckCounts,
            truckStages = gm.Upgrades.TruckStages,
            guides = UI.TutorialGuide.ExportGuides(),
        };

        /// <summary>구조 덩어리 셋(layout · objects · belts)을 채운다.</summary>
        static void CaptureStructure(Data root)
        {
            var data = root.layout = new LayoutData();
            var objects = root.objects = new ObjectsData { objects = new List<ObjectSave>() };
            var belts = root.belts = new BeltsData { belts = new List<BeltSave>(), junctions = new List<JunctionSave>() };
            var grid = SiteGrid.Instance;
            var expansion = SiteExpansion.Instance;
            if (expansion != null)
            {
                data.stage = expansion.Stage.CurrentValue;
                data.owned = new List<string>(expansion.OwnedIds);
                data.forklifts = expansion.Forklifts;
            }
            if (grid == null) return;
            data.modules = new List<ModuleSave>();
            foreach (var entry in grid.Entries)
            {
                if (entry.instance == null) continue;
                var cell = grid.WorldToCell(entry.instance.transform.position);
                data.modules.Add(new ModuleSave { id = entry.id, col = cell.x, row = cell.y, yaw = SiteGrid.YawOf(entry.instance), active = entry.instance.gameObject.activeSelf });
            }
            foreach (var placed in PlacedObject.All)
            {
                var module = placed.GetComponentInParent<SiteModule>();
                var moduleId = module != null ? grid.IdOf(module) : null;
                if (moduleId == null) continue;
                var content = ContentOf(module);
                objects.objects.Add(new ObjectSave
                {
                    id = placed.Id,
                    module = moduleId,
                    position = Round3(content.InverseTransformPoint(placed.transform.position)), // 다시 계산한 float 오차가 저장마다 쌓여 서버에 objects가 매번 다시 가던 것 (2026-12-10)
                    yaw = Mathf.Round((placed.transform.eulerAngles.y - content.eulerAngles.y) / 90f) * 90f,
                    stage = placed.Stage,
                });
            }
            var junctions = new List<Logistics.BeltJunction>(Logistics.BeltJunction.All);
            foreach (var junction in junctions) belts.junctions.Add(new JunctionSave { position = junction.transform.position, cost = junction.Cost });
            foreach (var belt in Logistics.ConveyorBelt.All)
            {
                if (belt.Start is not Component start || belt.End is not Component end) continue;
                var save = new BeltSave
                {
                    points = new List<Vector3>(belt.Points), start = start.transform.position, end = end.transform.position, cost = belt.Cost,
                    gates = new List<float>(),
                    startNode = junctions.IndexOf(start as Logistics.BeltJunction) + 1,
                    endNode = junctions.IndexOf(end as Logistics.BeltJunction) + 1,
                };
                foreach (var gate in belt.Gates) save.gates.Add(gate.Distance);
                belts.belts.Add(save);
            }
        }

        static StaffData CaptureStaff()
        {
            var data = new StaffData();
            var service = Staff.StaffService.Instance;
            if (service == null) return data;
            data.staff = new List<StaffSave>();
            data.slotVersion = 1;
            (data.posts, data.postDay) = service.SavePosts();
            foreach (var w in service.Workers)
            {
                if (w == null || w.Fired) continue;
                data.staff.Add(new StaffSave { role = (int)w.Role, stats = w.Stats, costume = w.Costume, shifts = w.Shifts, dayShare = w.DayShare, stress = w.Stress, partRoles = w.SavePartRoles(), keyParts = w.KeyParts, tomorrow = w.StartsTomorrow, unpaid = w.UnpaidWage, unpaidDays = w.UnpaidDays });
            }
            data.candidates = new List<CandidateSave>();
            foreach (var c in service.Candidates)
                data.candidates.Add(new CandidateSave { role = (int)c.Role, stats = c.Stats, costume = c.Costume, free = c.Free, hired = c.Hired });
            return data;
        }

        /// <summary>강화 · 지원자 목록 · 알바(인사 담당실에서 나옴 — Spawn, 근무 파트가 아니면 퇴근 상태).</summary>
        static void LoadStaff(StaffData data, ProgressData progress)
        {
            var upgrades = GameManager.Instance.Upgrades;
            upgrades.Restore(progress.carryStep, progress.speedStep, progress.workStep);
            if (progress.truckCounts != null && progress.truckCounts.Length > 0) upgrades.RestoreTrucks(progress.truckCounts, progress.truckStages);
            else if (progress.truckStep > 0) // 옛 세이브: 공용 단계 n = 모든 색 트럭 1대 · n단계 (상차 칸마다 1대 오던 것과 같게)
            {
                var colors = GameManager.Instance.Database.Companies.Count;
                var counts = new int[colors];
                var stages = new int[colors];
                for (var i = 0; i < colors; i++) { counts[i] = 1; stages[i] = progress.truckStep; }
                upgrades.RestoreTrucks(counts, stages);
            }
            else upgrades.RestoreTrucks(null, null);
            UI.TutorialGuide.RestoreGuides(progress.guides);
            var service = Staff.StaffService.Instance;
            if (service == null) return;
            if (data.slotVersion >= 1) service.RestorePosts(data.posts, data.postDay); // M50-5
            if (data.candidates != null && (data.candidates.Count > 0 || data.slotVersion >= 1)) // 새 세이브는 빈 후보도 그대로 (날이 바뀌어 사라짐)
            {
                var list = new List<Staff.StaffCandidate>();
                foreach (var c in data.candidates)
                    list.Add(new Staff.StaffCandidate(RoleOf(c.role), c.stats.Upgraded(), c.costume, c.free) { Hired = c.hired });
                service.RestoreCandidates(list);
            }
            if (data.staff == null) return;
            var part = PartService.Instance != null ? PartService.Instance.Part.CurrentValue : 0;
            foreach (var s in data.staff)
            {
                if (s.partRoles != null)
                {
                    for (var i = 0; i < s.partRoles.Length; i++) s.partRoles[i] = s.partRoles[i] == 6 ? (int)APC.Data.StaffRole.Sort : s.partRoles[i];
                }
                var worker = service.Spawn(RoleOf(s.role), s.stats.Upgraded(), s.costume); // 옛 1 ~ 10 · % 스탯 → 1 ~ 5 (M46-9)
                if (worker == null) continue;
                if (data.slotVersion < 1) // 옛 세이브: 자리 수가 생겨 배치를 모두 풀어 대기 명단으로 (M50-2)
                {
                    s.shifts = 0;
                    s.partRoles = new[] { -1, -1, -1 };
                    s.keyParts = 0;
                }
                worker.RestoreState(s.shifts, s.dayShare, s.stress, s.partRoles, s.keyParts, s.unpaid, s.unpaidDays);
                worker.StartsTomorrow = s.tomorrow;
                service.ApplyPart(worker, part); // 지금 파트 직무로 출근 · 없으면 퇴근 (M37)
            }
        }

        /// <summary>옛 검수 직무(6)는 운반으로 (M45-2 검수 삭제), 옛 지게차 직무(4)는 대기 명단으로 (M50-1).</summary>
        static APC.Data.StaffRole RoleOf(int role) => role switch
        {
            6 => APC.Data.StaffRole.Sort,
            4 => APC.Data.StaffRole.Idle,
            _ => (APC.Data.StaffRole)role,
        };

        /// <summary>그 자리에서 3m 안의 그 종류 보관소 중 가장 가까운 것 (벨트 시작 · 끝 다시 찾기). 없으면 null.</summary>
        static Logistics.SharedStorage NearestStorage(Vector3 at, Logistics.StorageKind kind)
        {
            Logistics.SharedStorage best = null;
            var bestDistance = 3f * 3f;
            foreach (var storage in Logistics.SharedStorage.All)
            {
                if (storage == null || !storage.isActiveAndEnabled || storage.Kind != kind) continue;
                var d = (storage.transform.position - at).sqrMagnitude;
                if (d > bestDistance) continue;
                best = storage;
                bestDistance = d;
            }
            return best;
        }

        /// <summary>
        /// 합류 · 분리 지점 → 벨트 · 게이트를 다시 깐다. 시작 · 끝을 못 찾으면 빼고 설치비를 돌려준다 (GDD 19b).
        /// 그 바람에 끊긴 구간 · 줄이 모자란 지점도 같은 규칙으로 빼거나 한 줄로 잇고 전액 돌려준다 (M40-7, GDD 7.10a).
        /// </summary>
        static void LoadBelts(List<BeltSave> belts, List<JunctionSave> junctionSaves)
        {
            if (belts == null) return;
            var junctions = new List<Logistics.BeltJunction>();
            if (junctionSaves != null)
            {
                foreach (var j in junctionSaves)
                {
                    var junction = Logistics.BeltJunction.Create(j.position);
                    junction.Cost = j.cost;
                    junctions.Add(junction);
                }
            }
            foreach (var b in belts)
            {
                Logistics.IBeltStart start = b.startNode > 0 && b.startNode <= junctions.Count ? junctions[b.startNode - 1] : NearestStorage(b.start, Logistics.StorageKind.Pallet);
                Logistics.IBeltEnd end = b.endNode > 0 && b.endNode <= junctions.Count ? junctions[b.endNode - 1] : NearestStorage(b.end, Logistics.StorageKind.Scan);
                if ((start as UnityEngine.Object) == null || (end as UnityEngine.Object) == null || b.points == null || b.points.Count < 2)
                {
                    if (b.cost > 0) GameManager.Instance.Wallet.Add(b.cost);
                    Debug.LogWarning($"[GameSave] 벨트를 이을 곳을 못 찾아 빼고 ₩{b.cost:N0}을 돌려줬습니다 (시작 {b.start} → 끝 {b.end}).");
                    continue;
                }
                var belt = Logistics.ConveyorBelt.Create(start, end, b.points);
                belt.Cost = b.cost;
                if (b.gates != null) foreach (var d in b.gates) Logistics.BeltGate.Create(belt, d);
            }
            if (junctions.Count == 0) return;
            var cut = new List<Logistics.ConveyorBelt>();
            var loose = new List<Logistics.BeltJunction>();
            Logistics.ConveyorBelt.CollectRemoval(new Logistics.ConveyorBelt[0], cut, loose);
            if (cut.Count + loose.Count == 0) return;
            var refund = Logistics.ConveyorBelt.Remove(cut, loose, 1f);
            GameManager.Instance.Wallet.Add(refund);
            Debug.LogWarning($"[GameSave] 끊긴 벨트 {cut.Count}개 · 지점 {loose.Count}개를 정리하고 ₩{refund:N0}을 돌려줬습니다.");
        }

        /// <summary>소수 3자리 반올림 (배치는 0.5 칸에 맞춰지므로 잃는 값 없음).</summary>
        static Vector3 Round3(Vector3 v) => new(Mathf.Round(v.x * 1000f) / 1000f, Mathf.Round(v.y * 1000f) / 1000f, Mathf.Round(v.z * 1000f) / 1000f);

        static Transform ContentOf(SiteModule module)
        {
            var content = module.transform.Find("Content");
            return content != null ? content : module.transform;
        }

        /// <summary>
        /// 로컬 세이브 정리 (2026-12-04): 서버 세이브로 바꾸기 전 `persistentDataPath/save.json`이 남아 있으면 지운다 (옮기지 않음).
        /// 모든 기기에서 한 번씩 지워진 뒤에는 이 함수를 빼도 된다.
        /// </summary>
        static void DeleteLegacyLocalSave()
        {
            var path = System.IO.Path.Combine(Application.persistentDataPath, "save.json");
            try
            {
                if (!System.IO.File.Exists(path)) return;
                System.IO.File.Delete(path);
                Debug.Log($"[GameSave] 예전 로컬 세이브를 지웠습니다: {path}");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[GameSave] 예전 로컬 세이브를 지우지 못했습니다: {e.Message}");
            }
        }

        static Data Read(string json)
        {
            try
            {
                var data = JsonUtility.FromJson<Data>(json);
                if (data == null) return null;
                return data.version == Version && data.layout != null && data.objects != null && data.belts != null && data.staff != null && data.progress != null && data.economy != null ? data : null;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[GameSave] 세이브를 읽지 못해 처음부터 시작합니다: {e.Message}");
                return null;
            }
        }

        void LoadEconomy(Data data)
        {
            var gm = GameManager.Instance;
            var economy = data.economy;
            gm.Wallet.SettleDay(economy.cash);
            gm.Level.Restore(data.progress.level, data.progress.xp);
            if (gm.Objects != null && economy.inventory != null) gm.Objects.Import(economy.inventory);
            if (PartService.Instance != null) PartService.Instance.Restore(economy.part);
            Loaded = true; // 튜토리얼은 이것을 보고 시작하지 않는다 (TutorialGuide.Start, M29에서 다시 정리)
            Debug.Log($"[GameSave] 불러옴: {data.savedAt} · {economy.part?.settled + 1}일 {PartService.PartName(economy.part?.part ?? 0)} · ₩{economy.cash:N0} · Lv.{data.progress.level}");
        }

        /// <summary>장 → 구역 자리 → 오브젝트(지금 것을 지우고 저장대로) → 발판 · 길찾기.</summary>
        void LoadStructure(LayoutData data, List<ObjectSave> objects, BeltsData belts, int padPaid)
        {
            var grid = SiteGrid.Instance;
            var expansion = SiteExpansion.Instance;
            if (expansion != null && data.stage > 0) expansion.Restore(data.stage, data.owned, data.forklifts, padPaid);
            if (grid == null || data.modules == null) return;
            foreach (var m in data.modules) grid.RestoreModule(m.id, new Vector2Int(m.col, m.row), m.yaw, m.active);
            grid.FixRoomDoors();

            if (objects != null)
            {
                var catalog = GameManager.Instance.Database.Objects;
                var saved = new HashSet<string>();
                foreach (var o in objects) saved.Add(o.id);
                foreach (var placed in new List<PlacedObject>(PlacedObject.All))
                {
                    // 필수 오브젝트가 세이브에 없으면 지금 것을 남긴다 (빠진 채로 불러오지 않게)
                    var definition = catalog != null ? catalog.Get(placed.Id) : null;
                    if (definition != null && definition.required && !saved.Contains(placed.Id)) continue;
                    placed.gameObject.SetActive(false); // Destroy는 프레임 끝 — 바로 목록에서 빠지게
                    Destroy(placed.gameObject);
                }
                MigrateShelves(objects, catalog);
                foreach (var o in objects)
                {
                    var definition = catalog != null ? catalog.Get(o.id) : null;
                    var module = FindModule(grid, o.module);
                    if (definition == null || definition.prefab == null || module == null) continue;
                    var content = ContentOf(module);
                    var go = Instantiate(definition.prefab, content);
                    go.transform.localPosition = o.position;
                    go.transform.localRotation = Quaternion.Euler(0f, o.yaw, 0f);
                    KeepRestSeatInRoom(go.transform, module, o.module, o.id);
                    if (o.stage > 1 && go.TryGetComponent<Logistics.Shelf>(out var shelf)) StartCoroutine(ApplyStage(shelf, o.stage));
                    if (o.stage > 1 && go.TryGetComponent<Staff.RestSeat>(out var seat)) seat.Stage = o.stage; // M46-8
                    if (o.stage > 1 && go.GetComponentInChildren<Staff.TrashBinZone>() is { } bin) bin.Stage = o.stage; // M50-9
                }
            }
            LoadBelts(belts.belts, belts.junctions);
            if (expansion != null) expansion.MovePadToPiggy();
            grid.NotifyMoved(); // 벽 · 배경 · 알바 길찾기 다시
        }

        const float RoomInner = 3.6f; // 방 벽 안쪽 면(3.95m)에서 알바 반지름만큼 안 — 휴게 자리가 이 안이어야 들어가 앉는다

        /// <summary>
        /// 휴게실에 벽이 생기기 전 세이브(2026-12-11 사용자)는 의자 · 자판기 자리가 벽 밖(방 경계 쪽)에 있어 알바가 휴게실 밖에서 쉬었다 —
        /// 방 모듈의 휴게 오브젝트 자리가 하나라도 벽 안이 아니면 그 모듈 프리팹의 기본 자리(같은 id 오브젝트)로 옮긴다. 다음 저장부터 그대로 남는다.
        /// </summary>
        static void KeepRestSeatInRoom(Transform placed, SiteModule module, string moduleId, string objectId)
        {
            if (!placed.TryGetComponent<Staff.RestSeat>(out var seat) || !SiteWalls.IsRoom(module)) return;
            var inside = true;
            foreach (var point in seat.Points)
            {
                if (point == null) continue;
                var local = placed.parent.InverseTransformPoint(point.position);
                if (Mathf.Abs(local.x) > RoomInner || Mathf.Abs(local.z) > RoomInner) inside = false;
            }
            if (inside || !GameManager.Instance.Database.Site.TryGetPlacement(moduleId, out var placement) || placement.module == null) return;
            var defaults = placement.module.transform.Find("Content");
            if (defaults == null) return;
            foreach (var original in defaults.GetComponentsInChildren<PlacedObject>(true))
            {
                if (original.Id != objectId) continue;
                placed.localPosition = defaults.InverseTransformPoint(original.transform.position);
                placed.localRotation = Quaternion.Inverse(defaults.rotation) * original.transform.rotation;
                Debug.Log($"[GameSave] {moduleId} {objectId} 휴게 자리가 벽 밖이라 기본 자리로");
                return;
            }
        }

        /// <summary>
        /// 옛 세이브 (M45-6 ㄷ자 선반): 보관 구역마다 선반 1개만 — 가장 많이 놓인 색 하나를 정가운데로, 나머지는 보관함으로 (선반 상자는 원래 저장 안 됨).
        /// </summary>
        static void MigrateShelves(List<ObjectSave> objects, APC.Data.ObjectCatalog catalog)
        {
            if (catalog == null) return;
            var byModule = new Dictionary<string, List<ObjectSave>>();
            foreach (var o in objects)
            {
                var definition = catalog.Get(o.id);
                if (definition == null || definition.prefab == null || !definition.prefab.TryGetComponent<Logistics.Shelf>(out _)) continue;
                if (!byModule.TryGetValue(o.module ?? "", out var list)) byModule[o.module ?? ""] = list = new List<ObjectSave>();
                list.Add(o);
            }
            foreach (var list in byModule.Values)
            {
                ObjectSave keep = null;
                var best = 0;
                foreach (var a in list)
                {
                    var n = 0;
                    foreach (var b in list) if (b.id == a.id) n++;
                    if (n > best) { best = n; keep = a; }
                }
                keep.position = Vector3.zero;
                foreach (var o in list)
                {
                    if (o == keep) continue;
                    objects.Remove(o);
                    GameManager.Instance.Objects?.Add(o.id, o.stage);
                }
            }
        }

        static SiteModule FindModule(SiteGrid grid, string id)
        {
            foreach (var entry in grid.Entries)
            {
                if (entry.id == id) return entry.instance;
            }
            return null;
        }

        /// <summary>선반은 Start에서 1단계 용량으로 설정되므로 다음 프레임에 단계를 되살린다.</summary>
        static IEnumerator ApplyStage(Logistics.Shelf shelf, int stage)
        {
            yield return null;
            if (shelf == null) yield break;
            shelf.Stage = stage;
            shelf.SetCapacity(shelf.CapacityAt(stage));
        }

        /// <summary>세이브를 지운다 (에디터 메뉴 · 디버그). 로컬은 바로, 서버는 연결돼 있으면 지금 · 아니면 다음 연결 때 (Play 밖에서도 됨).</summary>
        public static void Delete() => ServerService.DeleteSave();

        /// <summary>디버그 [세이브 지우고 다시 시작]: 로컬 · 서버 세이브를 지우고, 나가며 다시 저장하지 않게 막은 뒤 씬을 다시 연다.</summary>
        public void DeleteAndRestart()
        {
            blocked = true;
            Delete();
            Time.timeScale = 1f;
            UnityEngine.SceneManagement.SceneManager.LoadScene(gameObject.scene.name);
        }

#if UNITY_EDITOR
        [UnityEditor.MenuItem("APC/Save/Delete Save")]
        static void DeleteFromMenu() => Delete();
#endif
    }
}
