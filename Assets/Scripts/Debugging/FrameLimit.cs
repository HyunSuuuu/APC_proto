using UnityEngine;

namespace APC.Debugging
{
    /// <summary>
    /// 목표 프레임 고르기 (M40-1, GDD 14.5). DEBUG 탭 [30] [60] [120]에서 고른 값을 PlayerPrefs에 둬 다음 실행에도 쓴다.
    /// 고른 적이 없으면 부르는 쪽 기본값(성능 패널 · FPS 창 120, GameManager 30).
    /// </summary>
    public static class FrameLimit
    {
        const string Key = "APC.FrameLimit";
        public static readonly int[] Options = { 30, 60, 120 };

        /// <summary>저장 값이 있으면 그것, 없으면 fallback을 목표 프레임으로.</summary>
        public static void Apply(int fallback) => Application.targetFrameRate = PlayerPrefs.GetInt(Key, fallback);

        public static void Set(int fps)
        {
            Application.targetFrameRate = fps;
            PlayerPrefs.SetInt(Key, fps);
            PlayerPrefs.Save();
        }
    }
}
