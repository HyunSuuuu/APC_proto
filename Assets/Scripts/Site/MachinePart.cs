using System;
using System.Collections.Generic;
using APC.Characters;
using APC.Interaction;
using APC.Logistics;
using APC.UI;
using APC.Visuals;
using DG.Tweening;
using UnityEngine;

namespace APC.Site
{
    /// <summary>
    /// 설비 부품 (성 맵, 2026-12-24 사용자): 플레이어가 빈손으로 다가가면 머리 위로 들고, 끼울 기계 앞에 서 있으면 뚝딱거려 끼운다.
    /// 드는 동안 상자 · 발판 · 대포는 쓰지 못한다. 숫자 없이 화살표와 기계 옆의 같은 부품 그림으로만 알려 준다.
    /// </summary>
    public sealed class MachinePart : MonoBehaviour
    {
        const float PickReach = 1.6f, FitReach = 5f; // `임시`
        const float FitSeconds = 2f, KnockSeconds = 0.4f;

        static readonly List<MachinePart> All = new();

        /// <summary>플레이어가 들고 있는 부품. 없으면 null.</summary>
        public static MachinePart Held { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            All.Clear();
            Held = null;
        }

        int level;
        Func<Transform> target;
        Action fitted;
        PlayerMover player;
        Interactor hands;
        CarryStack stack;
        CharacterAnimator pose;
        Transform look, ghost;
        Vector3 machineAt;
        float progress, nextKnock;

