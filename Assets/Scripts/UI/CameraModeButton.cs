using APC.Cameras;
using APC.Controls;
using APC.Core;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// HUD 우하단 카메라 버튼 (GDD 3.2, 12.1). 추적 ↔ 자유 모드를 바꾸고, 자유 모드에서는 조이스틱을 끈다.
    /// 자유 모드에서는 버튼이 **'내 캐릭터로'** 가 된다. 다른 UI 진입 시 숨긴다.
    /// </summary>
    [RequireComponent(typeof(Button))]
    public sealed class CameraModeButton : MonoBehaviour
    {
        [SerializeField] CameraRig cameraRig;
        [SerializeField] FloatingJoystick joystick;
        [SerializeField] TMP_Text label;
        [SerializeField] string followLabel = "카메라";
        [SerializeField] string freeLabel = "내 캐릭터로";

        void Start()
        {
            GetComponent<Button>().onClick.AddListener(cameraRig.ToggleMode);

            cameraRig.Mode
                .Subscribe(mode =>
                {
                    var free = mode == CameraMode.Free;
                    joystick.InputEnabled = !free;
                    if (label != null) label.text = free ? freeLabel : followLabel;
                })
                .AddTo(this);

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
