using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
#if APC_FIREBASE
using Firebase;
using Firebase.Auth;
using Firebase.Firestore;
#endif

namespace APC.Server
{
    /// <summary>
    /// Firebase 구현 (서브, 2026-12-04). Auth 익명 로그인 + Firestore 문서 `users/{uid}` 하나.
    /// 필드: `data`(세이브 JSON 문자열) · `savedAt`(서버 시각) · `serverTime`(서버 시각 받기용).
    /// 서버에만 저장하는 정책이라 Firestore 로컬 캐시(오프라인 저장)를 끄고, 읽기는 Source.Server로 한다 — 오프라인이면 실패.
    /// SDK(com.google.firebase.app · auth · firestore tgz)를 넣고 Scripting Define Symbols에 `APC_FIREBASE`가 있어야 컴파일된다.
    /// 콘솔: Authentication 익명 사용 설정, Firestore 규칙 `users/{uid}`는 본인만 읽기 · 쓰기.
    /// </summary>
    public sealed class FirebaseServer : IGameServer, ISaveDao
    {
        public ISaveDao Save => this; // shortcut: 세이브 DAO를 따로 떼지 않음 (서브 구현). 쓰게 되면 BackendSaveDao처럼 분리
        public ServerProvider Provider => ServerProvider.Firebase;

#if APC_FIREBASE
        const string Collection = "users";
        const string DataField = "data";
        const int TimeoutMs = 10000;

        string uid;

        DocumentReference MyDoc => FirebaseFirestore.DefaultInstance.Collection(Collection).Document(uid);

        public async Task<bool> InitializeAsync()
        {
            try
            {
                var status = await FirebaseApp.CheckAndFixDependenciesAsync();
                if (status != DependencyStatus.Available)
                {
                    Debug.LogError("[Server] Firebase 초기화 실패 : " + status);
                    return false;
                }
                FirebaseFirestore.DefaultInstance.Settings.PersistenceEnabled = false; // 서버에만 — 오프라인 캐시 안 씀 (첫 사용 전에 설정)
                Debug.Log("[Server] Firebase 초기화 성공");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("[Server] Firebase 초기화 실패 : " + e.Message);
                return false;
            }
        }

        public async Task<bool> LoginAsync()
        {
            try
            {
                var auth = FirebaseAuth.DefaultInstance;
                if (auth.CurrentUser == null) // 기기에 남은 익명 계정이 있으면 그대로 쓴다
                {
                    if (!await WithTimeout(auth.SignInAnonymouslyAsync())) return Fail<bool>("Firebase 익명 로그인 시간 초과", false);
                }
                uid = auth.CurrentUser?.UserId;
                if (string.IsNullOrEmpty(uid)) return Fail<bool>("Firebase 익명 로그인 실패 : 사용자 없음", false);
                Debug.Log("[Server] Firebase 익명 로그인 성공 : " + uid);
                return true;
            }
            catch (Exception e)
            {
                return Fail<bool>("Firebase 익명 로그인 실패 : " + Inner(e), false);
            }
        }

        public async Task<SaveLoadResult> LoadSaveAsync()
        {
            try
            {
                var task = MyDoc.GetSnapshotAsync(Source.Server);
                if (!await WithTimeout(task)) return Fail("Firebase 세이브 읽기 시간 초과", SaveLoadResult.Failed);
                var snapshot = task.Result;
                if (!snapshot.Exists || !snapshot.TryGetValue(DataField, out string json)) return new SaveLoadResult(true, null); // 세이브 없음
                return new SaveLoadResult(true, json);
            }
            catch (Exception e)
            {
                return Fail("Firebase 세이브 읽기 실패 — Firestore 생성 · 규칙 확인 : " + Inner(e), SaveLoadResult.Failed);
            }
        }

        public async Task<bool> WriteSaveAsync(string json)
        {
            try
            {
                var fields = new Dictionary<string, object> { { DataField, json }, { "savedAt", FieldValue.ServerTimestamp } };
                if (await WithTimeout(MyDoc.SetAsync(fields, SetOptions.MergeAll))) return true;
                Debug.LogWarning("[Server] Firebase 세이브 쓰기 시간 초과");
                return false;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Server] Firebase 세이브 쓰기 실패 : " + Inner(e));
                return false;
            }
        }

        public async Task<bool> DeleteSaveAsync()
        {
            try
            {
                if (await WithTimeout(MyDoc.DeleteAsync())) return true;
                Debug.LogWarning("[Server] Firebase 세이브 지우기 시간 초과");
                return false;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Server] Firebase 세이브 지우기 실패 : " + Inner(e));
                return false;
            }
        }

        /// <summary>Firestore에는 시각만 묻는 API가 없어 내 문서에 서버 시각을 쓰고 다시 읽는다 (쓰기 1 + 읽기 1).</summary>
        public async Task<(bool ok, long unixMs)> GetServerTimeAsync()
        {
            if (string.IsNullOrEmpty(uid)) return (false, 0L);
            try
            {
                var write = MyDoc.SetAsync(new Dictionary<string, object> { { "serverTime", FieldValue.ServerTimestamp } }, SetOptions.MergeAll);
                if (!await WithTimeout(write)) return (false, 0L);
                var read = MyDoc.GetSnapshotAsync(Source.Server);
                if (!await WithTimeout(read)) return (false, 0L);
                if (!read.Result.TryGetValue("serverTime", out Timestamp time)) return (false, 0L);
                return (true, time.ToDateTimeOffset().ToUnixTimeMilliseconds());
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Server] Firebase 서버 시각 받기 실패 : " + Inner(e));
                return (false, 0L);
            }
        }

        /// <summary>task가 제한 시간 안에 끝나면 true (실패면 예외를 그대로 던진다).</summary>
        static async Task<bool> WithTimeout(Task task)
        {
            if (await Task.WhenAny(task, Task.Delay(TimeoutMs)) != task) return false;
            await task; // 예외 전달
            return true;
        }

        static string Inner(Exception e) => (e is AggregateException a && a.InnerException != null ? a.InnerException : e).Message;

        static T Fail<T>(string message, T value)
        {
            Debug.LogError("[Server] " + message);
            return value;
        }
#else
        public Task<bool> InitializeAsync()
        {
            Debug.LogError("[Server] Firebase SDK가 없다 — SDK를 넣고 Scripting Define Symbols에 APC_FIREBASE를 추가할 것");
            return Task.FromResult(false);
        }

        public Task<bool> LoginAsync() => Task.FromResult(false);
        public Task<SaveLoadResult> LoadSaveAsync() => Task.FromResult(SaveLoadResult.Failed);
        public Task<bool> WriteSaveAsync(string json) => Task.FromResult(false);
        public Task<bool> DeleteSaveAsync() => Task.FromResult(false);
        public Task<(bool ok, long unixMs)> GetServerTimeAsync() => Task.FromResult((false, 0L));
#endif
    }
}
