using UnityEngine;
using UnityEngine.UI;

namespace APC.UI
{
    /// <summary>
    /// 그리지 않고 터치만 받는 투명 Graphic (설정 창 버튼 루트용).
    /// 눌림 연출로 면(Face)이 움직여도 터치 영역은 버튼 전체로 고정된다.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class UIRaycastArea : Graphic
    {
        protected override void OnPopulateMesh(VertexHelper vh) => vh.Clear();
    }
}
