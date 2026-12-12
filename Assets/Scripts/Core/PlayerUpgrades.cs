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

        /// <summary>가진 상차 트럭 수 합계 (0 = 아직 안 삼). 2026-12-12: 옛 '공용 트럭 단계'에서 바뀜 — 대수 · 단계는 색마다 (`TruckCount` · `TruckStage`).</summary>
        public ReadOnlyReactiveProperty<int> TruckStep => truckStep;

        // ── 상차 트럭: 색(Database.Companies 순서)마다 대수 · 단계 (2026-12-12 사용자: 구매와 업그레이드 분리) ──
        int[] truckCounts = Array.Empty<int>();
        int[] truckStages = Array.Empty<int>();
        readonly ReactiveProperty<int> trucksVersion = new(0);

        /// <summary>어느 색이든 대수 · 단계가 바뀔 때마다 오른다 (트럭 탭 다시 그림).</summary>
        public ReadOnlyReactiveProperty<int> TrucksChanged => trucksVersion;

        /// <summary>그 색 트럭 대수.</summary>
        public int TruckCount(int color) => color >= 0 && color < truckCounts.Length ? truckCounts[color] : 0;

        /// <summary>그 색 트럭 단계 1 ~ 4 (안 샀어도 1).</summary>
        public int TruckStage(int color) => color >= 0 && color < truckStages.Length ? Math.Max(1, truckStages[color]) : 1;

        /// <summary>회사 → 색 번호 (Database.Companies 순서). null = 첫 색 (색 없는 테스트 상차 칸).</summary>
        public static int ColorOf(CompanyDefinition company)
            => company == null ? 0 : GameManager.Instance.Database.Companies.IndexOf(company);

        public int TruckCount(CompanyDefinition company) => TruckCount(ColorOf(company));
        public int TruckStage(CompanyDefinition company) => TruckStage(ColorOf(company));

        /// <summary>세이브용 복사본.</summary>
        public int[] TruckCounts => (int[])truckCounts.Clone();
        public int[] TruckStages => (int[])truckStages.Clone();

        /// <summary>그 색 다음 트럭 값. 최대 대수면 false.</summary>
        public bool TryGetTruckCost(int color, out int cost)
        {
            var costs = config.TruckBuyCosts;
            var n = TruckCount(color);
            cost = n < costs.Length ? costs[n] : 0;
            return color >= 0 && n < costs.Length;
        }

        public bool CanBuyTruck(int color) => TryGetTruckCost(color, out var cost) && wallet.Cash.CurrentValue >= cost;

        public bool TryBuyTruck(int color)
        {
            if (!CanBuyTruck(color)) return false;
            TryGetTruckCost(color, out var cost);
            if (!wallet.TrySpend(cost)) return false;
            Grow(color);
            truckCounts[color]++;
            TrucksUpdated();
            return true;
        }

        /// <summary>그 색 다음 단계. 최대면 false.</summary>
        public bool TryGetNextTruckStage(int color, out PlayerUpgradeStep next)
        {
            var steps = config.TruckSteps;
            var stage = TruckStage(color);
            next = stage < steps.Length ? steps[stage] : default;
            return stage < steps.Length;
        }

        /// <summary>그 색 트럭이 1대 이상 · 다음 단계가 있고 · 레벨 · 보유 재화가 될 때.</summary>
        public bool CanUpgradeTruck(int color)
            => TruckCount(color) > 0 && TryGetNextTruckStage(color, out var next) && level.Level.CurrentValue >= next.unlockLevel && wallet.Cash.CurrentValue >= next.cost;

        public bool TryUpgradeTruck(int color)
        {
            if (!CanUpgradeTruck(color)) return false;
            TryGetNextTruckStage(color, out var next);
            if (!wallet.TrySpend(next.cost)) return false;
            Grow(color);
            truckStages[color] = TruckStage(color) + 1;
            TrucksUpdated();
            return true;
        }

        /// <summary>세이브 불러오기 · 디버그: 색마다 대수 · 단계를 바로 넣는다.</summary>
        public void RestoreTrucks(int[] counts, int[] stages)
        {
            truckCounts = counts != null ? (int[])counts.Clone() : Array.Empty<int>();
            truckStages = new int[truckCounts.Length];
            for (var i = 0; i < truckStages.Length; i++) truckStages[i] = stages != null && i < stages.Length ? Math.Max(1, stages[i]) : 1;
            TrucksUpdated();
        }

        void Grow(int color)
        {
            if (color < truckCounts.Length) return;
            var old = truckStages.Length;
            Array.Resize(ref truckCounts, color + 1);
            Array.Resize(ref truckStages, color + 1);
            for (var i = old; i < truckStages.Length; i++) truckStages[i] = 1;
        }

        void TrucksUpdated()
        {
            var total = 0;
            foreach (var n in truckCounts) total += n;
            truckStep.Value = total;
            trucksVersion.Value++;
        }

        /// <summary>지금 최대 적재 수.</summary>
        public int Capacity => carryStep.Value == 0 ? config.MaxCarry : (int)config.CarrySteps[carryStep.Value - 1].value;

        /// <summary>지금 이동 속도 (m/s).</summary>
        public float MoveSpeed => speedStep.Value == 0 ? config.MoveSpeed : config.SpeedSteps[speedStep.Value - 1].value;

        /// <summary>그 종류의 이름 · 값 (단계 0 = 기본). 팝업 표시용.</summary>
        public string CurrentName(PlayerUpgradeKind kind)
        {
            var step = Step(kind).Value;
            if (step > 0) return Steps(kind)[step - 1].name;
            return kind switch { PlayerUpgradeKind.Carry => "기본", PlayerUpgradeKind.WorkSpeed => "기본", _ => "기본 속도" };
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
            PlayerUpgradeKind.WorkSpeed => config.WorkSteps,
            _ => config.SpeedSteps,
        };

        ReactiveProperty<int> Step(PlayerUpgradeKind kind) => kind switch
        {
            PlayerUpgradeKind.Carry => carryStep,
            PlayerUpgradeKind.WorkSpeed => workStep,
            _ => speedStep,
        };

        /// <summary>세이브 불러오기 (M31-9): 적재 · 이동 속도 · 작업 속도를 바로 넣는다 (돈 · 연출 없음). 트럭은 `RestoreTrucks`.</summary>
        public void Restore(int carry, int speed, int work)
        {
            workStep.Value = System.Math.Max(0, work);
            carryStep.Value = System.Math.Max(0, carry);
            speedStep.Value = System.Math.Max(0, speed);
        }

        public void Dispose()
        {
            carryStep.Dispose();
            speedStep.Dispose();
            truckStep.Dispose();
            trucksVersion.Dispose();
            workStep.Dispose();
        }
    }
}
