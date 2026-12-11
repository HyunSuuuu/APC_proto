using System.Text;
using APC.Core;
using APC.Orders;
using DG.Tweening;
using R3;
using TMPro;
using UnityEngine;

namespace APC.Logistics
{
    /// <summary>
    /// 출고 트럭 1대 (GDD 7.6). 주문 1건을 맡고, 위에 주문 카드(품목별 실은 수 / 필요 수)를 띄운다.
    /// 이동은 OutboundBay가 한다.
    /// </summary>
    public sealed class OutboundTruck : MonoBehaviour, IPooledTruck
    {
        [SerializeField, Tooltip("상자가 들어가는 위치 (뒷문)")] Transform cargoEntry;
        [SerializeField] TMP_Text orderLabel;
        [SerializeField, Tooltip("모델 갈아 끼우기 · 문 · 바퀴 (M36-2). 상차 트럭 = 무작위 색 × 트럭 단계")] TruckRig rig;

        readonly StringBuilder text = new();
        System.IDisposable orderSubscription; // 풀에서 다시 쓰므로 AddTo(this) 대신 직접 푼다

        public Order Order { get; private set; }

        float nextLoadAt; // 싣는 속도 (M46-6): 누가 넣든 이 시각 전엔 안 받는다

        /// <summary>지금 상자 1개를 더 받을 수 있나 = 지난 상자 뒤 단계별 싣는 간격이 지났나 (M46-6).</summary>
        public bool ReadyToLoad => Time.time >= nextLoadAt;

        public void Assign(Order order)
        {
            orderSubscription?.Dispose();
            Order = order;
            nextLoadAt = 0f;
            orderSubscription = order.Changed.Subscribe(_ => Refresh());
            Refresh();
            var gm = GameManager.Instance;
            if (rig != null) rig.SetModel(order.Lines[0].Company.GetTruckModel(Mathf.Clamp(gm.Upgrades.TruckStep.CurrentValue - 2, 0, 2))); // 주문 색 트럭 (M46-5), 1 · 2단계 작은 · 3 중간 · 4 큰
        }

        /// <summary>TruckPool에 돌려줄 때: 주문 구독 · 카드를 지운다.</summary>
        public void ResetForPool()
        {
            orderSubscription?.Dispose();
            orderSubscription = null;
            Order = null;
            orderLabel.transform.DOKill(true);
            orderLabel.text = string.Empty;
        }

        void Start() => Cameras.CameraRig.HideWhenZoomedOut(orderLabel, this); // 줌아웃하면 주문 게이지 글자 숨김 (2026-11-30)

        void OnDestroy() => orderSubscription?.Dispose();

        /// <summary>상자 1개를 싣는다: 주문에 기록하고, 상자는 뒷문으로 날아 들어가 풀로 돌아간다.</summary>
        public void Receive(Cargo cargo)
        {
            var gm = GameManager.Instance;
            nextLoadAt = Time.time + gm.Database.Logistics.GetOutboundLoadSeconds(gm.Upgrades.TruckStep.CurrentValue);
            if (!Order.TryLoad(cargo.Item))
            {
                Debug.LogWarning($"[OutboundTruck] 주문 #{Order.Number}에 필요 없는 {cargo.Item.Id}가 들어왔습니다.", this);
            }

            var config = GameManager.Instance.Database.Carry;
            var t = cargo.transform;
            t.DOKill();
            t.SetParent(null, true);
            t.DOJump(cargoEntry.position, config.JumpPower, 1, config.FlyDuration)
                .OnComplete(cargo.Release);
            t.DOScale(0.6f, config.FlyDuration).SetEase(Ease.InQuad);

            orderLabel.transform.DOKill(true);
            orderLabel.transform.DOPunchScale(Vector3.one * 0.2f, 0.2f, 6, 0.5f);
        }

        /// <summary>주문 게이지 (GDD 12.2): 색마다 한 줄 `색 이름 실은/필요` + 칸 막대(■ 실음 · □ 남음, 그 색). 다 실은 줄은 초록.</summary>
        void Refresh()
        {
            text.Clear();
            foreach (var line in Order.Lines)
            {
                if (text.Length > 0) text.Append('\n');
                var done = line.Remaining <= 0;
                var color = done ? "4CAF50" : ColorUtility.ToHtmlStringRGB(line.Item.TapeColor);
                text.Append("<color=#").Append(color).Append('>').Append(line.Company.DisplayName).Append(' ')
                    .Append(line.Loaded).Append('/').Append(line.Quantity).Append(' ')
                    .Append('■', line.Loaded).Append('□', line.Remaining).Append("</color>");
            }
            orderLabel.text = text.ToString();
        }
    }
}
