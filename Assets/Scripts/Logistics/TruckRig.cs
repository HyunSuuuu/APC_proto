using System.Collections.Generic;
using UnityEngine;

namespace APC.Logistics
{
    /// <summary>
    /// 트럭 문 · 바퀴 (M36-2 B1): 모델 안에서 이름으로 뒷문(`Left_Door` · `Right_Door`)과 바퀴(`Wheel`)를 찾아 코드로 돌린다.
    /// 색 트럭 15개는 부품 이름 번호가 금색 `*_Truck_Door_Wheel` 클립과 달라 클립을 같이 못 쓴다 → 각도만 그 클립 끝 값에서 가져옴.
    /// 바퀴 = 트럭이 앞뒤로 움직인 거리만큼 로컬 x축으로 굴림. 문 = 주차하면 열고 떠날 때 닫음 (Bay가 `SetDoorsOpen`).
    /// 모델 갈아 끼우기(`SetModel`)도 여기 — 하차 트럭(회사 색 × 단계) · 상차 트럭(일반 갈색 × 단계)이 같이 쓴다 (옛 InboundTruck.SetModel).
    /// </summary>
    public sealed class TruckRig : MonoBehaviour
    {
        [Header("모델 (색 × 트럭 단계, M16-4)")]
        [SerializeField, Tooltip("모델을 갈아 끼울 부모 (자식 모델은 SetModel 때 바뀜)")] Transform modelRoot;
        [SerializeField, Tooltip("갈아 끼운 모델에 입힐 재질 (M_Prop)")] Material modelMaterial;
        [SerializeField, Min(0.1f)] float modelScale = 0.85f;
        [SerializeField, Tooltip("모델 뒷면(짐칸 문)이 놓일 로컬 z — 주차 · 상자 위치 기준")] float backZ = -2.2f;

        [Header("문 · 바퀴 (M36-2)")]
        [SerializeField, Tooltip("문이 열리는 각도 (수직축, 왼 +, 오른 −). Door_Wheel 클립 끝 = 90~100°")] float doorAngle = 95f;
        [SerializeField, Min(0.01f), Tooltip("문 여닫는 시간 (초)")] float doorDuration = 0.5f;
        [SerializeField, Min(0.05f), Tooltip("바퀴 반지름 (m, 모델 크기 1 기준)")] float wheelRadius = 0.35f;

        readonly List<Transform> leftDoors = new();
        readonly List<Transform> rightDoors = new();
        readonly List<Transform> wheels = new();
        readonly List<Quaternion> leftClosed = new();
        readonly List<Quaternion> rightClosed = new();
        readonly List<Quaternion> wheelBase = new();

        Transform model;
        Vector3 lastPosition;
        float wheelAngle;
        float door;       // 0 = 닫힘, 1 = 열림
        float doorTarget;

        /// <summary>모델을 바꿨을 때 (InboundTruck.SetModel · 프리팹 기본 모델). 문은 닫힌 채로.</summary>
        public void Bind(GameObject target)
        {
            leftDoors.Clear(); rightDoors.Clear(); wheels.Clear();
            leftClosed.Clear(); rightClosed.Clear(); wheelBase.Clear();
            model = target != null ? target.transform : null;
            if (model == null) return;
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                var n = t.name;
                if (n.Contains("Left_Door")) { leftDoors.Add(t); leftClosed.Add(t.localRotation); }
                else if (n.Contains("Right_Door")) { rightDoors.Add(t); rightClosed.Add(t.localRotation); }
                else if (n.Contains("Wheel")) { wheels.Add(t); wheelBase.Add(t.localRotation); }
            }
            door = doorTarget = 0f;
            wheelAngle = 0f;
            lastPosition = transform.position;
            ApplyDoors();
        }

        public void SetDoorsOpen(bool open) => doorTarget = open ? 1f : 0f;

        /// <summary>문이 다 열렸다 (Bay가 기다렸다가 하차 · 상차를 시작).</summary>
        public bool DoorsOpen => doorTarget >= 1f && door >= 1f;

        /// <summary>문이 다 닫혔다 (Bay가 기다렸다가 출발).</summary>
        public bool DoorsClosed => doorTarget <= 0f && door <= 0f;

