using UnityEngine;

namespace APC.Server
{
    /// <summary>
    /// 어느 서버를 쓸지. 씬 로드 전에 읽어야 해서 GameDatabase가 아니라 Resources에 둔다
    /// (`Assets/Resources/ServerConfig.asset`). 에셋이 없으면 뒤끝을 쓴다.
    /// </summary>
    [CreateAssetMenu(menuName = "APC/Server Config", fileName = ResourcePath)]
    public sealed class ServerConfig : ScriptableObject
    {
        public const string ResourcePath = "ServerConfig";

        [SerializeField, Tooltip("쓸 서버. 뒤끝 = 메인, Firebase = 서브, 자체 서버 = 아직 없음")]
        ServerProvider provider = ServerProvider.Backend;

        [SerializeField, Tooltip("뒤끝 데이터베이스 UUID (콘솔 데이터베이스 설정에서 복사). provider = BackendDatabase일 때만 쓴다")]
        string databaseUuid = "";

        public ServerProvider Provider => provider;

        public static ServerProvider LoadProvider()
        {
            var config = Resources.Load<ServerConfig>(ResourcePath);
            return config != null ? config.provider : ServerProvider.Backend;
        }

        public static string LoadDatabaseUuid()
        {
            var config = Resources.Load<ServerConfig>(ResourcePath);
            return config != null ? config.databaseUuid : "";
        }
    }
}
