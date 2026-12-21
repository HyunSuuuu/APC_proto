using UnityEngine;

namespace APC.Data
{
    /// <summary>전체 맵 프로토타입(NewGame) 값: 6 × 6 → 8 × 8 → 10 × 10, 상하차 상한. 설계 = `Document/Full_설계.md`.</summary>
    [CreateAssetMenu(menuName = "APC/Data/Full Map Config", fileName = "FullMapConfig")]
    public sealed class FullMapConfig : ScriptableObject
    {
        /// <summary>가장 넓을 때 한 변 (칸).</summary>
        public const int Size = 10;
        /// <summary>전체 맵의 레벨 (해금은 땅 단계와 돈으로만 — 옛 15레벨 것이 모두 열린 상태).</summary>
        public const int Level = 15;

        [SerializeField, Tooltip("하차 최대 개수 (땅 단계마다)")] int[] unloadCaps = { 2, 4, 6 };
        [SerializeField, Tooltip("상차 최대 개수 — 4색 합 (땅 단계마다)")] int[] loadCaps = { 4, 6, 8 };

        [SerializeField, Tooltip("메인 직무(하차 · 보관 · 상차)마다 최대 알바")] int mainStaff = 10;
        [SerializeField, Tooltip("냉동 · 온실이 열리면 창고마다 보관 · 상차에 더해지는 알바")] int annexStaff = 10;

        [Header("레일 · 기차 모델 (나중에 이 칸만 바꿔 끼운다)")]
        [SerializeField, Tooltip("직선 1m: 원점 = 시작, +z로 뻗음")] GameObject railStraight;
        [SerializeField, Tooltip("90° 오른쪽 곡선, 반지름 3m: 원점 = 시작, +z로 들어가 +x로 나옴")] GameObject railCurve;

        public GameObject RailStraight => railStraight;
        public GameObject RailCurve => railCurve;

        [SerializeField, Tooltip("기관차: 원점 = 가운데 바닥, +z가 앞, 길이 2.2m")] GameObject trainEngine;
        [SerializeField, Tooltip("짐칸: 원점 = 가운데 바닥, 길이 2.2m, 바닥 높이 0.55m")] GameObject trainCar;

        public GameObject TrainEngine => trainEngine;
        public GameObject TrainCar => trainCar;

        /// <summary>기차가 열릴 때 놓이는 역 자리.</summary>
        [System.Serializable]
        public struct StationSpot
        {
            public Vector3 at;
            public float yaw;
        }

        [Header("기차 `임시`")]
        [SerializeField] int trainUnlockPrice = 2000;
        [SerializeField, Tooltip("처음 짐칸 수 (칸마다 상자 8개)")] int trainCars = 4;
        [SerializeField, Tooltip("처음 속도 (m/s)")] float trainSpeed = 12f;
        [SerializeField, Min(0.1f), Tooltip("싣거나 내릴 때 서는 시간 (초)")] float stationStop = 1f;
        [SerializeField, Tooltip("역의 싣는 자리 · 내리는 자리 각각")] int stationCapacity = 60;
        [SerializeField, Tooltip("짐칸 +1 값 (최대 6칸)")] int[] carPrices = { 500, 900 };
        [SerializeField, Tooltip("기차 +1 값 (최대 4대)")] int[] trainPrices = { 1500, 3000, 5000 };
        [SerializeField, Tooltip("속도 +1m/s 값 (최대 15)")] int[] speedPrices = { 600, 1000, 1600 };
        [SerializeField, Tooltip("열릴 때 깔리는 고리 모서리 (x, z)")] Vector2Int[] defaultRail = { new(40, -28), new(75, -28), new(75, -65), new(82, -65), new(82, -80), new(40, -80) };
        [SerializeField, Tooltip("열릴 때 놓이는 역 (북 · 분류기 · 남)")] StationSpot[] defaultStations;

        public int TrainUnlockPrice => trainUnlockPrice;
        public int TrainCars => trainCars;
        public float TrainSpeed => trainSpeed;
        public float StationStop => stationStop;
        public int StationCapacity => stationCapacity;
        public int[] CarPrices => carPrices;
        public int[] TrainPrices => trainPrices;
        public int[] SpeedPrices => speedPrices;
        public Vector2Int[] DefaultRail => defaultRail;
        public StationSpot[] DefaultStations => defaultStations;

        /// <summary>칸(1 ~ 10)이 열리는 땅 단계: 3 ~ 8 = 1, 2 · 9 = 2, 1 · 10 = 3.</summary>
        public static int StageOfCell(int row, int column)
        {
            var edge = Mathf.Min(Mathf.Min(row, column), Size + 1 - Mathf.Max(row, column)); // 바깥 끝에서 몇 번째 줄 (1 = 맨 끝)
            return Mathf.Clamp(4 - edge, 1, 3);
        }

        /// <summary>몸체가 구역에 일부만 들어와 있다 — 그 구역을 옮기면 겹치거나 따로 논다.</summary>
        public static bool StraddlesZone(Rect body, Rect zone)
            => body.xMin < zone.xMax - 0.01f && body.xMax > zone.xMin + 0.01f && body.yMin < zone.yMax - 0.01f && body.yMax > zone.yMin + 0.01f
               && (body.xMin < zone.xMin - 0.01f || body.xMax > zone.xMax + 0.01f || body.yMin < zone.yMin - 0.01f || body.yMax > zone.yMax + 0.01f);

        /// <summary>그 벽에 붙는 것의 최대 개수 (북 = 하차, 남 = 상차).</summary>
        public int DockCap(WallMount mount, int stage)
        {
            var caps = mount == WallMount.North ? unloadCaps : loadCaps;
            return caps[Mathf.Clamp(stage - 1, 0, caps.Length - 1)];
        }

        /// <summary>그 직무의 최대 알바. 냉동 · 온실이 열리면 보관 · 상차가 늘어난다. 분류는 랜드마크가 하므로 0.</summary>
        public int StaffCap(StaffRole role, bool cold, bool green) => role switch
        {
            StaffRole.Unload => mainStaff,
            StaffRole.Sort or StaffRole.Pick => mainStaff + (cold ? annexStaff : 0) + (green ? annexStaff : 0),
            _ => 0,
        };
    }
}
