using APC.Interaction;
using DG.Tweening;
using UnityEngine;

namespace APC.Logistics
{
    /// <summary>하차 알바가 가서 서는 스캔 자리 (스캔 모듈 팔레트 · 벨트 스캔 구역, GDD 7.2a). StaffWorker가 같은 흐름으로 다룬다.</summary>
    public interface IScanStation
    {
        /// <summary>하차 알바가 와서 스캔할 만한가.</summary>
        bool StaffScanWanted { get; }

        /// <summary>지금 스캔하는 사람 (한 자리 한 사람). 없으면 null.</summary>
        Interactor Scanner { get; }
    }

    /// <summary>
    /// 컨베이어 테이블 (M28-4, 옛 M20-5 벨트 스캔 구역): 벨트 한 칸(`Distance`) 옆 테이블 + 그 옆 작업 존. 벨트 하나에 칸마다 여러 개.
    /// 존에 멈춰 선 스캔 알바 · 플레이어가 있으면 지나가는 미분류 상자를 테이블로 집어 올려(`TakeUnsortedNear`) 1개씩 `scanSecondsPerBox`(1초) 스캔 →
    /// 색이 정해지면 그 자리에서 스캔 구역 그 색 분류대로 날아간다(끝 작업대 `Store`가 분류대로 보냄). 사람이 없으면 상자는 그냥 지나가 작업대로 간다.
    /// 벨트 자식이라 벨트를 철거하면 같이 없어진다. 위치 · 쪽은 `Place`로 (설치 화면에서 옮기기 · 뒤집기).
    /// </summary>
    public sealed class BeltScanZone : InteractionZone, IScanStation
    {
        static readonly Vector2 ZoneSize = new(0.95f, 1.2f); // 벨트 방향 한 칸(1m)에 하나씩 (M28-4) `임시`
        const float TableDepth = 0.45f; // 벨트와 작업 존 사이 테이블 (m) `임시`
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        Interactor scanner;
        float progress;
        ScanIndicator indicator;
        GameObject marker; // 벨트 옆 테이블 (초록 상자)
        Cargo onTable;     // 테이블에 올린 상자

        public ConveyorBelt Belt { get; private set; }

        /// <summary>벨트 Start에서 스캔 지점까지 경로 거리 (m).</summary>
        public float Distance { get; private set; }

        /// <summary>작업 존이 벨트 진행 방향의 오른쪽(+1) · 왼쪽(−1).</summary>
        public int Side { get; private set; } = 1;

        public Interactor Scanner => scanner;

        public float Progress => progress;

        public override bool WaitsForReadyDelay => false;

        public override void Tick(Interactor who, float deltaTime) { } // 게이지는 Update가 채운다

        /// <summary>벨트 위 distance 지점, side 쪽에 작업 존이 오는 스캔 구역을 만든다 (벨트 자식).</summary>
        public static BeltScanZone Create(ConveyorBelt belt, float distance, int side)
        {
            var go = new GameObject("BeltScanZone");
            go.SetActive(false); // 크기 · 자리를 정한 뒤 켜서 등록
            go.transform.SetParent(belt.transform, false);
            var zone = go.AddComponent<BeltScanZone>();
            zone.Belt = belt;
            zone.SetSize(ZoneSize);
            var slot = new GameObject("WorkSlot");
            slot.transform.SetParent(go.transform, false);
            slot.AddComponent<WorkSlot>();
            zone.marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(zone.marker.GetComponent<Collider>());
            zone.marker.name = "ScanMarker";
            zone.marker.transform.SetParent(belt.transform, false);
            var config = Core.GameManager.Instance.Database.Logistics;
            var renderer = zone.marker.GetComponent<Renderer>();
            if (config.BeltMaterial != null) renderer.sharedMaterial = config.BeltMaterial;
            var block = new MaterialPropertyBlock();
            block.SetColor(BaseColorId, new Color(0.25f, 0.85f, 0.35f)); // shortcut: 벨트 재질에 초록 상자 — 컨베이어 테이블 모델이 오면 교체
            renderer.SetPropertyBlock(block);
            zone.Place(distance, side);
            go.SetActive(true);
            belt.AddScanZone(zone);
            return zone;
        }

