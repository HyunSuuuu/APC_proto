using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Pool;

[assembly: InternalsVisibleTo("Assembly-CSharp-Editor")] // 자가 점검(VfxPoolSelfTest)만 Tick · 정리를 부른다

namespace APC.Vfx
{
    /// <summary>
    /// 한 번 터지는 파티클 이펙트 풀 (2026-12-17). 부르는 쪽은 `VfxPool.Play(프리팹, 위치)` 한 줄 — 다 사라지면 스스로 풀로 돌아간다.
    /// 게임 코드를 모른다(자체 어셈블리 `APC.Vfx`, 참조 없음): 보여도 되는 자리인지는 게임이 <see cref="CanShow"/>로 넣어 준다.
    /// 씬에 두지 않는다 — 처음 쓸 때 지금 씬에 생기고 씬과 같이 사라진다 (`TruckPool`과 같은 모양). 대상을 따라다니는 이펙트는 다루지 않는다.
    /// </summary>
    public sealed class VfxPool : MonoBehaviour
    {
        internal const int MaxPerPrefab = 16; // 임시 — 한 프리팹이 동시에 떠 있는 최대. 넘으면 새 것을 건너뛴다

        sealed class Pool
        {
            public ObjectPool<ParticleSystem> items;
            public bool loops; // 자식까지 하나라도 Looping이면 emitTime 없이는 안 끝난다
        }

        struct Live
        {
            public ParticleSystem ps;
            public Pool pool;
            public float stopAt; // 이 시각(Time.time)에 그만 뿜기, 0 = 프리팹대로
        }

        static VfxPool instance;

        /// <summary>(위치, 줌아웃에도 보일 큰 이펙트인가) → 터뜨려도 되나. 게임이 넣는다(`CameraRig`: 화면 밖이면 false, 줌아웃이면 큰 것만). null이면 늘 터뜨린다.</summary>
        public static Func<Vector3, bool, bool> CanShow;

        /// <summary>감시용 (성능 패널): 지금 떠 있는 수 · 지금까지 만든 수 · 최대 수에 막혀 건너뛴 수. Play를 계속 하는데 만든 수만 오르면 풀이 안 도는 것.</summary>
        public static int Active => instance != null ? instance.live.Count : 0;
        public static int Created { get; private set; }
        public static int Capped { get; private set; }

        readonly Dictionary<ParticleSystem, Pool> pools = new();
        readonly List<Live> live = new();
        Transform stash; // 꺼진 부모 — 여기서 만들면 Play On Awake가 원점에서 먼저 터지지 않는다

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void ResetStatics()
        {
            instance = null;
            CanShow = null;
            Created = 0;
            Capped = 0;
        }

        static VfxPool Instance
        {
            get
            {
                if (instance != null) return instance;
                var go = new GameObject("VfxPool");
                if (!Application.isPlaying) go.hideFlags = HideFlags.HideAndDontSave; // 에디터 자가 점검이 씬에 남지 않게
                instance = go.AddComponent<VfxPool>();
                instance.stash = new GameObject("Stash").transform;
                instance.stash.gameObject.hideFlags = go.hideFlags;
                instance.stash.gameObject.SetActive(false);
                instance.stash.SetParent(go.transform, false);
                return instance;
            }
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        void Update() => Tick(Time.time);

        /// <summary>
        /// 한 번 터뜨린다. scale = 프리팹 크기에 곱할 배율, burst = 켜자마자 더 뿜는 수(본체만), emitTime = 이 초 뒤 그만 뿜기(자식 포함).
        /// showZoomedOut = 줌아웃해도 보일 큰 이펙트(선반 터짐 연기 등). Looping 파티클은 emitTime을 꼭 줘야 끝난다.
        /// 안 보이는 자리 · 최대 수 · emitTime 없는 Looping이면 터뜨리지 않고 false.
        /// </summary>
        public static bool Play(ParticleSystem prefab, Vector3 position, float scale = 1f, int burst = 0, float emitTime = 0f, bool showZoomedOut = false)
        {
            if (prefab == null) return false;
            if (CanShow != null && !CanShow(position, showZoomedOut)) return false;
            var self = Instance;
            var pool = self.PoolFor(prefab);
            if (pool.loops && emitTime <= 0f)
            {
                Debug.LogError($"[VfxPool] {prefab.name}은 Looping 파티클이라 emitTime 없이는 끝나지 않습니다 — 건너뜀.", prefab);
                return false;
            }
            if (pool.items.CountActive >= MaxPerPrefab)
            {
                Capped++;
                return false;
            }

            var ps = pool.items.Get();
            var t = ps.transform;
            var source = prefab.transform;
            t.SetPositionAndRotation(position, source.rotation);
            t.localScale = source.localScale * scale;
            ps.gameObject.SetActive(true); // Play On Awake면 여기서 시작
            ps.Play(true);
            if (burst > 0) ps.Emit(burst);
            self.live.Add(new Live { ps = ps, pool = pool, stopAt = emitTime > 0f ? Time.time + emitTime : 0f });
            return true;
        }

        /// <summary>emitTime이 지난 것은 그만 뿜게 하고, 다 사라진 것(자식 포함)은 풀로 돌려준다.</summary>
        internal static void Tick(float now)
        {
            if (instance == null) return;
            var live = instance.live;
            for (var i = live.Count - 1; i >= 0; i--)
            {
                var item = live[i];
                if (item.ps == null) // 누가 지웠다 — 풀에 못 돌려주니 목록에서만 뺀다
                {
                    RemoveAt(live, i);
                    continue;
                }
                if (item.stopAt > 0f && now >= item.stopAt)
                {
                    item.ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    item.stopAt = 0f;
                    live[i] = item;
                }
                if (item.ps.IsAlive(true)) continue;
                item.pool.items.Release(item.ps);
                RemoveAt(live, i);
            }
        }

        /// <summary>자가 점검 끝에 부른다: 풀 오브젝트를 지우고 정적 값을 처음으로.</summary>
        internal static void DestroyForTest()
        {
            if (instance != null) DestroyImmediate(instance.gameObject);
            ResetStatics();
        }

        // 순서는 상관없으니 맨 뒤 것을 옮겨 와 지운다 (뒤에서부터 돌고 있어 건너뛰는 항목 없음)
        static void RemoveAt(List<Live> list, int index)
        {
            var last = list.Count - 1;
            list[index] = list[last];
            list.RemoveAt(last);
        }

        Pool PoolFor(ParticleSystem prefab)
        {
            if (pools.TryGetValue(prefab, out var pool)) return pool;
            var loops = false;
            foreach (var system in prefab.GetComponentsInChildren<ParticleSystem>(true)) loops |= system.main.loop; // 프리팹마다 한 번
            pool = new Pool
            {
                loops = loops,
                items = new ObjectPool<ParticleSystem>(
                    () => Create(prefab),
                    actionOnRelease: ps =>
                    {
                        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                        ps.gameObject.SetActive(false);
                    },
                    actionOnDestroy: ps => Destroy(ps.gameObject),
                    collectionCheck: false,
                    maxSize: MaxPerPrefab),
            };
            pools.Add(prefab, pool);
            return pool;
        }

        ParticleSystem Create(ParticleSystem prefab)
        {
            Created++;
            var ps = Instantiate(prefab, stash);
            ps.gameObject.hideFlags = gameObject.hideFlags;
            ps.gameObject.SetActive(false);
            ps.transform.SetParent(transform, false);
            return ps;
        }
    }
}