        /// <param name="level">1 = 톱니바퀴 · 2 = 엔진 · 3 = 로켓.</param>
        /// <param name="target">끼울 기계 — 성이 자라면 자리가 바뀌므로 매번 묻는다.</param>
        public static MachinePart Spawn(Vector3 at, int level, Func<Transform> target, Action fitted)
        {
            var part = new GameObject($"MachinePart_{level}").AddComponent<MachinePart>();
            part.transform.position = at;
            part.level = level;
            part.target = target;
            part.fitted = fitted;
            part.look = Build(level, part.transform);
            part.look.localPosition = Vector3.up * 1.1f;
            part.look.DOLocalMoveY(1.4f, 0.7f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetLink(part.gameObject);
            part.transform.DORotate(new Vector3(0f, 360f, 0f), 4f, RotateMode.FastBeyond360).SetEase(Ease.Linear).SetLoops(-1).SetLink(part.gameObject);
            return part;
        }

        void Awake()
        {
            All.Add(this);
            player = FindFirstObjectByType<PlayerMover>();
            hands = player.GetComponent<Interactor>();
            stack = player.GetComponent<CarryStack>();
            pose = player.GetComponent<CharacterAnimator>();
        }

        /// <summary>디버그 [최종 형태]: 남은 부품을 치운다.</summary>
        internal static void Clear()
        {
            foreach (var part in All) Destroy(part.gameObject);
        }

        void OnDestroy()
        {
            All.Remove(this);
            if (Held == this) Release();
            if (GuideArrow.TutorialTarget == transform) GuideArrow.TutorialTarget = null;
        }

        void Update()
        {
            if (Held != this)
            {
                if (target() is { } home && home.position != machineAt) // 성이 자라 기계가 옮겨졌다 — 건물에 묻히지 않게 새 자리 옆으로
                {
                    if (machineAt != Vector3.zero) transform.position = Staff.ShowWalker.Ground(home.position + home.forward * -6f);
                    machineAt = home.position;
                }
                if (Held == null && All[0] == this) GuideArrow.TutorialTarget = transform;
                if (Held == null && stack.Count.CurrentValue == 0 && hands.enabled && Near(transform.position, PickReach)) PickUp();
                return;
            }
            var machine = target();
            GuideArrow.TutorialTarget = machine;
            if (machine == null) return;
            if (ghost == null) ShowGhost(machine);
            var fitting = Near(machine.position, FitReach) && player.MoveAmount < 0.1f;
            pose.UsePacking = fitting;
            if (!fitting) return;
            progress += Time.deltaTime;
            if (Time.time >= nextKnock)
            {
                nextKnock = Time.time + KnockSeconds;
                look.DOKill(true);
                look.DOPunchScale(look.localScale * 0.25f, 0.25f, 6, 0.5f).SetLink(gameObject);
                CannonShow.Smoke(Vector3.Lerp(player.transform.position, machine.position, 0.5f) + Vector3.up, 0.8f);
            }
            if (progress >= FitSeconds) Fit(machine);
        }

        bool Near(Vector3 at, float reach)
        {
            var d = player.transform.position - at;
            return d.x * d.x + d.z * d.z < reach * reach;
        }

        void PickUp()
        {
            Held = this;
            hands.enabled = false; // 상자 · 발판
            pose.UseCarrying = true;
            transform.DOKill();
            look.DOKill();
            transform.SetParent(player.transform, false);
            transform.localRotation = Quaternion.identity;
            transform.localPosition = Vector3.up * 2.1f;
            look.localPosition = Vector3.up * 0.6f;
            transform.DOPunchScale(Vector3.one * 0.3f, 0.3f, 6, 0.5f).SetLink(gameObject);
        }

        /// <summary>끼울 자리에 같은 부품이 커졌다 작아졌다 한다.</summary>
        void ShowGhost(Transform machine)
        {
            ghost = Build(level, machine);
            ghost.localPosition = Mount(level);
            ghost.DOScale(ghost.localScale * 0.55f, 0.45f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetLink(ghost.gameObject);
        }

        void Fit(Transform machine)
        {
            CannonShow.Smoke(machine.position + Vector3.up * 2f, 3f);
            fitted();
            Destroy(gameObject);
        }

        void Release()
        {
            Held = null;
            if (ghost != null) Destroy(ghost.gameObject);
            GuideArrow.TutorialTarget = null;
            if (player == null) return;
            hands.enabled = true;
            pose.UseCarrying = pose.UsePacking = false;
        }

        // ── 모습 (도형) ───────────────────────────────────────
        // shortcut: 아트 모델이 없어 기본 도형으로 만든다 — 모델이 나오면 Build만 바꿀 것

        static readonly Color Yellow = new(0.98f, 0.8f, 0.36f), Red = new(0.93f, 0.36f, 0.33f), White = new(0.96f, 0.96f, 0.94f), Blue = new(0.3f, 0.62f, 0.93f), Fire = new(1f, 0.55f, 0.15f);

        /// <summary>메인 분류기 몸통에 붙는 자리 (로컬). 카메라가 보는 −x 쪽.</summary>
        public static Vector3 Mount(int level) => level switch
        {
            1 => new Vector3(-1.75f, 1.25f, 0f),
            2 => new Vector3(-2.15f, 1.5f, 1.35f),
            _ => new Vector3(-2.2f, 1.7f, -1.45f),
        };

        public static Transform Build(int level, Transform parent)
        {
            var root = new GameObject("Part").transform;
            root.SetParent(parent, false);
            switch (level)
            {
                case 1: // 톱니바퀴 — 얼굴이 옆(x)을 본다
                    var wheel = new GameObject("Wheel").transform;
                    wheel.SetParent(root, false);
                    Shape(PrimitiveType.Cylinder, wheel, Vector3.zero, new Vector3(1.5f, 0.16f, 1.5f), new Vector3(0f, 0f, 90f), Yellow);
                    Shape(PrimitiveType.Cylinder, wheel, Vector3.zero, new Vector3(0.6f, 0.24f, 0.6f), new Vector3(0f, 0f, 90f), Red);
                    for (var i = 0; i < 8; i++)
                    {
                        var turn = Quaternion.Euler(i * 45f, 0f, 0f);
                        Shape(PrimitiveType.Cube, wheel, turn * Vector3.up * 0.82f, new Vector3(0.3f, 0.36f, 0.34f), turn.eulerAngles, Yellow);
                    }
                    wheel.DOLocalRotate(new Vector3(360f, 0f, 0f), 2f, RotateMode.FastBeyond360).SetEase(Ease.Linear).SetLoops(-1).SetLink(root.gameObject);
                    break;
                case 2: // 굴뚝 엔진 — root 크기는 부르는 쪽이 바꾸므로 안쪽만 들썩인다
                    var engine = new GameObject("Engine").transform;
                    engine.SetParent(root, false);
                    Shape(PrimitiveType.Cube, engine, new Vector3(0f, -0.75f, 0f), new Vector3(1.1f, 1.3f, 1.1f), Vector3.zero, Blue);
                    Shape(PrimitiveType.Cylinder, engine, new Vector3(0f, 0.75f, 0f), new Vector3(0.55f, 0.9f, 0.55f), Vector3.zero, White);
                    Shape(PrimitiveType.Cylinder, engine, new Vector3(0f, 1.65f, 0f), new Vector3(0.8f, 0.14f, 0.8f), Vector3.zero, Red);
                    engine.DOPunchScale(new Vector3(0.08f, -0.08f, 0.08f), 0.5f, 4, 0.5f).SetLoops(-1).SetLink(root.gameObject);
                    break;
                default: // 로켓
                    Shape(PrimitiveType.Cylinder, root, Vector3.zero, new Vector3(0.95f, 1.1f, 0.95f), Vector3.zero, White);
                    Shape(PrimitiveType.Sphere, root, new Vector3(0f, 1.1f, 0f), new Vector3(0.95f, 1.5f, 0.95f), Vector3.zero, Red);
                    Shape(PrimitiveType.Cylinder, root, new Vector3(0f, 0.3f, 0f), new Vector3(1.02f, 0.12f, 1.02f), Vector3.zero, Blue);
                    for (var i = 0; i < 3; i++)
                    {
                        var turn = Quaternion.Euler(0f, i * 120f, 0f);
                        Shape(PrimitiveType.Cube, root, turn * new Vector3(0.55f, -0.8f, 0f), new Vector3(0.5f, 0.7f, 0.12f), turn.eulerAngles, Red);
                    }
                    var flame = Shape(PrimitiveType.Sphere, root, new Vector3(0f, -1.25f, 0f), new Vector3(0.6f, 0.8f, 0.6f), Vector3.zero, Fire);
                    flame.DOScale(new Vector3(0.4f, 1.2f, 0.4f), 0.12f).SetLoops(-1, LoopType.Yoyo).SetLink(root.gameObject);
                    break;
            }
            return root;
        }

        internal static Transform Shape(PrimitiveType type, Transform parent, Vector3 at, Vector3 size, Vector3 euler, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            var body = go.GetComponent<Collider>();
            body.enabled = false; // Destroy는 프레임 끝 — 그 전에 길찾기를 구워도 막지 않게
            Destroy(body);
            var t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = at;
            t.localRotation = Quaternion.Euler(euler);
            t.localScale = size;
            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = CannonShow.Instance.Paint;
            TintedMaterials.Apply(renderer, color);
            return t;
        }
    }
}
