using System;
using APC.Data;
using R3;

namespace APC.Core
{
    /// <summary>
    /// 레벨 (GDD 10.1, 10.2). **M23-4 (2026-11-28)**: XP 대신 **누적으로 번 돈**(`Wallet.Earned`, GameManager가 연결)이 쌓여 단계가 오른다 —
    /// 이름(Xp · XpToNext)은 그대로 두고 단위만 ₩. 해금(발판 · 회사 · B책상 · 업그레이드 · 최대 알바)은 이 단계를 그대로 본다 (M28에서 다시 정리).
    /// </summary>
    public sealed class LevelProgress : IDisposable
    {
        readonly LevelTable table;
        readonly ReactiveProperty<int> level = new(1);
        readonly ReactiveProperty<int> xp = new(0);
        readonly Subject<int> leveledUp = new();

        public LevelProgress(LevelTable table)
        {
            this.table = table ? table : throw new ArgumentNullException(nameof(table));
        }

        public ReadOnlyReactiveProperty<int> Level => level;

        /// <summary>현재 레벨 안에서 모은 XP (레벨업하면 남은 만큼만 이월).</summary>
        public ReadOnlyReactiveProperty<int> Xp => xp;

        /// <summary>새 레벨 값을 보낸다. 여러 레벨을 한 번에 올리면 레벨마다 한 번씩 보낸다.</summary>
        public Observable<int> LeveledUp => leveledUp;

        public int XpToNext => table.GetXpToNext(level.Value);

        /// <summary>지금 레벨이 시작된 누적 XP (Lv.1 = 0, Lv.2 = Lv.1 필요량, …).</summary>
        public int LevelStartXp
        {
            get
            {
                var sum = 0;
                for (var l = 1; l < level.Value; l++) sum += table.GetXpToNext(l);
                return sum;
            }
        }

        /// <summary>처음부터 모은 누적 XP (HUD `누적 / 다음 레벨 누적`, GDD 10.1).</summary>
        public int TotalXp => LevelStartXp + xp.Value;

        /// <summary>누적 total이면 몇 레벨인가 (장 확장 누적 금액 → 저금통 필요 레벨 표시, M43-4).</summary>
        public int LevelAtTotal(int total)
        {
            var l = 1;
            for (var sum = 0; l < 1000; l++)
            {
                var step = table.GetXpToNext(l);
                if (step <= 0 || sum + step > total) break;
                sum += step;
            }
            return l;
        }

        /// <summary>다음 레벨이 되는 누적 XP.</summary>
        public int NextLevelXp => LevelStartXp + XpToNext;
        public int MaxStaff => table.GetMaxStaff(level.Value);

        public void AddXp(int amount)
        {
            if (amount <= 0) return;

            var from = level.Value;
            var to = from;
            var remaining = xp.Value + amount;
            while (remaining >= table.GetXpToNext(to))
            {
                remaining -= table.GetXpToNext(to);
                to++;
            }

            // 값을 먼저 확정한 뒤 이벤트를 보낸다 (구독자가 최신 값을 읽도록).
            xp.Value = remaining;
            for (var l = from + 1; l <= to; l++)
            {
                level.Value = l;
                leveledUp.OnNext(l);
                Server.Metrics.Log(Server.MetricEvents.LevelUp, ("level", l), ("day", Economy.PartService.Instance != null ? Economy.PartService.Instance.Day : 0));
            }
        }

        /// <summary>세이브 불러오기 (M31-9): 레벨 · 이번 레벨 XP를 바로 넣는다. 레벨업 이벤트(배너)는 보내지 않는다 — Level을 구독한 해금은 그대로 따라온다.</summary>
        public void Restore(int savedLevel, int savedXp)
        {
            xp.Value = Math.Max(0, savedXp);
            level.Value = Math.Max(1, savedLevel);
        }

        /// <summary>디버그용: 다음 레벨까지 남은 XP를 채운다.</summary>
        public void LevelUpNow() => AddXp(XpToNext - xp.Value);

        public void Dispose()
        {
            level.Dispose();
            xp.Dispose();
            leveledUp.Dispose();
        }
    }
}
