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
        /// 착지 = 쏟아진 공처럼 (하차장 구덩이): 가운데 쪽 비탈에 먼저 떨어져 자기 칸까지 데굴데굴 굴러 내려와 멈춘다 (튐 없음).
        /// 공마다 비행 시간 · 높이 · 떨어지는 곳 · 굴러가는 거리가 다르다. 멈춘 뒤엔 움직이지 않음. 끄면 자기 칸에 바로 착지.
        /// </summary>
        public bool RollIn { get; set; }

        /// <summary>굴리는 공 반지름 = 모델 바닥(기준점) ~ 가운데 (하차장 구덩이가 캡슐 크기로 정함). 0이면 굴리지 않고 미끄러짐.</summary>
        public float RollRadius { get; set; }

        const float RollMin = 0.25f; // 굴러 내려오는 거리 (m) — 이 사이에서 무작위, 가운데 칸은 더 짧게 `임시`
        const float RollMax = 1.3f;
        const float RollSlope = 0.55f; // 떨어지는 곳 높이 = 굴러갈 거리 × 이 값 (더미 비탈) `임시`
        const float SlideSeconds = 0.3f;
        const float RollStartSpeed = 6f; // 굴러가기 시작 속도 (m/초) — OutQuint는 처음 속도 = 평균 × 5 `임시`

        Quaternion RotationAt(int index) => SlotRotation != null ? SlotRotation(index) : Quaternion.identity;

        /// <summary>기계가 삼킨다 (성 맵 분류기): 날아 들어가면 안 보이고, 빠질 때 뒤 화물을 당기지 않는다.</summary>
        public bool Swallow { get; set; }

        bool Hidden(int index) => Swallow || VisibleMax > 0 && index >= VisibleMax;

        static CarryConfig Config => GameManager.Instance.Database.Carry;

        public void Add(Cargo cargo) => Add(cargo, Config.JumpPower, Config.FlyDuration);

        /// <summary>튀는 높이 · 비행 시간을 직접 정해 쌓는다 (황금 트럭 금 쏟기).</summary>
        /// <param name="slide">먼저 여기까지 미끄러진 뒤 튄다 (월드, 분류기 미끄럼틀).</param>
        public void Add(Cargo cargo, float jumpPower, float flyDuration, Vector3? slide = null)
        {
            items.Add(cargo);
            cargo.RodeTrain = false; // 새 자리에 놓였으면 다음 길은 다시 기차로
            cargo.District = 0;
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
                // 기준점 = 모델 바닥이라 공 가운데(center)로 굴리고, 매번 기준점 = 가운데 − 회전 × 반지름으로 되돌린다
                var radius = Mathf.Max(0.01f, RollRadius);
                var slotRotation = RotationAt(index);
                var slotCenter = slot + slotRotation * (Vector3.up * RollRadius);
                var touchCenter = slotCenter + inward.normalized * roll + Vector3.up * (roll * RollSlope);
                var path = slotCenter - touchCenter;
                var axis = Vector3.Cross(Vector3.up, path).normalized; // 굴러가는 방향의 오른쪽 축 = 미끄러짐 없는 구름
                var angle = RollRadius > 0f ? path.magnitude / radius * Mathf.Rad2Deg : 0f;
                var touchRotation = Quaternion.AngleAxis(-angle, axis) * slotRotation;
                var touch = touchCenter - touchRotation * (Vector3.up * RollRadius);
                var fly = flyDuration * UnityEngine.Random.Range(0.8f, 1.25f);
                var rollTime = 5f * path.magnitude / RollStartSpeed + 0.1f;
                cargo.LandedAt = Time.time + fly + rollTime;
                DOTween.Sequence().SetTarget(t)
                    .Append(t.DOLocalJump(touch, jumpPower * UnityEngine.Random.Range(0.6f, 1.4f), 1, fly).SetEase(Ease.Linear))
                    .Join(t.DOLocalRotateQuaternion(touchRotation, fly).SetEase(Ease.OutQuad)) // 날아오는 동안 굴러가기 시작할 각도로만
                    .Append(DOTween.To(() => 0f, k =>
                    {
                        var rotation = Quaternion.AngleAxis(-angle * (1f - k), axis) * slotRotation;
                        t.localRotation = rotation;
                        t.localPosition = Vector3.Lerp(touchCenter, slotCenter, k) - rotation * (Vector3.up * RollRadius);
                    }, 1f, rollTime).SetEase(Ease.OutQuint)) // 굴러간 거리만큼 돎 — 속도가 줄면 도는 것도 같이 줄어듦
                    .OnComplete(() => { if (Hidden(items.IndexOf(cargo))) cargo.Visual.gameObject.SetActive(false); });
                return;
            }
            cargo.LandedAt = Time.time + flyDuration + (slide != null ? SlideSeconds : 0f);
            if (slide != null) t.DOMove(slide.Value, SlideSeconds).SetEase(Ease.InQuad).OnComplete(Jump);
            else Jump();
            t.DOLocalRotateQuaternion(Quaternion.identity, flyDuration);

            void Jump() => t.DOLocalJump(slot, jumpPower, 1, flyDuration)
                .OnComplete(() =>
                {
                    if (Hidden(items.IndexOf(cargo))) cargo.Visual.gameObject.SetActive(false); // 날아가는 모습은 보이고 앉으면 숨김
                    else cargo.Punch(config.LandPunch, config.LandPunchDuration);
                });
        }

        /// <summary>칸 자리가 바뀜 (상자 크기 배율, CargoPool) — 모두 새 자리로 바로 옮긴다. 놓인 크기(선반 0.8)는 root 크기 트윈째 끊기므로 scale로 맞춘다.</summary>
        internal void Relayout(float scale = 1f)
        {
            for (var i = 0; i < items.Count; i++)
            {
                var t = items[i].transform;
                t.DOKill();
                t.localPosition = slotPosition(i);
                t.localRotation = RotationAt(i);
                t.localScale = Vector3.one * scale;
                items[i].LandedAt = Mathf.Min(items[i].LandedAt, Time.time);
                items[i].Visual.gameObject.SetActive(!Hidden(i));
            }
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

            if (Swallow) return cargo;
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
