using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class GoldFrame : MaskableGraphic
{
    private bool pulse;

    internal static GoldFrame Create(Transform parent, bool pulse)
    {
        var rect = ItemUi.Rect(parent, pulse ? "NewDiscovery" : "PinnedOutline");
        ItemUi.Stretch(rect, Vector2.one, -Vector2.one);
        var frame = rect.gameObject.AddComponent<GoldFrame>();
        frame.raycastTarget = false;
        frame.pulse = pulse;
        frame.color = new Color32(255, 202, 97, 255);
        return frame;
    }

    private void Update()
    {
        if (pulse) canvasRenderer.SetAlpha(0.7f + 0.3f * Mathf.Sin(Time.unscaledTime * 4));
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var r = rectTransform.rect;
        float w = r.width, h = r.height;
        Quad(0, 0, w, 2, color);
        Quad(0, h - 2, w, h, color);
        Quad(0, 2, 2, h - 2, color);
        Quad(w - 2, 2, w, h - 2, color);
        if (pulse)
        {
            Quad(2, 2, w - 2, h - 2, new Color(1, 0.67f, 0.12f, 0.18f));
            Quad(w - 9, h - 9, w, h, color);
        }

        void Quad(float x, float y, float right, float top, Color tint)
        {
            int n = mesh.currentVertCount;
            mesh.AddVert(r.min + new Vector2(x, y), tint, Vector2.zero);
            mesh.AddVert(r.min + new Vector2(x, top), tint, Vector2.zero);
            mesh.AddVert(r.min + new Vector2(right, top), tint, Vector2.zero);
            mesh.AddVert(r.min + new Vector2(right, y), tint, Vector2.zero);
            mesh.AddTriangle(n, n + 1, n + 2);
            mesh.AddTriangle(n, n + 2, n + 3);
        }
    }
}
