using System.Collections.Generic;
using APC.Logistics;
using TMPro;
using UnityEngine;

namespace APC.UI
{
    /// <summary>
    /// 배치 화면 동안 시설 용량 글자(선반 · 팔레트 · 작업대 "10/90")를 숨긴다 (2026-12-15 사용자). 오브젝트 배치 = 숨김만,
    /// 벨트 설치 = 그 자리에 무엇인지 이름("하차 팔레트" · "분류 테이블" …)을 띄운다. 이름 글자는 용량 글자 사본이라 크기 · 방향이 같다.
    /// </summary>
    public static class PlacementLabels
    {
        static readonly List<GameObject> hidden = new();
        static readonly List<GameObject> names = new();

        public static void Enter(bool showNames)
        {
            Exit();
            foreach (var shelf in Object.FindObjectsByType<Shelf>(FindObjectsSortMode.None)) Swap(shelf.CountLabel, showNames ? "선반" : null);
            foreach (var storage in SharedStorage.All) Swap(storage.CountLabel, showNames ? NameOf(storage.Kind) : null);
        }

        public static void Exit()
        {
            foreach (var go in names) if (go != null) Object.Destroy(go);
            foreach (var go in hidden) if (go != null) go.SetActive(true);
            names.Clear();
            hidden.Clear();
        }

        static void Swap(TMP_Text label, string name)
        {
            if (label == null || !label.gameObject.activeSelf) return;
            if (name != null)
            {
                var copy = Object.Instantiate(label.gameObject, label.transform.parent);
                copy.name = "PlacementName";
                var text = copy.GetComponent<TMP_Text>();
                text.text = name;
                text.color = Color.white;
                text.enabled = true; // 줌아웃 숨김(enabled)과 무관하게
                names.Add(copy);
            }
            label.gameObject.SetActive(false);
            hidden.Add(label.gameObject);
        }

        static string NameOf(StorageKind kind) => kind switch
        {
            StorageKind.Pallet => "하차 팔레트",
            StorageKind.Scan => "분류 테이블",
            StorageKind.Sorted => "분류대",
            _ => "보관",
        };
    }
}
