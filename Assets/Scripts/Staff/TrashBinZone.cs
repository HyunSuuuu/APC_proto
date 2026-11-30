using APC.Interaction;
using DG.Tweening;
using TMPro;
using UnityEngine;

namespace APC.Staff
{
    /// <summary>
    /// 휴게실 쓰레기통 (M27-3): 쉬고 나온 알바가 쓰레기 1개씩 넣는다. 가득(`capacity`) 차면 휴게실을 못 쓴다.
    /// 플레이어가 둘레 존에 멈춰 서면 한 번에 비운다 (알바는 비우지 않음). 수량 `3/6`은 `countLabel`.
    /// </summary>
    public sealed class TrashBinZone : InteractionZone
    {
        [SerializeField, Min(1), Tooltip("쓰레기 최대 개수 `임시`")] int capacity = 6;
        [SerializeField] TMP_Text countLabel;
        [SerializeField, Tooltip("비울 때 튀는 모델")] Transform model;

        int count;

        public bool Full => count >= capacity;
        public int Count => count;

        void Start() => Refresh();

        /// <summary>쓰레기 1개를 넣는다 (쉬고 나온 알바). 가득이면 false.</summary>
        public bool TryAdd()
        {
            if (Full) return false;
            count++;
            Refresh();
            return true;
        }

        public override void Tick(Interactor who, float deltaTime)
        {
            if (who.RestrictToTarget || count == 0) return; // 플레이어만
            count = 0;
            Refresh();
            if (model != null)
            {
                model.DOKill(true);
                model.DOPunchScale(Vector3.one * 0.25f, 0.3f, 6, 0.5f);
            }
        }

        void Refresh()
        {
            if (countLabel == null) return;
            countLabel.text = $"{count}/{capacity}";
            countLabel.color = Full ? new Color(0.9f, 0.15f, 0.15f) : Color.white;
        }
    }
}
