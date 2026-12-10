using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BackEnd;
using UnityEngine;

namespace APC.Server
{
    /// <summary>
    /// 뒤끝 Base 세이브 DAO (2026-12-10 BackendServer에서 분리). 세이브는 게임 정보 테이블 `Save`(개인 테이블)의 행 하나 — 테이블은 뒤끝 콘솔에서 만들어야 한다.
    /// 컬럼 규칙(나누기 · 합치기 · 바이트 로그)은 <see cref="SaveColumns"/> — Firebase(<see cref="FirebaseSaveDao"/>)와 같다. 쓸 때는 지난번과 달라진 컬럼만 보낸다.
    /// 지금은 전부 동기 호출이라 부르는 동안 잠깐 멈춘다 (프로토타입. 나중에 비동기 · SendQueue로).
    /// </summary>
    public sealed class BackendSaveDao : ISaveDao
    {
        const string Table = "Save"; // 콘솔 테이블 이름 그대로 (대소문자 구분)

        string rowInDate; // 내 세이브 행 (Load · Insert에서 알게 됨). null = 아직 없음
        readonly Dictionary<string, object> written = new(); // 서버에 있는 컬럼 값 (바뀐 것만 보내려고)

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
                    written.Clear();
                    return Task.FromResult(new SaveLoadResult(true, null)); // 세이브 없음
                }
                var row = rows[0];
                rowInDate = row["inDate"].ToString();
                var values = new Dictionary<string, object>();
                foreach (var column in SaveColumns.AllColumns)
                    if (row.ContainsKey(column)) values[column] = row[column].ToString();
                return Task.FromResult(new SaveLoadResult(true, SaveColumns.Merge(values, written)));
            }
            catch (Exception e)
            {
                Debug.LogError("[Server] 뒤끝 세이브 응답을 읽지 못함 : " + e.Message);
                return Task.FromResult(SaveLoadResult.Failed);
            }
        }

        public Task<bool> WriteSaveAsync(string json)
        {
            Dictionary<string, object> values;
            try { values = SaveColumns.Split(json); }
            catch (Exception e)
            {
                Debug.LogWarning("[Server] 세이브 JSON을 읽지 못함 : " + e.Message);
                return Task.FromResult(false);
            }

            var insert = rowInDate == null;
            var sent = SaveColumns.Changed(values, written, !insert);
            if (!insert && sent.Count == 0) return Task.FromResult(true);

            var param = new Param();
            foreach (var (column, value) in sent)
            {
                if (value is int i) param.Add(column, i);
                else param.Add(column, (string)value);
            }

            BackendReturnObject bro;
            if (insert)
            {
                bro = Backend.PlayerData.InsertData(Table, param);
                if (bro.IsSuccess()) rowInDate = bro.GetInDate();
            }
            else
            {
                bro = Backend.PlayerData.UpdateMyData(Table, rowInDate, param);
            }
            if (!bro.IsSuccess())
            {
                Debug.LogWarning("[Server] 뒤끝 세이브 쓰기 실패 : " + bro);
                return Task.FromResult(false);
            }
            foreach (var (column, value) in values) written[column] = value;
            SaveColumns.LogSent(insert ? "Insert" : "Update", sent, json);
            return Task.FromResult(true);
        }

        public Task<bool> DeleteSaveAsync()
        {
            // 접속 직후 예약 삭제는 Load 전에 오므로 행을 먼저 찾는다 (안 찾으면 지운 셈 치고 옛 세이브가 되살아남)
            if (rowInDate == null && !LoadSaveAsync().Result.Ok) return Task.FromResult(false);
            if (rowInDate == null) return Task.FromResult(true); // 서버에 세이브 없음
            var bro = Backend.PlayerData.DeleteMyData(Table, rowInDate);
            if (bro.IsSuccess()) { rowInDate = null; written.Clear(); }
            else Debug.LogWarning("[Server] 뒤끝 세이브 지우기 실패 : " + bro);
            return Task.FromResult(bro.IsSuccess());
        }
    }
}
