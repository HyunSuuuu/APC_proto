using UnityEngine;

namespace APC.Staff
{
    /// <summary>
    /// 휴게실 의자 · 자판기 오브젝트 (M31-2 3단계, 2026-11-30): 앉는(서는) 자리들 + 회복 속도. 같은 모듈의 `RestArea`가 모아 쓴다.
    /// 의자 = 자리 2 · 초당 3, 자판기 = 자리 1 · 초당 6 (M27 `임시`).
    /// 2026-12-10: 쉬는 알바는 자판기에서 뽑은 뒤 소파에 앉거나(빈자리) 휴게실 안을 서성이며 먹는다 — 줄어드는 속도는 뽑은 자판기 값.
    /// </summary>
    public sealed class RestSeat : MonoBehaviour
    {
        [SerializeField, Tooltip("앉는(서는) 자리. 앞(forward)이 보는 방향")] Transform[] points;
        [SerializeField, Min(0.01f), Tooltip("이 자리에서 초당 줄어드는 스트레스 `임시`")] float recoverPerSecond = 3f;
        [SerializeField, Tooltip("자판기 (쉬러 오면 먼저 들러 음료 · 과자를 뽑는 곳)")] bool vending;

        public Transform[] Points => points;
        public float RecoverPerSecond => recoverPerSecond;
        public bool Vending => vending;
    }
}
