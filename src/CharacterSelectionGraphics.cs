using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class CharacterSelectionShade : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var box = rectTransform.rect;
        const int strips = 58;
        var left = new Color32(16, 29, 32, 243);
        var edge = new Color32(24, 35, 38, 229);
        for (int i = 0; i <= strips; i++)
        {
            float t = (float)i / strips;
            float cut = Mathf.Lerp(0.246f, 0.384f, t)
                + Mathf.PerlinNoise(t * 25, 4) * 0.012f - 0.006f
                + Mathf.PerlinNoise(t * 79, 10) * 0.004f - 0.002f;
            float y = Mathf.Lerp(box.yMin, box.yMax, t);
            mesh.AddVert(new Vector2(box.xMin, y), left, Vector2.zero);
            mesh.AddVert(new Vector2(box.xMin + box.width * cut, y), edge, Vector2.zero);
            if (i == 0) continue;
            int first = (i - 1) * 2;
            mesh.AddTriangle(first, first + 2, first + 1);
            mesh.AddTriangle(first + 1, first + 2, first + 3);
        }
    }
}
