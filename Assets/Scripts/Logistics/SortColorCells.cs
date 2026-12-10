using R3;
using UnityEngine;

namespace APC.Logistics
{
    /// <summary>
    /// 분류 모듈의 색 칸 켜기 (M45-3, GDD 7.2a): 모듈에 4칸 자리가 다 있고, 그 색 지역(회사 `UnlockLevel`)이 열리면 켠다.
    /// 레벨은 오르기만 하니 한 번 켠 칸은 끄지 않는다. 분류 모듈 프리팹 뿌리에 붙는다.
    /// </summary>
    public sealed class SortColorCells : MonoBehaviour
    {
        void Start() => Core.GameManager.Instance.Level.Level.Subscribe(_ => Refresh()).AddTo(this); // 구독하자마자 한 번 불린다

        void Refresh()
        {
            var database = Core.GameManager.Instance.Database;
            var level = Core.GameManager.Instance.Level.Level.CurrentValue;
            foreach (var storage in GetComponentsInChildren<SharedStorage>(true))
            {
                if (storage.Kind != StorageKind.Sorted || storage.gameObject.activeSelf) continue;
                var company = storage.Item != null ? database.GetCompanyOf(storage.Item) : null;
                if (company != null && company.UnlockLevel <= level) storage.gameObject.SetActive(true);
            }
        }
    }
}
