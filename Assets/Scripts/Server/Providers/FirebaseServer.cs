using System.Threading.Tasks;
using UnityEngine;
#if APC_FIREBASE
using Firebase;
#endif

namespace APC.Server
{
    /// <summary>
    /// Firebase 구현 (서브). Firebase SDK를 넣은 뒤 Player Settings → Scripting Define Symbols에
    /// `APC_FIREBASE`를 추가해야 실제 코드가 컴파일된다. 정의가 없으면 초기화가 항상 실패한다.
    /// </summary>
    public sealed class FirebaseServer : IGameServer
    {
        public ServerProvider Provider => ServerProvider.Firebase;

#if APC_FIREBASE
        public async Task<bool> InitializeAsync()
        {
            var status = await FirebaseApp.CheckAndFixDependenciesAsync();
            var ok = status == DependencyStatus.Available;
            if (ok) Debug.Log("[Server] Firebase 초기화 성공");
            else Debug.LogError("[Server] Firebase 초기화 실패 : " + status);
            return ok;
        }
#else
        public Task<bool> InitializeAsync()
        {
            Debug.LogError("[Server] Firebase SDK가 없다 — SDK를 넣고 Scripting Define Symbols에 APC_FIREBASE를 추가할 것");
            return Task.FromResult(false);
        }
#endif

        // 로그인 · 세이브는 아직 없음 (뒤끝이 메인) — Firebase를 쓸 때 Auth 익명 로그인 · Firestore 문서 하나로 만든다
        public Task<bool> LoginAsync() => NotYet<bool>(false);
        public Task<SaveLoadResult> LoadSaveAsync() => NotYet(SaveLoadResult.Failed);
        public Task<bool> WriteSaveAsync(string json) => NotYet(false);
        public Task<bool> DeleteSaveAsync() => NotYet(false);
        public Task<(bool ok, long unixMs)> GetServerTimeAsync() => NotYet((false, 0L));

        static Task<T> NotYet<T>(T value)
        {
            Debug.LogWarning("[Server] Firebase 로그인 · 세이브는 아직 구현 안 함");
            return Task.FromResult(value);
        }
    }
}
