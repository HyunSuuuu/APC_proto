using System.Collections.Generic;
using UnityEngine;

namespace APC.Server
{
    /// <summary>
    /// 유저 지표(이벤트) 보내기 — 서버 구현(<see cref="IGameServer.Metrics"/>)이 받는다 (2026-12-10).
    /// 뒤끝 = GameLog(콘솔 로그), Firebase = Analytics(콘솔 대시보드). 어느 쪽인지는 ServerConfig.provider를 따른다.
    /// 게임 코드는 <see cref="Log"/>만 부른다. 연결 전(초기화 · 로그인 · 오프라인)에 온 것은 모아 두었다가 연결되면 보낸다.
    /// 이벤트 · 값 이름은 <see cref="MetricEvents"/> — 두 서버 대시보드에 같은 이름으로 쌓이게.
    /// </summary>
    public static class Metrics
    {
        const int MaxPending = 200; // 오래 오프라인이면 오래된 것부터 버림

        static readonly Queue<(string name, (string key, object value)[] values)> pending = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => pending.Clear();

        /// <summary>이벤트 하나. 값은 int · long · float · double · bool · string.</summary>
        public static void Log(string name, params (string key, object value)[] values)
        {
#if UNITY_EDITOR
            Debug.Log($"[Metrics] {name} {string.Join(" ", System.Array.ConvertAll(values, v => $"{v.key}={v.value}"))}{(ServerService.IsOnline ? "" : " (연결되면 보냄)")}");
#endif
            if (ServerService.IsOnline && ServerService.Server != null)
            {
                ServerService.Server.Metrics.Send(name, values);
                return;
            }
            if (pending.Count >= MaxPending) pending.Dequeue();
            pending.Enqueue((name, values));
        }

        /// <summary>연결됐을 때 ServerService가 부른다 — 모아 둔 것을 보낸다.</summary>
        internal static void Flush()
        {
            var server = ServerService.Server;
            if (server == null) return;
            while (pending.Count > 0)
            {
                var (name, values) = pending.Dequeue();
                server.Metrics.Send(name, values);
            }
        }
    }

    /// <summary>지표 보내기 구현 (서버마다 하나). 실패해도 게임에 영향 없게 — 예외를 던지지 않고 로그만.</summary>
    public interface IMetricsSender
    {
        void Send(string name, IReadOnlyList<(string key, object value)> values);
    }

    /// <summary>이벤트 · 값 이름 (소문자 · 밑줄, 40자 이하 — Firebase 규칙).</summary>
    public static class MetricEvents
    {
        public const string SessionStart = "session_start"; // level, day
        public const string LevelUp = "level_up";           // level, day
        public const string TutorialStep = "tutorial_step"; // step(끝낸 단계 1부터), total
        public const string Bankrupt = "bankrupt";          // day, cash
        public const string AdView = "ad_view";             // placement
        public const string Hire = "hire";                  // role, cost
        public const string Place = "place";                // kind
    }
}
