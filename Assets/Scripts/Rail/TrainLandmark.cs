using System.Collections;
using APC.Core;
using APC.Data;
using APC.Site;
using APC.UI;
using DG.Tweening;
using UnityEngine;

namespace APC.Rail
{
    /// <summary>
    /// 기차역 랜드마크 (전체 맵, Full_설계 3.3): 처음엔 회색. 앞 발판에 돈을 내면 기본 레일 · 역 3곳 · 기차 1대가 생기고,
    /// 그 뒤로 짐칸 · 기차 · 속도 발판과 [레일 그리기] 자리가 나온다. 값은 `FullMapConfig` `임시`.
    /// </summary>
    public sealed class TrainLandmark : MonoBehaviour
    {
        [SerializeField, Tooltip("열리기 전 회색으로 칠할 모습")] Transform art;
        [SerializeField, Tooltip("열리기 전 재질")] Material lockedMaterial;
        [SerializeField, Tooltip("[레일 그리기] 자리 (열리면 켜짐)")] GameObject drawZone;
        [SerializeField, Tooltip("발판 자리 (로컬): 열기 · 짐칸 / 기차 / 속도")] Vector3[] padSpots = { new(-1.5f, 0f, -3.8f), new(1.5f, 0f, -3.8f), new(-4.5f, 0f, -3.8f) };

        static FullMapConfig Config => FullMap.Instance.Config;
        static TrainService Trains => TrainService.Instance;

        Renderer[] renderers;
        Material[] openMaterials;
        Transform player;

        public bool Unlocked { get; private set; }

        void Start()
        {
            player = FindFirstObjectByType<Characters.PlayerMover>().transform;
            renderers = art.GetComponentsInChildren<Renderer>();
            openMaterials = System.Array.ConvertAll(renderers, r => r.sharedMaterial);
            foreach (var r in renderers) r.sharedMaterial = lockedMaterial;
            drawZone.SetActive(false);
            SpawnPad(0, "기차 열기", Config.TrainUnlockPrice, Unlock);
        }

        void SpawnPad(int spot, string title, int price, System.Action bought) => StartCoroutine(SpawnWhenClear(spot, title, price, bought));

        /// <summary>플레이어가 그 자리에서 비켜야 새 발판이 나온다 — 서 있는 채로 다음 것까지 사지 않게.</summary>
        IEnumerator SpawnWhenClear(int spot, string title, int price, System.Action bought)
        {
            var at = transform.TransformPoint(padSpots[spot]);
            yield return new WaitUntil(() => (player.position - at).sqrMagnitude > 2.5f * 2.5f);
            var pad = Instantiate(SiteGrid.Instance.GetComponent<SiteUnlocker>().PadPrefab, transform);
            pad.transform.localPosition = padSpots[spot];
            pad.transform.rotation = Quaternion.identity; // 글자는 늘 카메라 쪽
            pad.Setup(null, title, price);
            pad.Purchased += bought;
            FacilityPop.Play(pad.transform);
        }

        /// <summary>기차를 연다. 기본 레일 자리에 이미 무엇이 놓였으면 역은 보관함으로 주고 바로 그리게 한다.</summary>
        internal void Unlock()
        {
            if (Unlocked) return;
            Unlocked = true;
            for (var i = 0; i < renderers.Length; i++) renderers[i].sharedMaterial = openMaterials[i];
            art.DOPunchScale(Vector3.one * 0.15f, 0.5f, 6, 0.5f).SetLink(gameObject);
            drawZone.SetActive(true);
            Trains.Configure(1, Config.TrainCars, Config.TrainSpeed);
            var laid = RailTrack.Instance.Set(Config.DefaultRail, out _);
            foreach (var spot in Config.DefaultStations)
            {
                if (!laid || ObjectPlacer.DebugPlaceAt(ObjectPlacer.StationId, spot.at, spot.yaw) == null) GameManager.Instance.Objects.Add(ObjectPlacer.StationId);
            }
            SiteGrid.Instance.NotifyMoved(); // 길찾기 다시
            if (!laid) RailPlacer.Instance.Begin();
            NextCar(0);
            NextTrain(0);
            NextSpeed(0);
        }

        void NextCar(int bought)
        {
            if (bought >= Config.CarPrices.Length) return;
            SpawnPad(0, $"짐칸 +1 ({Trains.Cars} → {Trains.Cars + 1})", Config.CarPrices[bought], () =>
            {
                Trains.Configure(Trains.Owned, Trains.Cars + 1, Trains.Speed);
                NextCar(bought + 1);
            });
        }

        void NextTrain(int bought)
        {
            if (bought >= Config.TrainPrices.Length) return;
            SpawnPad(1, $"기차 +1 ({Trains.Owned} → {Trains.Owned + 1})", Config.TrainPrices[bought], () =>
            {
                Trains.Configure(Trains.Owned + 1, Trains.Cars, Trains.Speed);
                NextTrain(bought + 1);
            });
        }

        void NextSpeed(int bought)
        {
            if (bought >= Config.SpeedPrices.Length) return;
            SpawnPad(2, $"속도 +1 ({Trains.Speed:0} → {Trains.Speed + 1f:0})", Config.SpeedPrices[bought], () =>
            {
                Trains.Configure(Trains.Owned, Trains.Cars, Trains.Speed + 1f);
                NextSpeed(bought + 1);
            });
        }
    }
}