        /// <summary>
        /// 모델을 갈아 끼운다: 크기 `modelScale`, 뒷면(로컬 −z 끝)을 `backZ`에 맞춤 → 모델 길이가 달라도 주차 · 상자 위치는 그대로.
        /// 트럭이 크기 1일 때(생성 직후) 불러야 한다 — 줄 · 주차 연출로 크기 0이 되기 전.
        /// </summary>
        public void SetModel(GameObject prefab)
        {
            if (prefab == null || modelRoot == null) return;
            // 풀 트럭: 한 번 만든 모델은 지우지 않고 켜고 끈다 (매 운행 Destroy · Instantiate가 GC · 끊김)
            if (models.Count == 0)
            {
                for (var i = modelRoot.childCount - 1; i >= 0; i--) Destroy(modelRoot.GetChild(i).gameObject); // 프리팹에 들어 있던 기본 모델
            }
            if (activeModel != null) activeModel.SetActive(false);
            if (!models.TryGetValue(prefab, out activeModel))
            {
                activeModel = CreateModel(prefab);
                models[prefab] = activeModel;
            }
            activeModel.SetActive(true);
            Bind(activeModel);
        }

        readonly Dictionary<GameObject, GameObject> models = new(); // 모델 프리팹 → 이 트럭에 만든 모델
        GameObject activeModel;

        GameObject CreateModel(GameObject prefab)
        {
            var keepScale = transform.localScale;
            transform.localScale = Vector3.one; // 풀에서 크기 0으로 돌아온 트럭이어도 뒷면을 잴 수 있게
            var created = Instantiate(prefab, modelRoot);
            var t = created.transform;
            t.localRotation = prefab.transform.localRotation;
            t.localScale = Vector3.one * modelScale;
            t.localPosition = Vector3.zero;
            var minZ = float.MaxValue;
            foreach (var r in created.GetComponentsInChildren<Renderer>())
            {
                Visuals.PropPalette.Apply(r, modelMaterial, Core.GameManager.Instance.Database.Logistics.LegacyPropMaterial); // 옛 모델이면 옛 팔레트 (M22)
                var b = r.bounds;
                foreach (var x in new[] { b.min.x, b.max.x })
                foreach (var z in new[] { b.min.z, b.max.z })
                    minZ = Mathf.Min(minZ, modelRoot.InverseTransformPoint(new Vector3(x, b.center.y, z)).z);
            }
            foreach (var c in created.GetComponentsInChildren<Collider>()) Destroy(c);
            t.localPosition = new Vector3(0f, 0f, backZ - minZ);
            transform.localScale = keepScale;
            return created;
        }

        void OnEnable() => lastPosition = transform.position;

        void LateUpdate()
        {
            if (model == null) return;
            if (wheels.Count > 0)
            {
                var delta = transform.position - lastPosition;
                var scale = Mathf.Max(0.01f, model.lossyScale.z);
                if (delta.sqrMagnitude < 4f) // 2m 넘게 뛴 프레임 = 풀 · 줄 자리로 순간이동 → 굴리지 않음
                    wheelAngle = Mathf.Repeat(wheelAngle + Vector3.Dot(delta, model.forward) / (wheelRadius * scale) * Mathf.Rad2Deg, 360f);
                var spin = Quaternion.AngleAxis(wheelAngle, Vector3.right);
                for (var i = 0; i < wheels.Count; i++) wheels[i].localRotation = spin * wheelBase[i];
            }
            lastPosition = transform.position;

            if (!Mathf.Approximately(door, doorTarget))
            {
                door = Mathf.MoveTowards(door, doorTarget, Time.deltaTime / doorDuration);
                ApplyDoors();
            }
        }

        void ApplyDoors()
        {
            var a = Mathf.SmoothStep(0f, 1f, door) * doorAngle;
            for (var i = 0; i < leftDoors.Count; i++) leftDoors[i].localRotation = Quaternion.AngleAxis(a, Vector3.up) * leftClosed[i];
            for (var i = 0; i < rightDoors.Count; i++) rightDoors[i].localRotation = Quaternion.AngleAxis(-a, Vector3.up) * rightClosed[i];
        }
    }
}
