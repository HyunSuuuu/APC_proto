using APC.Data;
using R3;
using UnityEngine;

namespace APC.Core
{
    /// <summary>
    /// 게임 상태와 Time.timeScale을 한곳에서 관리한다 (TechStack 5.3).
    /// timeScale은 이 클래스만 바꾼다. 다른 곳은 OpenPopup / SetPaused / SetGameSpeed 등을 호출한다.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [SerializeField] GameDatabase database;

        readonly ReactiveProperty<GameState> state = new(GameState.Playing);
        readonly ReactiveProperty<float> gameSpeed = new(1f);

        int popupCount;
        int freezeCount; // 시간을 멈추는 팝업 수 (컴퓨터 창 · 튜토리얼 강조는 안 멈춤, 2026-12-14 사용자)
        int cutsceneCount;
        bool paused;

        public GameDatabase Database => database;
        public ReadOnlyReactiveProperty<GameState> State => state;

        /// <summary>배속 (디버그 ×1/×2/×4). 일시정지·팝업 중에는 적용되지 않는다.</summary>
        public ReadOnlyReactiveProperty<float> GameSpeed => gameSpeed;

        public bool IsPaused => paused;

        /// <summary>조이스틱 · 존 상호작용을 막아야 하는 상태인가.</summary>
        public bool IsGameplayInputBlocked => state.Value != GameState.Playing;

        public Wallet Wallet { get; private set; }
        public LevelProgress Level { get; private set; }
        public PlayerUpgrades Upgrades { get; private set; }

        /// <summary>오브젝트 보관함 (M31-3). 목록(`GameDatabase.Objects`)이 비면 null.</summary>
        public Site.ObjectInventory Objects { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;

        void Awake()
        {
            // 기본 30 — 저사양 기기가 20~50fps로 흔들려 60 목표면 끊김이 더 보임. 설정 창 · DEBUG에서 고른 값이 있으면 그것 (M41-1)
            Debugging.FrameLimit.Apply();
            Visuals.GraphicsTier.Apply();

            if (Instance != null)
            {
                Debug.LogError("[GameManager] 씬에 GameManager가 두 개 있습니다. 나중 것을 삭제합니다.", this);
                Destroy(gameObject);
                return;
            }

            var missing = "database";
            if (database == null || !database.Validate(out missing))
            {
                Debug.LogError($"[GameManager] GameDatabase 설정이 비어 있습니다: {missing}", this);
                enabled = false;
                return;
            }

            Instance = this;
            Wallet = new Wallet(database.Economy.StartingCash);
            Level = new LevelProgress(database.Site);
            Wallet.Earned.Subscribe(Level.AddXp).AddTo(this); // 누적 번 돈 = 장 확장 조건 (M46-1, 레벨은 장)
            Upgrades = new PlayerUpgrades(database.Player, database.Logistics, Wallet, Level);
            if (database.Objects != null) Objects = new Site.ObjectInventory(database.Objects, Wallet, Level);
            ApplyState();
            StartCoroutine(Visuals.GraphicsTier.Watch());
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                Time.timeScale = 1f;
            }

            Wallet?.Dispose();
            Level?.Dispose();
            Upgrades?.Dispose();
            Objects?.Dispose();
            state.Dispose();
            gameSpeed.Dispose();
        }

        /// <summary>팝업을 열 때 호출. 열린 수를 세므로 열 때마다 같은 stopTime으로 ClosePopup을 한 번씩 호출해야 한다.</summary>
        /// <param name="stopTime">false = 이동 · 상호작용만 막고 시간은 흐른다 (컴퓨터 창 · 튜토리얼 강조, 2026-12-14 사용자).</param>
        public void OpenPopup(bool stopTime = true)
        {
            popupCount++;
            if (stopTime) freezeCount++;
            ApplyState();
        }

        public void ClosePopup(bool stopTime = true)
        {
            if (popupCount == 0)
            {
                Debug.LogWarning("[GameManager] 열린 팝업이 없는데 ClosePopup이 호출됐습니다.", this);
                return;
            }
            popupCount--;
            if (stopTime && freezeCount > 0) freezeCount--;
            ApplyState();
        }

        /// <summary>연출 시작. 시간은 흐르고 입력만 막힌다. EndCutscene과 짝을 맞춘다.</summary>
        public void BeginCutscene()
        {
            cutsceneCount++;
            ApplyState();
        }

        public void EndCutscene()
        {
            if (cutsceneCount == 0)
            {
                Debug.LogWarning("[GameManager] 진행 중인 연출이 없는데 EndCutscene이 호출됐습니다.", this);
                return;
            }
            cutsceneCount--;
            ApplyState();
        }

        public void SetPaused(bool value)
        {
            paused = value;
            ApplyState();
        }

        public void SetGameSpeed(float speed)
        {
            gameSpeed.Value = Mathf.Max(0.1f, speed);
            ApplyState();
        }

        void ApplyState()
        {
            state.Value = popupCount > 0 ? GameState.Popup
                : paused ? GameState.Paused
                : cutsceneCount > 0 ? GameState.Cutscene
                : GameState.Playing;

            Time.timeScale = freezeCount > 0 || state.Value == GameState.Paused ? 0f : gameSpeed.Value;
        }
    }
}
