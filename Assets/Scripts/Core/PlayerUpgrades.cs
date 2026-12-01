using System;
using APC.Data;
using R3;

namespace APC.Core
{
    /// <summary>업그레이드 종류 (GDD 5.1 · 14.2).</summary>
    public enum PlayerUpgradeKind
    {
        /// <summary>플레이어 강화 1~5단계 (M32-1): 단계마다 최대 적재 수 · 이동 속도가 같이 오른다. 옛: 적재 도구(구루마 · 롤테이너).</summary>
        Carry,

        /// <summary>옛 이동 속도 강화 — M32-1부터 안 씀 (Carry가 속도도 올림).</summary>
        MoveSpeed,

        /// <summary>하차 트럭 단계 (B책상, GDD 7.1). 단계 0 = 1단계(10개).</summary>
        Truck,
    }

    /// <summary>
    /// 플레이어 업그레이드 단계 (사무실 업그레이드 책상, GDD 5.1 · 9.4). 단계 0 = 기본값(PlayerConfig).
    /// 다음 단계는 레벨(= 누적 번 돈 단계, M23-4)이 되고 **보유 재화**가 충분할 때만 산다 (저금통 돈은 못 씀).
    /// </summary>
    public sealed class PlayerUpgrades : IDisposable
    {
        readonly PlayerConfig config;
        readonly Wallet wallet;
        readonly LevelProgress level;
        readonly ReactiveProperty<int> carryStep = new(0);
        readonly ReactiveProperty<int> speedStep = new(0);
        readonly ReactiveProperty<int> truckStep = new(0);

        public PlayerUpgrades(PlayerConfig config, Wallet wallet, LevelProgress level)
        {
            this.config = config;
            this.wallet = wallet;
            this.level = level;
        }

        public ReadOnlyReactiveProperty<int> CarryStep => carryStep;
        public ReadOnlyReactiveProperty<int> SpeedStep => speedStep;

        /// <summary>하차 트럭 단계 0 · 1 · 2 (= 1 · 2 · 3단계). 새로 도착하는 트럭부터 (StockBalancer).</summary>
        public ReadOnlyReactiveProperty<int> TruckStep => truckStep;

        /// <summary>지금 최대 적재 수.</summary>
        public int Capacity => carryStep.Value == 0 ? config.MaxCarry : (int)config.CarrySteps[carryStep.Value - 1].value;

        /// <summary>지금 이동 속도 (m/s) — 플레이어 강화 단계의 speed (M32-1). 단계 0이거나 speed가 0이면 기본.</summary>
        public float MoveSpeed => carryStep.Value > 0 && config.CarrySteps[carryStep.Value - 1].speed > 0f ? config.CarrySteps[carryStep.Value - 1].speed : config.MoveSpeed;

        /// <summary>그 종류의 이름 · 값 (단계 0 = 기본). 팝업 표시용.</summary>
        public string CurrentName(PlayerUpgradeKind kind)
        {
            var step = Step(kind).Value;
            if (step > 0) return Steps(kind)[step - 1].name;
            return kind switch { PlayerUpgradeKind.Carry => "기본", PlayerUpgradeKind.Truck => "1단계", _ => "기본 속도" };
        }

        /// <summary>다음 단계. 없으면(최대) false.</summary>
        public bool TryGetNext(PlayerUpgradeKind kind, out PlayerUpgradeStep next)
        {
            var steps = Steps(kind);
            var step = Step(kind).Value;
            next = step < steps.Length ? steps[step] : default;
            return step < steps.Length;
        }

        /// <summary>다음 단계가 있고, 레벨이 됐고, 보유 재화가 충분한가.</summary>
        public bool CanBuy(PlayerUpgradeKind kind)
            => TryGetNext(kind, out var next) && level.Level.CurrentValue >= next.unlockLevel && wallet.Cash.CurrentValue >= next.cost;

        public bool TryBuy(PlayerUpgradeKind kind)
        {
            if (!CanBuy(kind)) return false;
            TryGetNext(kind, out var next);
            if (!wallet.TrySpend(next.cost)) return false;
            Step(kind).Value++;
            return true;
        }

        PlayerUpgradeStep[] Steps(PlayerUpgradeKind kind) => kind switch
        {
            PlayerUpgradeKind.Carry => config.CarrySteps,
            PlayerUpgradeKind.Truck => config.TruckSteps,
            _ => config.SpeedSteps,
        };

        ReactiveProperty<int> Step(PlayerUpgradeKind kind) => kind switch
        {
            PlayerUpgradeKind.Carry => carryStep,
            PlayerUpgradeKind.Truck => truckStep,
            _ => speedStep,
        };

        /// <summary>세이브 불러오기 (M31-9): 적재 · 이동 속도 · 트럭 단계를 바로 넣는다 (돈 · 연출 없음).</summary>
        public void Restore(int carry, int speed, int truck)
        {
            carryStep.Value = System.Math.Max(0, carry);
            speedStep.Value = System.Math.Max(0, speed);
            truckStep.Value = System.Math.Max(0, truck);
        }

        public void Dispose()
        {
            carryStep.Dispose();
            speedStep.Dispose();
            truckStep.Dispose();
        }
    }
}
