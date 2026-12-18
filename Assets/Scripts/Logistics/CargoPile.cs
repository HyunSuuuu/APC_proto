using System;
using System.Collections.Generic;
using APC.Core;
using APC.Data;
using DG.Tweening;
using UnityEngine;

namespace APC.Logistics
{
    /// <summary>
    /// 시설에 쌓인 화물 목록 + 배치 연출. 공용 보관소 · 선반 등이 쓴다.
    /// 들어올 때는 포물선으로 자기 칸에 착지하고, 중간이 빠지면 뒤 화물들이 앞 칸으로 당겨진다.
    /// </summary>
    public sealed class CargoPile
    {
        readonly Transform root;
        readonly Func<int, Vector3> slotPosition;
        readonly List<Cargo> items = new();

        public CargoPile(Transform root, Func<int, Vector3> slotPosition)
        {
            this.root = root;
            this.slotPosition = slotPosition;
        }

        public List<Cargo> Items => items; // 읽기만 한다 — 구체 타입은 foreach 열거자 박싱을 없애려고 (알바 판단마다, 2026-11-26)
        public int Count => items.Count;

        /// <summary>이 순번부터는 모델을 숨긴다 (0 = 모두 보임). 개수 · 집기는 그대로 — 분류 테이블 한 줄 탑 (2026-12-13).</summary>
        public int VisibleMax { get; set; }

        /// <summary>중간이 빠지면 맨 위(마지막) 1개만 그 자리로 옮긴다 — 뒤 화물을 모두 당기지 않음 (하차장 구덩이: 쌓인 수만큼 트윈이 생기지 않게).</summary>
        public bool FillGapFromTop { get; set; }

        /// <summary>칸마다 앉는 회전 (null = 똑바로). 하차장 구덩이: 물리로 굴러 앉은 듯 제각각.</summary>
        public Func<int, Quaternion> SlotRotation { get; set; }

        /// <summary>
        /// 착지 = 쏟아진 공처럼 (하차장 구덩이): 가운데 쪽 비탈에 먼저 떨어져 곧장 자기 칸까지 굴러 내려와 멈춘다 (제자리 회전 · 튐 없음).
        /// 공마다 비행 시간 · 높이 · 떨어지는 곳 · 굴러가는 거리가 다르다. 멈춘 뒤엔 움직이지 않음. 끄면 자기 칸에 바로 착지.
        /// </summary>
        public bool RollIn { get; set; }

        const float RollMin = 0.25f; // 굴러 내려오는 거리 (m) — 이 사이에서 무작위, 가운데 칸은 더 짧게 `임시`
        const float RollMax = 1.3f;
        const float RollSlope = 0.55f; // 떨어지는 곳 높이 = 굴러갈 거리 × 이 값 (더미 비탈) `임시`
        const float RollSpeed = 2.6f; // 굴러가는 속도 (m/초) `임시`

        Quaternion RotationAt(int index) => SlotRotation != null ? SlotRotation(index) : Quaternion.identity;

        bool Hidden(int index) => VisibleMax > 0 && index >= VisibleMax;

        static CarryConfig Config => GameManager.Instance.Database.Carry;

        public void Add(Cargo cargo) => Add(cargo, Config.JumpPower, Config.FlyDuration);

        /// <summary>튀는 높이 · 비행 시간을 직접 정해 쌓는다 (황금 트럭 금 쏟기). `delay` 동안은 지금 자리에 그대로 있다가 날아간다 (하차장 구덩이 한꺼번에 쏟기).</summary>
        public void Add(Cargo cargo, float jumpPower, float flyDuration, float delay = 0f)
        {
            items.Add(cargo);
            var config = Config;
            var t = cargo.transform;
            t.DOKill();
            t.SetParent(root, true);
            var index = items.Count - 1;
            var slot = slotPosition(index);
            if (RollIn)
            {
                // 가운데(더미 기준점) 쪽으로 조금 비틀어 — 모두 똑같이 곧게 굴러오지 않게
                var inward = Quaternion.Euler(0f, UnityEngine.Random.Range(-40f, 40f), 0f) * new Vector3(-slot.x, 0f, -slot.z);
                var roll = Mathf.Min(UnityEngine.Random.Range(RollMin, RollMax), Mathf.Max(RollMin, inward.magnitude));
                var touch = slot + inward.normalized * roll + Vector3.up * (roll * RollSlope);
                var fly = flyDuration * UnityEngine.Random.Range(0.8f, 1.25f);
                var rollTime = roll / RollSpeed + 0.1f;
                cargo.LandedAt = Time.time + delay + fly + rollTime;
                DOTween.Sequence().SetTarget(t).SetDelay(delay)
                    .Append(t.DOLocalJump(touch, jumpPower * UnityEngine.Random.Range(0.6f, 1.4f), 1, fly).SetEase(Ease.Linear))
                    .Append(t.DOLocalMove(slot, rollTime).SetEase(Ease.OutQuad)) // 비탈을 따라 곧장 제자리로 (튀지 않음)
                    .Insert(0f, t.DOLocalRotateQuaternion(RotationAt(index), fly + rollTime).SetEase(Ease.OutQuad)) // 돌지 않고 앉을 각도로만 — Join이면 회전이 끝날 때까지 굴러가기가 밀려 멈칫했다
                    .OnComplete(() => { if (Hidden(items.IndexOf(cargo))) cargo.Visual.gameObject.SetActive(false); });
                return;
            }
            cargo.LandedAt = Time.time + delay + flyDuration;
            t.DOLocalJump(slot, jumpPower, 1, flyDuration).SetDelay(delay)
                .OnComplete(() =>
                {
                    if (Hidden(items.IndexOf(cargo))) cargo.Visual.gameObject.SetActive(false); // 날아가는 모습은 보이고 앉으면 숨김
                    else cargo.Punch(config.LandPunch, config.LandPunchDuration);
                });
            t.DOLocalRotateQuaternion(Quaternion.identity, flyDuration).SetDelay(delay);
        }

        /// <summary>빼낸 화물은 받는 쪽이 옮긴다.</summary>
        public Cargo RemoveAt(int index)
        {
            var cargo = items[index];
            items.RemoveAt(index);
            cargo.SetCut(false);
            cargo.transform.DOKill();
            cargo.Visual.localPosition = Vector3.zero; // 넘침 휘청 · 우겨넣은 기울기 되돌림 (StorageOverflow · Shelf)
            cargo.Visual.localRotation = Quaternion.identity;
            cargo.Visual.gameObject.SetActive(true);

            var duration = Config.ReflowDuration;
            if (FillGapFromTop && index < items.Count)
            {
                var top = items[^1];
                items.RemoveAt(items.Count - 1);
                items.Insert(index, top);
                top.transform.DOKill();
                top.transform.DOLocalMove(slotPosition(index), duration).SetEase(Ease.OutQuad);
                top.transform.DOLocalRotateQuaternion(RotationAt(index), duration);
                if (VisibleMax > 0) top.Visual.gameObject.SetActive(!Hidden(index));
                return cargo;
            }
            for (var i = index; i < items.Count; i++)
            {
                var t = items[i].transform;
                t.DOKill();
                t.localRotation = Quaternion.identity;
                t.DOLocalMove(slotPosition(i), duration).SetEase(Ease.OutQuad);
                if (VisibleMax > 0) items[i].Visual.gameObject.SetActive(!Hidden(i));
            }
            return cargo;
        }
    }
}
