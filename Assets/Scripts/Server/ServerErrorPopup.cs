using APC.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace APC.Server
{
    /// <summary>
    /// 서버 연결 안 됨 팝업 (2026-12-04). 시작할 때 초기화 · 로그인 · 세이브 불러오기 중 하나라도 실패하면 popup을 SetActive(true)로 켠다.
    /// [게임 종료] 버튼만 있다 — 서버 세이브만 쓰므로 연결 없이 진행하면 저장되지 않기 때문. 켜져 있는 동안 GameManager.SetPaused로 게임을 멈춘다.
    /// 씬에 둔다: 이 컴포넌트는 항상 켜진 오브젝트에, popup(팝업 루트)은 꺼진 채로 저장한다.
    /// 실패는 보통 씬 로드 전(ServerService.Awake)에 정해지므로 Start에서 상태를 보고, 늦게 실패하면 ServerService.OnFailed로 받는다.
    /// </summary>
    public sealed class ServerErrorPopup : MonoBehaviour
    {
        [SerializeField, Tooltip("켜고 끌 팝업 루트 (씬에는 꺼진 채로 저장)")] GameObject popup;
        [SerializeField, Tooltip("실패 원인 문구 (개발 빌드에서만 보임, 비워도 됨)")] TMP_Text reasonText;
        [SerializeField, Tooltip("[게임 종료] 버튼")] Button quitButton;

        void Awake()
        {
            if (popup != null) popup.SetActive(false);
            if (quitButton != null) quitButton.onClick.AddListener(Quit);
            ServerService.OnFailed += Show;
        }

        void Start()
        {
            if (ServerService.SaveStatus == SaveStatus.Failed) Show(ServerService.FailReason);
        }

        void OnDestroy() => ServerService.OnFailed -= Show;

        void Update()
        {
            // 켜져 있는 동안 게임을 멈춘다 (다른 곳에서 일시정지를 풀어도 다시 멈춤)
            if (popup == null || !popup.activeSelf) return;
            var gm = GameManager.Instance;
            if (gm != null && !gm.IsPaused) gm.SetPaused(true);
        }

        void Show(string reason)
        {
            if (popup == null) return;
            if (reasonText != null)
            {
                reasonText.gameObject.SetActive(Debug.isDebugBuild); // 출시 빌드는 원인 숨김
                reasonText.text = $"({reason})";
            }
            popup.SetActive(true);
        }

        static void Quit()
        {
            Debug.Log("[Server] 연결 안 됨 팝업 — 게임 종료");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
