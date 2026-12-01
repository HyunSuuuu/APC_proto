using APC.Core;
using R3;
using UnityEngine;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>HUD [배치] 버튼 (M28-2): 누르면 칸 지도(구역 배치 화면)를 연다 — 게임 멈춤. 장 확장이 없는 씬이면 숨긴다. 다른 UI 진입 시 숨긴다.</summary>
    [RequireComponent(typeof(Button))]
    public sealed class PlacementHudButton : MonoBehaviour
    {
        void Start()
        {
            if (Site.SiteExpansion.Instance == null)
            {
                gameObject.SetActive(false);
                return;
            }
            GetComponent<Button>().onClick.AddListener(() =>
            {
                if (ContractPopup.Instance != null) ContractPopup.Instance.OpenPlacement();
            });
            if (GameManager.Instance != null)
            {
                GameManager.Instance.State
                    .Subscribe(state =>
                    {
                        var show = state == GameState.Playing && (ObjectPlacer.Instance == null || !ObjectPlacer.Instance.IsActive);
                        gameObject.SetActive(show);
                    })
                    .AddTo(this);
            }
        }
    }
}
