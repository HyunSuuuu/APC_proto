using System.Collections.Generic;
using System.IO;
using APC.Server;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace APC.EditorTools
{
    /// <summary>
    /// 서버 세이브 컬럼 자가 점검 (2026-12-10): 로컬 세이브(`save_local.json`)를 컬럼으로 나눈 뒤 서버가 돌려주는 꼴로 바꿔 다시 합쳐 원래 JSON과 같은지 본다.
    /// 뒤끝 = 값이 전부 글자, Firestore = 숫자가 long. 두 경우 다 본다.
    /// </summary>
    static class SaveColumnsSelfTest
    {
        [MenuItem("APC/Server/세이브 컬럼 자가 점검")]
        static void Run()
        {
            var path = Path.Combine(Application.persistentDataPath, "save_local.json");
            if (!File.Exists(path)) { Debug.LogWarning("[세이브 컬럼] 로컬 세이브가 없음 : " + path); return; }
            var json = File.ReadAllText(path);
            var original = JObject.Parse(json);
            var values = SaveColumns.Split(json);

            foreach (var (name, asServer) in new (string, System.Func<object, object>)[]
            {
                ("뒤끝(글자)", v => v is int i ? i.ToString() : v),
                ("Firestore(long)", v => v is int i ? (long)i : v),
            })
            {
                var row = new Dictionary<string, object>();
                foreach (var (column, value) in values) row[column] = asServer(value);
                var written = new Dictionary<string, object>();
                var back = JObject.Parse(SaveColumns.Merge(row, written));
                if (!JToken.DeepEquals(original, back)) { Debug.LogError($"[세이브 컬럼] 자가 점검 실패 ({name}) — 합친 JSON이 원래와 다름"); return; }
                if (SaveColumns.Changed(values, written, true).Count != 0) { Debug.LogError($"[세이브 컬럼] 자가 점검 실패 ({name}) — 읽은 직후인데 바뀐 컬럼이 있음"); return; }
            }
            Debug.Log($"[세이브 컬럼] 자가 점검 통과 — 컬럼 {values.Count}개, 나누기 → 합치기 왕복 같음 · 읽은 직후 보낼 것 없음 (뒤끝 · Firestore)");
        }
    }
}
