using APC.Core;
using APC.Data;
using APC.Interaction;
using APC.Logistics;
using APC.Staff;
using UnityEngine;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace APC.Controls
{
    /// <summary>
    /// 알바 끌어다 배치 (M24-5, 콘텐츠 기획 엑셀 '배치'): 게임 화면에서 알바를 누르면 들어 올려 끌고, 놓은 자리의 작업 존으로 직무를 바꾼다.
    /// 하차 팔레트 · 트럭 옆 = 하차, 스캔 작업대 · 벨트 스캔 구역 = 스캔, 분류대 = 운반, 선반 = 검수 (M25-2), 중간 공간 · 트럭 적재 = 상차, D 랙 = 지게차(열렸을 때).
    /// 작업 존이 아닌 곳에 놓으면 원래 자리로 돌아가고 직무는 그대로. 알바를 잡은 손가락은 조이스틱이 쓰지 않는다 (`ClaimsPointer`).
    /// GameManager가 있는 씬이 열리면 스스로 생긴다.
    /// </summary>
    [DefaultExecutionOrder(-50)] // 조이스틱(같은 프레임 Began)보다 먼저 손가락을 잡는다
    public sealed class StaffDragger : MonoBehaviour
    {
        const int NoPointer = int.MinValue;
        const float PickRadiusPx = 60f; // 알바 화면 위치(가슴 높이)에서 이 반경 안을 누르면 잡는다 `임시`

        static StaffDragger instance;
        int pointerId = NoPointer;
        StaffWorker dragged;
        Vector3 startPosition;
        Vector3 lastGround;

        /// <summary>그 손가락을 알바 끌기가 쓰고 있는가 (조이스틱이 건너뛴다).</summary>
        public static bool ClaimsPointer(int id) => instance != null && instance.pointerId == id;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (instance != null || GameManager.Instance == null) return;
            instance = new GameObject(nameof(StaffDragger)).AddComponent<StaffDragger>();
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        void Update()
        {
            var gm = GameManager.Instance;
            if (gm == null || gm.IsGameplayInputBlocked || Camera.main == null)
            {
                Cancel();
                return;
            }
            if (dragged == null) TryBegin();
            else Track();
        }

        void TryBegin()
        {
            var staff = StaffService.Instance;
            if (staff == null) return;
            var camera = Camera.main;
            foreach (var pointer in PointerInput.Active)
            {
                if (pointer.Phase != TouchPhase.Began || UiHitTest.IsOverUi(pointer.Position)) continue;
                StaffWorker best = null;
                var bestDistance = PickRadiusPx;
                foreach (var worker in staff.Workers)
                {
                    if (worker == null || worker.Fired || worker.OffDuty) continue; // 퇴근한 알바는 못 잡음 (M26-2)
                    var screen = camera.WorldToScreenPoint(worker.transform.position + Vector3.up);
                    if (screen.z <= 0f) continue;
                    var distance = Vector2.Distance(screen, pointer.Position);
                    if (distance >= bestDistance) continue;
                    best = worker;
                    bestDistance = distance;
                }
                if (best == null) continue;
                pointerId = pointer.Id;
                dragged = best;
                startPosition = best.transform.position;
                lastGround = startPosition;
                best.BeginDrag();
                return;
            }
        }

        void Track()
        {
            if (!PointerInput.TryGet(pointerId, out var pointer))
            {
                Drop();
                return;
            }
            if (TryGround(pointer.Position, out var ground))
            {
                lastGround = ground;
                dragged.DragTo(ground);
            }
            if (pointer.IsEnding) Drop();
        }

        void Drop()
        {
            var worker = dragged;
            var role = RoleFor(InteractionZone.FindAt(lastGround), worker);
            if (worker != null)
            {
                if (!role.HasValue) worker.DragTo(startPosition); // 작업 자리가 아니면 제자리로
                worker.EndDrag(role);
            }
            dragged = null;
            pointerId = NoPointer;
        }

        void Cancel()
        {
            if (dragged == null) return;
            dragged.DragTo(startPosition);
            dragged.EndDrag(null);
            dragged = null;
            pointerId = NoPointer;
        }

        static bool TryGround(Vector2 screen, out Vector3 ground)
        {
            var ray = Camera.main.ScreenPointToRay(screen);
            var plane = new Plane(Vector3.up, Vector3.zero);
            if (plane.Raycast(ray, out var enter))
            {
                ground = ray.GetPoint(enter);
                return true;
            }
            ground = default;
            return false;
        }

        /// <summary>그 존에서 하는 일의 직무. 작업 존이 아니면 null.</summary>
        static StaffRole? RoleFor(InteractionZone zone, StaffWorker worker)
        {
            switch (zone)
            {
                case StorageZone storage when storage.Storage != null:
                    return storage.Storage.Kind switch
                    {
                        StorageKind.Pallet => StaffRole.Unload,
                        StorageKind.Scan => StaffRole.Scan,
                        StorageKind.Sorted => StaffRole.Sort,
                        StorageKind.Loading => StaffRole.Pick,
                        _ => null,
                    };
                case ShelfZone shelf:
                    if (!Warehouse.IsLarge(shelf.Shelf.Item)) return StaffRole.Inspect; // 선반 = 검수 (M25-2). 운반은 분류대에 놓는다
                    return StaffService.Instance != null && StaffService.Instance.IsRoleOpen(StaffRole.Forklift) && (StaffService.Instance.HasFreeForklift || (worker != null && worker.Role == StaffRole.Forklift)) ? StaffRole.Forklift : null; // 빈 지게차가 있어야 (M28-5)
                case TruckLoadZone:
                    return StaffRole.Pick;
                case TruckPickupZone:
                    return StaffRole.Unload;
                case BeltScanZone:
                    return StaffRole.Scan;
                default:
                    return null;
            }
        }
    }
}
