using APC.Interaction;

namespace APC.Logistics
{
    /// <summary>알바가 가서 서는 스캔 자리 (스캔 작업대 · 검수 선반, GDD 7.2a). StaffWorker가 같은 흐름으로 다룬다. 옛 벨트 스캔 구역은 M32-2에서 삭제.</summary>
    public interface IScanStation
    {
        /// <summary>알바가 와서 스캔할 만한가.</summary>
        bool StaffScanWanted { get; }

        /// <summary>지금 스캔하는 사람 (한 자리 한 사람). 없으면 null.</summary>
        Interactor Scanner { get; }
    }
}
