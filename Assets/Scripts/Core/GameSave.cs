using System;
using System.IO;
using APC.Economy;
using R3;
using UnityEngine;

namespace APC.Core
{
    /// <summary>
    /// 게임 세이브 (M31-9, GDD 19b 2026-11-30): **구조 · 경제만** JSON 파일 하나(`persistentDataPath/save.json`)에 저장한다.
    /// 상자 · 트럭 · 벨트 위 물건은 저장하지 않는다(불러오면 빈 상태). 저장 = 파트가 바뀔 때마다 + 앱을 내리거나 닫을 때.
    /// 불러오기 = 시작할 때 파일이 있으면, 저장한 파트를 남은 시간부터. 새로 시작 = 디버그 패널 · 에디터 메뉴 `DeleteAndRestart` · `Delete`.
    /// 1단계: 돈 · 레벨 · 날짜 · 파트 · 공과금 · 오브젝트 보관함. 구역 · 오브젝트 배치 · 알바 · 강화는 다음 단계.
    /// Game 씬 GameManager 오브젝트에 붙는다 (TycoonTest 등 시험 씬에는 붙이지 않음).
    /// </summary>
    public sealed class GameSave : MonoBehaviour
    {
        const int Version = 1;

        [SerializeField, Tooltip("끄면 시작할 때 불러오지 않는다 (저장은 그대로)")] bool loadOnStart = true;

        [Serializable]
        sealed class Data
        {
            public int version;
            public string savedAt;
            public int cash;
            public int level;
            public int xp;
            public PartService.State part;
            public string inventory; // ObjectInventory.Export
        }

        public static GameSave Instance { get; private set; }

        public static string FilePath => Path.Combine(Application.persistentDataPath, "save.json");

        /// <summary>이번 실행에서 세이브를 불러왔나.</summary>
        public bool Loaded { get; private set; }

        bool ready;   // 불러오기를 끝냈다 — 그전에는 저장하지 않음 (시작 상태로 덮어쓰지 않게)
        bool blocked; // 세이브를 지우고 다시 시작하는 중 — 나가며 저장하지 않음

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Start()
        {
            if (loadOnStart && File.Exists(FilePath)) Load();
            ready = true;
            if (PartService.Instance != null)
                PartService.Instance.Part.Skip(1).Subscribe(_ => Save()).AddTo(this); // 파트가 바뀔 때마다 (교대 · 다음 날)
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) Save();
        }

        void OnApplicationQuit() => Save();

        /// <summary>지금 상태를 파일에 쓴다.</summary>
        public void Save()
        {
            var gm = GameManager.Instance;
            if (!ready || blocked || gm == null || PartService.Instance == null || PartService.Instance.Part.CurrentValue <= 0) return; // 파트 시작 전(튜토리얼 · 시작 연출)은 저장 안 함
            var data = new Data
            {
                version = Version,
                savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                cash = gm.Wallet.Cash.CurrentValue,
                level = gm.Level.Level.CurrentValue,
                xp = gm.Level.Xp.CurrentValue,
                part = PartService.Instance.Capture(),
                inventory = gm.Objects != null ? gm.Objects.Export() : null,
            };
            try
            {
                File.WriteAllText(FilePath, JsonUtility.ToJson(data, true));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[GameSave] 저장 실패: {e.Message}");
            }
        }

        void Load()
        {
            Data data;
            try
            {
                data = JsonUtility.FromJson<Data>(File.ReadAllText(FilePath));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[GameSave] 세이브를 읽지 못해 처음부터 시작합니다: {e.Message}");
                return;
            }
            if (data == null || data.version != Version) return;
            var gm = GameManager.Instance;
            gm.Wallet.SettleDay(data.cash);
            gm.Level.Restore(data.level, data.xp);
            if (gm.Objects != null && data.inventory != null) gm.Objects.Import(data.inventory);
            if (PartService.Instance != null) PartService.Instance.Restore(data.part);
            Loaded = true; // 튜토리얼은 이것을 보고 시작하지 않는다 (TutorialGuide.Start, M29에서 다시 정리)
            Debug.Log($"[GameSave] 불러옴: {data.savedAt} · {data.part?.settled + 1}일 {PartService.PartName(data.part?.part ?? 0)} · ₩{data.cash:N0} · Lv.{data.level}");
        }

        /// <summary>세이브 파일을 지운다 (에디터 메뉴 · 디버그).</summary>
        public static void Delete()
        {
            if (File.Exists(FilePath)) File.Delete(FilePath);
        }

        /// <summary>디버그 [세이브 지우고 다시 시작]: 파일을 지우고, 나가며 다시 저장하지 않게 막은 뒤 씬을 다시 연다.</summary>
        public void DeleteAndRestart()
        {
            blocked = true;
            Delete();
            Time.timeScale = 1f;
            UnityEngine.SceneManagement.SceneManager.LoadScene(gameObject.scene.name);
        }

#if UNITY_EDITOR
        [UnityEditor.MenuItem("APC/Save/Delete Save")]
        static void DeleteFromMenu()
        {
            Delete();
            Debug.Log($"[GameSave] 세이브를 지웠습니다: {FilePath}");
        }
#endif
    }
}