        /// <summary>존 · 초록 상자를 벨트 distance 지점, side 쪽으로 옮긴다.</summary>
        public void Place(float distance, int side)
        {
            Distance = Mathf.Clamp(distance, 0f, Belt.Length);
            Side = side >= 0 ? 1 : -1;
            Belt.PoseAt(Distance, out var point, out var dir);
            var right = Vector3.Cross(Vector3.up, dir) * Side;
            transform.SetPositionAndRotation(point + right * WorkOffset, Quaternion.LookRotation(-right)); // 작업 지점이 벨트를 본다
            var width = ConveyorBelt.Width;
            var top = Core.GameManager.Instance.Database.Logistics.BeltHeight;
            marker.transform.SetPositionAndRotation(point + right * (width * 0.5f + TableDepth * 0.5f) + Vector3.up * (top * 0.5f), Quaternion.LookRotation(dir)); // 벨트 옆 테이블 (벨트 높이)
            marker.transform.localScale = new Vector3(TableDepth, top, 0.9f);
            scanner = null;
            progress = 0f;
        }

        /// <summary>벨트 중심선에서 작업 존 중심까지 (벨트 반 폭 + 테이블 + 존 반 크기).</summary>
        public static float WorkOffset => ConveyorBelt.Width * 0.5f + TableDepth + ZoneSize.y * 0.5f;

        public static Vector2 WorkSize => ZoneSize;

        /// <summary>작업 존의 월드 크기 (x, z): 벨트가 dir 방향일 때 — 벨트 방향 = ZoneSize.x, 가로질러 = ZoneSize.y.</summary>
        public static Vector2 WorkSizeFor(Vector3 dir) => Mathf.Abs(dir.x) > 0.5f ? ZoneSize : new Vector2(ZoneSize.y, ZoneSize.x);

        /// <summary>스캔 알바가 올 만한가: 테이블에 상자가 있거나, 그 칸으로 미분류 상자가 오는 중 (M28-4).</summary>
        public bool StaffScanWanted => Belt != null && (onTable != null || Belt.UnsortedBefore(Distance) > 0) && SharedStorage.AnyScanRoom();

        bool CanScanBy(Interactor who)
        {
            if (!who.isActiveAndEnabled || !who.AllowScan || who.CurrentZone != this) return false;
            return !who.RestrictToTarget || who.Target == this;
        }

        protected override void Update()
        {
            base.Update();
            if (Belt == null) return;
            var config = Core.GameManager.Instance.Database.Logistics;
            if (scanner != null && (!scanner.IsStill || !CanScanBy(scanner)))
            {
                scanner = null;
                progress = 0f;
            }
            if (scanner == null)
            {
                foreach (var who in Occupants)
                {
                    if (who.StillTime < config.ScanStartDelay || !CanScanBy(who)) continue;
                    scanner = who;
                    progress = 0f;
                    break;
                }
            }

            // 사람이 있으면 지나가는 미분류 상자를 테이블로 (M28-4)
            if (onTable == null && scanner != null && SharedStorage.AnyScanRoom())
            {
                onTable = Belt.TakeUnsortedNear(Distance, 0.5f);
                if (onTable != null)
                {
                    onTable.transform.SetParent(transform, true);
                    onTable.transform.DOJump(marker.transform.position + Vector3.up * marker.transform.localScale.y * 0.5f, 0.6f, 1, 0.25f).SetLink(onTable.gameObject);
                    progress = 0f;
                }
            }
            if (scanner != null && onTable != null && !DOTween.IsTweening(onTable.transform) && SharedStorage.AnyScanRoom())
            {
                progress = Mathf.Min(1f, progress + Time.deltaTime / Mathf.Max(0.05f, config.ScanSecondsPerBox));
                if (progress >= 1f && SharedStorage.RevealOne(onTable, scanner.Accuracy))
                {
                    scanner.NotifyWork(1);
                    var cargo = onTable;
                    onTable = null;
                    progress = 0f;
                    Belt.End.ReceiveFromBelt(cargo); // 작업대 Store가 색이 정해진 상자를 그 색 분류대로 바로 보낸다 (분류대가 없으면 작업대에)
                }
            }
            else if (onTable == null) progress = 0f;

            if (scanner != null && indicator == null) indicator = ScanIndicator.Create(transform);
            if (indicator != null) indicator.Show(scanner, progress);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            scanner = null;
            progress = 0f;
            if (indicator != null) indicator.Show(null, 0f);
        }

        void OnDestroy()
        {
            if (marker != null) Destroy(marker);
            if (Belt != null) Belt.RemoveScanZone(this);
            // 테이블에 남은 상자는 작업대로 (철거)
            if (onTable != null && Belt != null && (Belt.End as Object) != null) Belt.End.ReceiveFromBelt(onTable);
            onTable = null;
        }
    }
}
