using UnityEngine;

namespace APC.UI
{
    /// <summary>월드 글자(수량, 이름 등)가 항상 카메라를 향하게 한다.</summary>
    public sealed class Billboard : MonoBehaviour
    {
        Transform cameraTransform;
        Vector3 basePosition; // 부모 로컬 — 당기기 전 자리
        float pull;

        /// <summary>
        /// 놓인 자리에서 카메라 쪽으로 이만큼(m) 당겨 그린다 — 높이 쌓인 상자에 가리지 않게 (보관 수량 글자, 2026-12-09 `임시`).
        /// 정사영 카메라라 크기는 그대로.
        /// </summary>
        public float PullToCamera
        {
            get => pull;
            set
            {
                if (pull <= 0f) basePosition = transform.localPosition;
                pull = value;
                if (pull <= 0f) transform.localPosition = basePosition;
            }
        }

        void LateUpdate()
        {
            if (cameraTransform == null)
            {
                var cam = Camera.main;
                if (cam == null) return;
                cameraTransform = cam.transform;
            }
            transform.rotation = cameraTransform.rotation;
            if (pull <= 0f) return;
            var anchor = transform.parent != null ? transform.parent.TransformPoint(basePosition) : basePosition;
            transform.position = anchor - cameraTransform.forward * pull;
        }
    }
}
