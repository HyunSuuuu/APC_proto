using System.Collections.Generic;
using APC.Core;
using DG.Tweening;
using UnityEngine;

namespace APC.Logistics
{
    /// <summary>넘침을 지켜볼 상자 보관 오브젝트 (파레트 = SharedStorage, 선반 = Shelf).</summary>
    public interface IOverflowStorage
    {
        int Stored { get; }
        int Capacity { get; }

        /// <summary>쌓인 상자 (읽기만, 파레트 휘청용).</summary>
        List<Cargo> Items { get; }

        /// <summary>쌓인 상자를 모두 빼서 into에 담는다 (Release는 받는 쪽).</summary>
        void DumpAll(List<Cargo> into);
    }

    /// <summary>
    /// 상자 보관 오브젝트의 넘침 (2026-12-09 `임시`): `OverflowWarnRatio`(90%) 차면 경고 — 파레트는 상자 더미가 휘청(밑은 조금 · 위로 갈수록 크게),
    /// 선반은 떨리며 부풀었다 줄었다 (곧 터질 듯, 가득 찬 시간이 길수록 빠르고 크게).
    /// 가득 찬 채 `OverflowBurstDelay`(5초) 지나면 파레트 상자는 한쪽으로 넘어지고, 선반은 연기와 함께 터진다 → 상자는 모두 사라진다.
    /// 덜 차면 시간은 처음부터. SharedStorage · Shelf가 Awake에서 붙인다.
    /// </summary>
    public sealed class StorageOverflow : MonoBehaviour
    {
        const float VanishDelay = 1.6f; // 흩어진 상자가 사라지기 시작할 때 (초)
        const float SmokeEmitTime = 1.2f;

        /// <summary>보관 수량 글자를 카메라 쪽으로 당기는 거리 (m, 2026-12-09 `임시`) — Billboard.PullToCamera.</summary>
        public const float LabelPull = 4f;

        static readonly List<Cargo> Dumped = new(); // 메인 스레드 · 재진입 없음

        IOverflowStorage storage;
        Transform pileRoot; // 파레트: 휘청이는 상자 더미 뿌리
        bool isShelf;
        bool warning;
        Transform[] shakers; // 선반: 상자 뿌리 + 선반 모델 (뿌리는 배치가 옮기므로 안 건드림)
        Vector3[] shakerPositions;
        Vector3[] shakerScales;
        float fullFor;
        float phase;

        /// <summary>가득 찬 채 지난 시간 (초).</summary>
        public float FullFor => fullFor;

        public static StorageOverflow Attach(GameObject go, IOverflowStorage storage, Transform pileRoot, bool isShelf)
        {
            var overflow = go.AddComponent<StorageOverflow>();
            overflow.storage = storage;
            overflow.pileRoot = pileRoot != null ? pileRoot : go.transform;
            overflow.isShelf = isShelf;
            overflow.phase = Random.value * 10f; // 여러 더미가 같이 흔들리지 않게
            if (isShelf)
            {
                var models = go.GetComponentsInChildren<ShelfModel>(true);
                overflow.shakers = new Transform[models.Length + 1];
                overflow.shakers[0] = overflow.pileRoot;
                for (var i = 0; i < models.Length; i++) overflow.shakers[i + 1] = models[i].transform;
                overflow.shakerPositions = new Vector3[overflow.shakers.Length];
                overflow.shakerScales = new Vector3[overflow.shakers.Length];
            }
            return overflow;
        }

        void OnDisable() => StopWarning();

        void Update()
        {
            var capacity = storage.Capacity;
            if (capacity <= 0) return;
            var config = GameManager.Instance.Database.Logistics;
            var stored = storage.Stored;
            fullFor = stored >= capacity ? fullFor + Time.deltaTime : 0f;
            if (fullFor >= config.OverflowBurstDelay)
            {
                Burst();
                return;
            }
            var fill = (float)stored / capacity;
            if (fill >= config.OverflowWarnRatio) Warn(Mathf.InverseLerp(config.OverflowWarnRatio, 1f, fill) + fullFor / config.OverflowBurstDelay);
            else StopWarning();
        }

        /// <param name="strength">0 = 막 90% · 1 = 가득 · 2 = 곧 터짐</param>
        void Warn(float strength)
        {
            if (!warning)
            {
                warning = true;
                if (isShelf)
                {
                    for (var i = 0; i < shakers.Length; i++)
                    {
                        shakerPositions[i] = shakers[i].localPosition;
                        shakerScales[i] = shakers[i].localScale;
                    }
                }
            }
            if (isShelf) Bulge(strength);
            else Sway(strength);
        }

