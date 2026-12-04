using System.Collections.Generic;
using APC.Core;
using UnityEngine;

namespace APC.Logistics
{
    /// <summary>
    /// 컨베이어 합류 · 분리 지점 (GDD 7.10a, M40). 벨트 구간(`ConveyorBelt`)의 End이자 Start — 들어온 상자를 멈추지 않고 나가는 구간 첫 칸에 바로 넘긴다.
    /// 합류 = 들어옴 2~3 · 나감 1 (오래 기다린 줄부터 번갈아), 분리 = 들어옴 1 · 나감 2~3 (`PickOutput`). 나갈 줄이 없으면 들어오는 줄이 지점 앞에서 줄지어 멈춘다.
    /// </summary>
    public sealed class BeltJunction : MonoBehaviour, IBeltStart, IBeltEnd
    {
        /// <summary>한 지점에 들어오는 줄 · 나가는 줄 최대 수 (T · + 모양, 사용자 2026-12-04).</summary>
        public const int MaxLines = 3;

        static readonly List<BeltJunction> Registered = new();

        public static IReadOnlyList<BeltJunction> All => Registered;

        readonly List<ConveyorBelt> inputs = new();
        readonly List<ConveyorBelt> outputs = new();
        readonly Dictionary<ConveyorBelt, float> lastServed = new(); // 들어오는 줄마다 마지막으로 받은 시각 (합류 번갈아)
        int nextOutput; // 분리: 같은 조건이면 번갈아

        public IReadOnlyList<ConveyorBelt> Inputs => inputs;
        public IReadOnlyList<ConveyorBelt> Outputs => outputs;
        public bool IsMerge => inputs.Count > 1;
        public bool IsSplit => outputs.Count > 1;

        /// <summary>설치비 (지점이 새로 생길 때, 철거 환불 기준 — GDD 7.10a).</summary>
        public int Cost { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Registered.Clear();

        void OnEnable() => Registered.Add(this);

        void OnDisable() => Registered.Remove(this);

        /// <summary>지점을 만든다 (바닥 점). shortcut: 모양은 벨트 색 사각판 — T · + 모델이 오면 교체 (M40-8).</summary>
        public static BeltJunction Create(Vector3 point)
        {
            var junction = new GameObject("BeltJunction").AddComponent<BeltJunction>();
            junction.transform.position = new Vector3(point.x, 0f, point.z);
            var config = GameManager.Instance.Database.Logistics;
            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(plate.GetComponent<Collider>());
            plate.name = "JunctionPlate";
            plate.transform.SetParent(junction.transform, false);
            var width = ConveyorBelt.Width;
            plate.transform.localPosition = Vector3.up * (config.BeltHeight * 0.5f + 0.01f);
            plate.transform.localScale = new Vector3(width, config.BeltHeight, width);
            if (config.BeltMaterial != null) plate.GetComponent<Renderer>().sharedMaterial = config.BeltMaterial;
            return junction;
        }

        /// <summary>구간이 이 지점에서 끝나거나(들어옴) 시작하면(나감) 붙인다 — ConveyorBelt.Create가 부른다.</summary>
        internal void Attach(ConveyorBelt belt)
        {
            if ((Object)belt.End == this && !inputs.Contains(belt)) inputs.Add(belt);
            if ((Object)belt.Start == this && !outputs.Contains(belt)) outputs.Add(belt);
        }

        internal void Detach(ConveyorBelt belt)
        {
            inputs.Remove(belt);
            outputs.Remove(belt);
            lastServed.Remove(belt);
        }

        // ── End (들어오는 줄 쪽) ─────────────────────────────

        /// <summary>이 상자를 보내도 되는가 = 나가는 줄 중 하나라도 그 끝이 원함 (하차 팔레트가 벨트에 올리기 전에 묻는다).</summary>
        public bool Wants(Cargo cargo)
        {
            foreach (var output in outputs)
            {
                if (output != null && (output.End as Object) != null && output.End.Wants(cargo)) return true;
            }
            return false;
        }

        /// <summary>맨 앞 상자를 지금 넘길 수 있는가: 넘길 줄이 있고, 합류면 이 상자의 줄 차례.</summary>
        public bool CanTakeFromBelt(Cargo cargo) => PickOutput(cargo) != null && IsTurnOf(cargo);

        public void ReceiveFromBelt(Cargo cargo)
        {
            var output = PickOutput(cargo);
            if (output == null) return;
            foreach (var input in inputs)
            {
                if (input != null && input.Arrived == cargo) lastServed[input] = Time.time;
            }
            output.PushFromStart(cargo);
            nextOutput = (outputs.IndexOf(output) + 1) % Mathf.Max(1, outputs.Count);
        }

        /// <summary>합류 차례: 지점에 닿아 기다리는 줄 중 가장 오래 못 받은 줄의 맨 앞 상자인가 (사용자: 번갈아 하나씩).</summary>
        bool IsTurnOf(Cargo cargo)
        {
            ConveyorBelt turn = null;
            var oldest = float.MaxValue;
            foreach (var input in inputs)
            {
                if (input == null || input.Arrived == null) continue;
                var served = lastServed.TryGetValue(input, out var t) ? t : float.MinValue;
                if (served >= oldest) continue;
                oldest = served;
                turn = input;
            }
            return turn != null && turn.Arrived == cargo;
        }

        /// <summary>
        /// 이 상자를 보낼 나가는 줄: 첫 칸이 비었고 그 끝이 원하는 줄 중 `nextOutput`부터 첫 번째 (M40-1 — 분리 '빈자리 많은 쪽'은 M40-4).
        /// </summary>
        ConveyorBelt PickOutput(Cargo cargo)
        {
            var count = outputs.Count;
            for (var k = 0; k < count; k++)
            {
                var output = outputs[(nextOutput + k) % count];
                if (output == null || !output.ReadyToFeed || (output.End as Object) == null) continue;
                if (count > 1 && !output.End.Wants(cargo)) continue; // 분리: 그 끝이 못 받는 줄은 건너뜀
                return output;
            }
            return null;
        }

        // ── Start (나가는 줄 쪽) ─────────────────────────────

        /// <summary>지점은 들어온 상자를 바로 넘기므로(ReceiveFromBelt) 따로 꺼내 주지 않는다.</summary>
        public Cargo TakeForBelt(IBeltEnd end) => null;

        /// <summary>철거로 나가는 줄 위 상자를 되돌릴 때: 들어오는 줄을 거슬러 처음 하차 팔레트로 (없으면 없앰).</summary>
        public void ReturnFromBelt(Cargo cargo)
        {
            foreach (var input in inputs)
            {
                if (input == null || (input.Start as Object) == null) continue;
                input.Start.ReturnFromBelt(cargo);
                return;
            }
            cargo.Release();
        }
    }
}
