using System;
using System.Globalization;
using System.Threading.Tasks;
using BackEnd;
using UnityEngine;

namespace APC.Server
{
    /// <summary>
    /// 뒤끝 구현 (메인). 키는 SDK의 TheBackendSettings(Resources)에서 읽는다.
    /// 세이브는 게임 정보 테이블 `Save`(개인 테이블)의 행 하나, 컬럼 `data`(JSON 문자열)에 통째로 둔다 — 테이블은 뒤끝 콘솔에서 만들어야 한다.
    /// 지금은 전부 동기 호출이라 부르는 동안 잠깐 멈춘다 (프로토타입. 나중에 비동기 · SendQueue로).
    /// </summary>
    public sealed class BackendServer : IGameServer
    {
        const string Table = "Save"; // 콘솔 테이블 이름 그대로 (대소문자 구분)
        const string Column = "data";

        string rowInDate; // 내 세이브 행 (Load · Insert에서 알게 됨). null = 아직 없음

        public ServerProvider Provider => ServerProvider.Backend;

        public Task<bool> InitializeAsync()
        {
            var bro = Backend.Initialize();
            if (bro.IsSuccess()) Debug.Log("[Server] 뒤끝 초기화 성공 : " + bro);   // 성공 시 statusCode 204
            else Debug.LogError("[Server] 뒤끝 초기화 실패 : " + bro);              // 실패 시 statusCode 400대
            return Task.FromResult(bro.IsSuccess());
        }

        public Task<bool> LoginAsync()
        {
            var bro = Backend.BMember.GuestLogin("APC guest");
            // 콘솔에서 게스트 계정이 지워졌는데 기기에 옛 게스트 정보가 남은 경우(401 bad customId)만 — 지우고 새로 만든다.
            // 다른 401(해시키 · 인증 · 장애)에 지우면 기존 계정과 서버 세이브를 영영 잃으므로 메시지로 좁힌다
            if (!bro.IsSuccess() && bro.GetStatusCode() == "401"
                && (bro.GetMessage() ?? "").IndexOf("customId", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Debug.LogWarning("[Server] 뒤끝 게스트 로그인 실패, 기기 게스트 정보를 지우고 다시 시도 : " + bro);
                Backend.BMember.DeleteGuestInfo();
                bro = Backend.BMember.GuestLogin("APC guest");
            }
            if (bro.IsSuccess()) Debug.Log($"[Server] 뒤끝 게스트 로그인 성공 ({bro.GetStatusCode()}) : {Backend.UserInDate}"); // 200 기존 · 201 새 계정
            else Debug.LogError("[Server] 뒤끝 게스트 로그인 실패 : " + bro);
            return Task.FromResult(bro.IsSuccess());
        }

        public Task<SaveLoadResult> LoadSaveAsync()
        {
            var bro = Backend.PlayerData.GetMyData(Table);
            if (!bro.IsSuccess())
            {
                Debug.LogError($"[Server] 뒤끝 세이브 읽기 실패 — 콘솔에 개인 테이블 '{Table}'이 있는지 확인 : {bro}");
                return Task.FromResult(SaveLoadResult.Failed);
            }
            try
            {
                var rows = bro.FlattenRows();
                if (rows == null || rows.Count == 0)
                {
                    rowInDate = null;
                    return Task.FromResult(new SaveLoadResult(true, null)); // 세이브 없음
                }
                var row = rows[0];
                rowInDate = row["inDate"].ToString();
                var json = row.ContainsKey(Column) ? row[Column].ToString() : null;
                return Task.FromResult(new SaveLoadResult(true, json));
            }
            catch (Exception e)
            {
                Debug.LogError("[Server] 뒤끝 세이브 응답을 읽지 못함 : " + e.Message);
                return Task.FromResult(SaveLoadResult.Failed);
            }
        }

        public Task<bool> WriteSaveAsync(string json)
        {
            var param = new Param();
            param.Add(Column, json);
            BackendReturnObject bro;
            if (rowInDate == null)
            {
                bro = Backend.PlayerData.InsertData(Table, param);
                if (bro.IsSuccess()) rowInDate = bro.GetInDate();
            }
            else
            {
                bro = Backend.PlayerData.UpdateMyData(Table, rowInDate, param);
            }
            if (!bro.IsSuccess()) Debug.LogWarning("[Server] 뒤끝 세이브 쓰기 실패 : " + bro);
            return Task.FromResult(bro.IsSuccess());
        }

        public Task<bool> DeleteSaveAsync()
        {
            if (rowInDate == null) return Task.FromResult(true);
            var bro = Backend.PlayerData.DeleteMyData(Table, rowInDate);
            if (bro.IsSuccess()) rowInDate = null;
            else Debug.LogWarning("[Server] 뒤끝 세이브 지우기 실패 : " + bro);
            return Task.FromResult(bro.IsSuccess());
        }

        public Task<(bool ok, long unixMs)> GetServerTimeAsync()
        {
            if (!Backend.IsInitialized) return Task.FromResult((false, 0L));
            var bro = Backend.Utils.GetServerTime(); // {"utcTime":"2026-12-04T01:39:08.174Z"} — ms 단위
            if (bro.IsSuccess())
            {
                try
                {
                    var text = bro.GetReturnValuetoJSON()["utcTime"].ToString();
                    var time = DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
                    return Task.FromResult((true, time.ToUnixTimeMilliseconds()));
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Server] 뒤끝 서버 시각을 읽지 못함 : " + e.Message);
                    return Task.FromResult((false, 0L));
                }
            }
            Debug.LogWarning("[Server] 뒤끝 서버 시각 받기 실패 : " + bro);
            return Task.FromResult((false, 0L));
        }
    }
}
