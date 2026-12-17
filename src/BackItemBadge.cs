using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

// A shoulder silhouette and a diagonal sword, drawn on the same canvas as the slot edge.
internal sealed class BackItemBadge : MaskableGraphic
{
    internal static BackItemBadge Create(RectTransform slot, float scale)
    {
        var rect = ItemUi.Rect(slot, "NewUI_OnBack");
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
        rect.anchoredPosition = -Vector2.one * (4 * scale);
        rect.sizeDelta = Vector2.one * (22 * scale);
        var badge = rect.gameObject.AddComponent<BackItemBadge>();
        badge.raycastTarget = false;
        badge.enabled = false;
        return badge;
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var rect = rectTransform.rect;
        float unit = rect.width / 22;
        var dark = new Color32(21, 25, 28, 255);
        var gold = new Color32(255, 207, 106, 255);

        Disc(0, 0, 11, dark);
        Disc(-1, 4.5f, 3, ItemUi.Ink);
        Quad(new(-8, -4), new(-7, 0), new(5, 0), new(6, -4), ItemUi.Ink);
        Quad(new(-7, 0), new(-3, 1), new(1, 1), new(5, 0), ItemUi.Ink);
        Quad(new(-5, -7), new(-6, -4), new(4, -4), new(3, -7), ItemUi.Ink);

        // Dark separation keeps the blade legible across the light tunic.
        Quad(new(-8, -4), new(3, 7), new(7, 3), new(-4, -8), dark);
        Quad(new(-6, -4), new(2.5f, 4.5f), new(4.5f, 2.5f), new(-4, -6), gold);
        Quad(new(-7, -7), new(-6, -4), new(-5, -5), new(-4, -6), gold);
        Quad(new(2.5f, 4), new(6, 7.5f), new(7.5f, 6), new(4, 2.5f), gold);
        Quad(new(0, 5.5f), new(1.5f, 7), new(7, 1.5f), new(5.5f, 0), gold);

        void Disc(float x, float y, float radius, Color32 tint)
        {
            int start = mesh.currentVertCount;
            Vector2 center = rect.center + new Vector2(x, y) * unit;
            mesh.AddVert(center, tint, Vector2.zero);
            for (int i = 0; i <= 24; i++)
            {
                float a = i * (Mathf.PI / 12);
                mesh.AddVert(center + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * (radius * unit), tint, Vector2.zero);
                if (i > 0) mesh.AddTriangle(start, start + i, start + i + 1);
            }
        }

        void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 tint)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(rect.center + a * unit, tint, Vector2.zero);
            mesh.AddVert(rect.center + b * unit, tint, Vector2.zero);
            mesh.AddVert(rect.center + c * unit, tint, Vector2.zero);
            mesh.AddVert(rect.center + d * unit, tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
