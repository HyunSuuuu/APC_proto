using System;
using APC.Data;
using R3;

namespace APC.Core
{
    /// <summary>업그레이드 종류 (GDD 5.1 · 14.2).</summary>
    public enum PlayerUpgradeKind
    {
        /// <summary>적재량 1~5단계 (손으로 드는 상자 수, M33-2). 옛: 적재 도구(구루마 · 롤테이너, M32-1에서 카트 삭제).</summary>
        Carry,

        /// <summary>이동 속도 1~5단계 (M33-2).</summary>
        MoveSpeed,

        /// <summary>상차 트럭 단계 (M46-5). 단계 0 = 아직 안 삼.</summary>
        Truck,

        /// <summary>사장 작업 속도 1~5단계 (M46-7): 손작업(옮기기 · 분류 · 수리) 배수.</summary>
        WorkSpeed,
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
        readonly ReactiveProperty<int> workStep = new(0);

        public PlayerUpgrades(PlayerConfig config, Wallet wallet, LevelProgress level)
        {
            this.config = config;
            this.wallet = wallet;
            this.level = level;
        }

        public ReadOnlyReactiveProperty<int> CarryStep => carryStep;
        public ReadOnlyReactiveProperty<int> SpeedStep => speedStep;

        public ReadOnlyReactiveProperty<int> WorkStep => workStep;

        /// <summary>지금 손작업 배수 (1 = 기본, M46-7).</summary>
        public float WorkSpeed => workStep.Value == 0 ? 1f : config.WorkSteps[workStep.Value - 1].value;

        /// <summary>상차 트럭 단계 0 ~ 4 (0 = 아직 안 삼, M46-5).</summary>
        public ReadOnlyReactiveProperty<int> TruckStep => truckStep;

        /// <summary>지금 최대 적재 수.</summary>
        public int Capacity => carryStep.Value == 0 ? config.MaxCarry : (int)config.CarrySteps[carryStep.Value - 1].value;

        /// <summary>지금 이동 속도 (m/s).</summary>
        public float MoveSpeed => speedStep.Value == 0 ? config.MoveSpeed : config.SpeedSteps[speedStep.Value - 1].value;

        /// <summary>그 종류의 이름 · 값 (단계 0 = 기본). 팝업 표시용.</summary>
        public string CurrentName(PlayerUpgradeKind kind)
        {
            var step = Step(kind).Value;
            if (step > 0) return Steps(kind)[step - 1].name;
            return kind switch { PlayerUpgradeKind.Carry => "기본", PlayerUpgradeKind.Truck => "없음", PlayerUpgradeKind.WorkSpeed => "기본", _ => "기본 속도" };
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
            PlayerUpgradeKind.WorkSpeed => config.WorkSteps,
            _ => config.SpeedSteps,
        };

        ReactiveProperty<int> Step(PlayerUpgradeKind kind) => kind switch
        {
            PlayerUpgradeKind.Carry => carryStep,
            PlayerUpgradeKind.Truck => truckStep,
            PlayerUpgradeKind.WorkSpeed => workStep,
            _ => speedStep,
        };

        /// <summary>세이브 불러오기 (M31-9): 적재 · 이동 속도 · 트럭 단계를 바로 넣는다 (돈 · 연출 없음).</summary>
        public void Restore(int carry, int speed, int truck, int work)
        {
            workStep.Value = System.Math.Max(0, work);
            carryStep.Value = System.Math.Max(0, carry);
            speedStep.Value = System.Math.Max(0, speed);
            truckStep.Value = System.Math.Max(0, truck);
        }

        public void Dispose()
        {
            carryStep.Dispose();
            speedStep.Dispose();
            truckStep.Dispose();
            workStep.Dispose();
        }
    }
}
