using APC.Rail;

namespace APC.Logistics
{
    /// <summary>전체 맵 분류기끼리의 규칙: 냉동 · 온실 창고행 상자, 기차에서 되돌아온 상자의 제자리.</summary>
    public sealed partial class SharedStorage
    {
        // ── 냉동 · 온실 창고로 보내는 자리 (메인 분류기 옆, 전체 맵) ──

        /// <summary>메인 분류기가 그 창고로 보낼 상자를 내놓을 자리. 창고가 안 열렸으면 null.</summary>
        internal static SharedStorage TransferOf(CargoBranch branch)
        {
            foreach (var storage in Registered) if (storage.kind == StorageKind.Transfer && storage.branch == branch) return storage;
            return null;
        }

        internal bool HasTransferRoom => pile.Count < capacity;

        /// <summary>메인 입구에 있는 창고행 상자인가.</summary>
        bool Relays(Cargo cargo) => kind == StorageKind.Scan && branch == CargoBranch.Main && cargo.Branch != CargoBranch.Main;

        static bool CanRelay(Cargo cargo) => TransferOf(cargo.Branch) is { HasTransferRoom: true };

        /// <summary>그 창고 입구에 더 보낼 수 있는 수 = 빈자리 − 들고 가는 상자 − 기차의 상자.</summary>
        static int AnnexRoom(CargoOrigin origin)
        {
            var free = 0;
            foreach (var storage in Registered) if (storage.kind == StorageKind.Scan && storage.IntakeOrigin == origin) free += storage.capacity - storage.pile.Count;
            return free - CarriedIndex.CountOrigin(origin) - RailStation.InTransit(origin);
        }

        /// <summary>이 분류기 입구가 받는 출처 (Transfer면 내주는 출처).</summary>
        internal CargoOrigin IntakeOrigin => LandmarkSorter.OriginOf(branch);

        /// <summary>기차에 실렸던 상자를 되돌려 놓을 자리: 분류 전 → 메인 투입구, 창고행 → 메인 옆 창고행 자리, 분류됨 → 그 종류가 나오는 자리.</summary>
        public static SharedStorage HomeOf(Cargo cargo)
        {
            var main = LandmarkSorter.Of(CargoBranch.Main);
            if (cargo.Origin is CargoOrigin.Cold or CargoOrigin.Green && TransferOf(cargo.Branch) is { } transfer) return transfer;
            if (cargo.Origin == CargoOrigin.Storage)
            {
                foreach (var line in main.Lines) if (line.kind == StorageKind.Sorted && line.item == cargo.Item) return line;
                foreach (var sorter in LandmarkSorter.All)
                    foreach (var line in sorter.Lines) if (line.kind == StorageKind.Sorted && line.item == cargo.Item) return line;
            }
            return main.Intake;
        }
    }
}
