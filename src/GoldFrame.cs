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
        float edge = Mathf.Min(12, Mathf.Min(w, h) * 0.3f);
        Color glow = new Color(1, 0.59f, 0.08f, pulse ? 0.38f : 0.25f);
        Color clear = new Color(1, 0.59f, 0.08f, 0);
        Color light = new Color32(255, 236, 168, 255);
        for (int side = 0; side < 2; side++)
        {
            float x = side * w;
            float dx = x == 0 ? 1 : -1;
            Strip(new(x, 0), new(x, h), new(x + dx * edge, h), new(x + dx * edge, 0), glow, clear);
            for (int end = 0; end < 2; end++)
            {
                float y = end * h;
                float dy = y == 0 ? 1 : -1;
                Vector2 P(float u, float v) => new(x + u * dx, y + v * dy);
                Strip(P(0, 4), P(4, 0), P(5, 2), P(2, 5), light, color);
                Strip(P(4, 0), P(edge * 1.65f, 0), P(edge * 1.65f, 0), P(4, 2), color, color);
                Strip(P(0, 4), P(0, edge), P(0, edge), P(2, 4), color, color);
            }
        }
        Strip(new(0, 0), new(w, 0), new(w, edge), new(0, edge), glow, clear);
        Strip(new(0, h), new(w, h), new(w, h - edge), new(0, h - edge), glow, clear);
        float cx = w - 9;
        if (!pulse)
        {
            Strip(new(cx - 6, h), new(cx + 6, h), new(cx + 6, h - 12), new(cx - 6, h - 12),
                color, new Color32(170, 94, 20, 255));
            Strip(new(cx - 6, h - 12), new(cx + 6, h - 12), new(cx, h - 18), new(cx, h - 18),
                new Color32(170, 94, 20, 255), color);
        }
        Diamond(6, new Color32(68, 43, 16, 255));
        Diamond(4.5f, light);
        Diamond(2, color);

        void Diamond(float d, Color tint)
        {
            float y = h - 8;
            Strip(new(cx - d, y), new(cx, y + d), new(cx + d, y), new(cx, y - d), tint, tint);
        }

        void Strip(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color start, Color end)
        {
            int n = mesh.currentVertCount;
            mesh.AddVert(r.min + a, start, Vector2.zero);
            mesh.AddVert(r.min + b, start, Vector2.zero);
            mesh.AddVert(r.min + c, end, Vector2.zero);
            mesh.AddVert(r.min + d, end, Vector2.zero);
            mesh.AddTriangle(n, n + 1, n + 2);
            mesh.AddTriangle(n, n + 2, n + 3);
        }
    }
}
