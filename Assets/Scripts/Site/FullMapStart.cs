using System.Collections;
using APC.Core;
using UnityEngine;

namespace APC.Site
{
    /// <summary>
    /// 전체 맵 새 게임 시작 (NewGame, Full_설계): 튜토리얼 · 안내를 건너뛰고 메인 랜드마크 · 하차 1 · 상차 2 · 적재함 4를 놓는다.
    /// 레벨은 최대(해금은 땅 단계와 돈으로만), 트럭은 상 · 하차 1대씩, 돈 ₩0 · 알바 0명 `임시`.
    /// </summary>
    public sealed class FullMapStart : MonoBehaviour
    {
        [System.Serializable]
        struct Placement
        {
            public string id;
            public Vector3 at;
            public float yaw;
        }

        [SerializeField, Tooltip("처음 놓이는 것 (위에서부터 차례로)")] Placement[] placements;
        [SerializeField] Vector3 playerStart = new(66f, 0.1f, -44f);

        IEnumerator Start()
        {
            while (GameManager.Instance == null || SiteGrid.Instance == null || SiteGrid.Instance.OpenedCells.Count == 0 || UI.TutorialGuide.Instance == null) yield return null;
            yield return null; // 튜토리얼이 첫 프레임에 깔린 뒤

            var gm = GameManager.Instance;
            var tutorial = UI.TutorialGuide.Instance;
            tutorial.Stop();
            gm.Level.Restore(gm.Level.MaxLevel, 0); // ReachLevel은 레벨업 배너를 레벨마다 띄운다
            gm.Upgrades.RestoreTrucks(new[] { 1, 1 }, new[] { 1, 1 });
            tutorial.SkipGuides();
            StartSequence.ReleaseTutorial(); // 트럭 · 파트 시계 시작

            if (FullMap.Instance.Config.Castle) CastleStages.Arrange(1); // 씬에 이미 놓인 것은 자리만 맞춘다
            else foreach (var p in placements)
            {
                if (UI.ObjectPlacer.DebugPlaceAt(p.id, p.at, p.yaw) == null) Debug.LogError($"[전체 맵] 시작 세트를 못 놓음: {p.id} {p.at}");
            }
            if (CannonShow.Instance != null) CannonShow.Instance.Begin();
            SiteGrid.Instance.NotifyMoved(); // 벽 · 길찾기 다시
            if (FullMap.Instance.Config.Castle) ZoneBuilding.DropSorterPart(new Vector3(60f, 0f, -44f)); // 첫 톱니바퀴는 공짜

            var player = FindFirstObjectByType<Characters.PlayerMover>();
            var controller = player.GetComponent<CharacterController>();
            controller.enabled = false; // 켜 두면 위치를 직접 못 바꾼다
            player.transform.position = FullMap.Instance.Config.Castle ? CastleStages.PlayerStart : playerStart;
            controller.enabled = true;
        }
    }
}