        // 선반: 떨림 + 부풀었다 줄었다 (꽉 차서 터지려는 모양)
        void Bulge(float strength)
        {
            if (Time.timeScale <= 0f) return; // 멈춘 동안(배치 화면)은 그대로
            var amp = 0.015f + 0.025f * strength;
            var jitter = new Vector3(Random.Range(-amp, amp), 0f, Random.Range(-amp, amp));
            var pulse = 0.5f + 0.5f * Mathf.Sin((Time.time + phase) * (8f + 10f * strength));
            var swell = (0.02f + 0.05f * strength) * pulse;
            var scale = new Vector3(1f + swell, 1f + swell * 0.5f, 1f + swell);
            for (var i = 0; i < shakers.Length; i++)
            {
                shakers[i].localPosition = shakerPositions[i] + jitter;
                shakers[i].localScale = Vector3.Scale(shakerScales[i], scale);
            }
        }

        // 파레트: 상자마다 겉모습(Visual)만 옆으로 — 높이 비율²만큼, 위일수록 늦게 따라와 휘청 (CarryStack 휘어짐과 같은 방식)
        void Sway(float strength)
        {
            var items = storage.Items;
            var top = 0f;
            foreach (var cargo in items) top = Mathf.Max(top, cargo.transform.localPosition.y);
            if (top < 0.01f) return;
            var reach = 0.3f + 0.7f * strength; // 맨 위 상자가 움직이는 폭 (m)
            var t = (Time.time + phase) * (2f + strength);
            foreach (var cargo in items)
            {
                var h = Mathf.Clamp01(cargo.transform.localPosition.y / top);
                var k = h * h * reach;
                var lag = h * 0.8f;
                cargo.Visual.localPosition = new Vector3(Mathf.Sin(t - lag) * k, 0f, Mathf.Sin(t * 1.3f - lag) * k * 0.6f);
            }
        }

        void StopWarning()
        {
            if (!warning) return;
            warning = false;
            if (!isShelf)
            {
                foreach (var cargo in storage.Items) cargo.Visual.localPosition = Vector3.zero;
                return;
            }
            for (var i = 0; i < shakers.Length; i++)
            {
                shakers[i].localPosition = shakerPositions[i];
                shakers[i].localScale = shakerScales[i];
            }
        }

        void Burst()
        {
            StopWarning();
            fullFor = 0f;
            Dumped.Clear();
            storage.DumpAll(Dumped);

            var center = isShelf ? transform.position : pileRoot.position;
            var fall = Random.insideUnitCircle.normalized;
            var fallDir = new Vector3(fall.x, 0f, fall.y);
            var fallAxis = Vector3.Cross(Vector3.up, fallDir);
            foreach (var cargo in Dumped)
            {
                var t = cargo.transform;
                t.DOKill();
                t.SetParent(null, true);
                Vector3 target;
                float jump, duration;
                Quaternion landRotation;
                if (isShelf)
                {
                    // 터짐: 사방으로 튕겨 나감
                    var d = Random.insideUnitCircle.normalized * Random.Range(1.5f, 3.5f);
                    target = center + new Vector3(d.x, 0f, d.y);
                    jump = Random.Range(1.5f, 3f);
                    duration = Random.Range(0.6f, 0.9f);
                    landRotation = Random.rotation;
                }
                else
                {
                    // 넘어짐: 높이 있던 상자일수록 쓰러지는 쪽으로 멀리 (더미가 통째로 눕는 모양)
                    var height = Mathf.Max(0f, t.position.y - center.y);
                    var side = Random.insideUnitCircle * 0.4f;
                    target = center + fallDir * (height + Random.Range(0.2f, 0.8f)) + new Vector3(side.x, 0f, side.y);
                    jump = 0.3f;
                    duration = 0.45f + height * 0.03f;
                    landRotation = Quaternion.AngleAxis(90f + Random.Range(-25f, 25f), fallAxis) * t.rotation;
                }
                target.y = center.y;
                t.DOJump(target, jump, 1, duration);
                t.DORotateQuaternion(landRotation, duration);
                t.DOScale(0f, 0.3f).SetDelay(VanishDelay + duration).OnComplete(cargo.Release);
            }
            Dumped.Clear();

            if (isShelf) Explode();
        }

        void Explode()
        {
            transform.DOKill(true);
            transform.DOPunchScale(Vector3.one * 0.3f, 0.5f, 8, 0.6f).SetLink(gameObject);
            var prefab = GameManager.Instance.Database.Logistics.OverflowSmoke;
            if (prefab == null) return;
            var smoke = Instantiate(prefab, transform.position + Vector3.up, Quaternion.identity);
            smoke.transform.localScale = Vector3.one * 3f;
            if (smoke.TryGetComponent<ParticleSystem>(out var puff)) puff.Emit(25); // 작업 구름은 초당 22개라 터지는 순간 한 번에 뭉게
            DOVirtual.DelayedCall(SmokeEmitTime, () =>
            {
                foreach (var ps in smoke.GetComponentsInChildren<ParticleSystem>()) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }).SetLink(smoke);
            Destroy(smoke, SmokeEmitTime + 4f);
        }
    }
}
