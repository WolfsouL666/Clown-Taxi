using UnityEngine;
using UnityEngine.UI;

namespace ClownTaxi.Runtime
{
    [AddComponentMenu("UI/Taxi HUD Progress Image")]
    public sealed class TaxiHudProgress : Image
    {
        protected override void OnPopulateMesh(VertexHelper helper)
        {
            if (overrideSprite != null || type != Type.Filled)
            {
                base.OnPopulateMesh(helper);
                return;
            }
            helper.Clear();
            Rect rect = GetPixelAdjustedRect();
            float right = Mathf.Lerp(rect.xMin, rect.xMax, fillAmount);
            helper.AddVert(new Vector3(rect.xMin, rect.yMin), color, Vector2.zero);
            helper.AddVert(new Vector3(rect.xMin, rect.yMax), color, Vector2.zero);
            helper.AddVert(new Vector3(right, rect.yMax), color, Vector2.zero);
            helper.AddVert(new Vector3(right, rect.yMin), color, Vector2.zero);
            helper.AddTriangle(0, 1, 2);
            helper.AddTriangle(2, 3, 0);
        }
    }
}
