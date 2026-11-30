using UnityEngine;

namespace APC.Staff
{
    /// <summary>
    /// 휴게실 의자 · 자판기 오브젝트 (M31-2 3단계, 2026-11-30): 앉는(서는) 자리들 + 회복 속도. 같은 모듈의 `RestArea`가 모아 쓴다.
    /// 의자 = 자리 2 · 초당 3, 자판기 = 자리 1 · 초당 6 (M27 `임시`).
    /// </summary>
    public sealed class RestSeat : MonoBehaviour
    {
        [SerializeField, Tooltip("앉는(서는) 자리. 앞(forward)이 보는 방향")] Transform[] points;
        [SerializeField, Min(0.01f), Tooltip("이 자리에서 초당 줄어드는 스트레스 `임시`")] float recoverPerSecond = 3f;

        public Transform[] Points => points;
        public float RecoverPerSecond => recoverPerSecond;
    }
}
