using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

// The captured frame and the tunnel both use the normal uGUI material. No extra
// camera, CPU pixel readback or platform-specific shader bundle is needed.
internal sealed class PortalPull : RawImage
{
    private Vector2 focus;
    private float progress;

    internal void Animate(Vector2 origin, float enter)
    {
        focus = origin;
        progress = enter;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = rectTransform.rect;
        if (rect.height <= 0) return;
        const int columns = 48, rows = 30;
        Vector2 origin = rect.min + focus * rect.size;
        Vector2 target = Vector2.Lerp(origin, rect.center, progress);
        bool flip = SystemInfo.graphicsUVStartsAtTop;
        for (int y = 0; y <= rows; ++y)
        for (int x = 0; x <= columns; ++x)
        {
            Vector2 uv = new((float)x / columns, (float)y / rows);
            Vector2 p = (uv - focus) * rect.size;
            float radius = p.magnitude / rect.height;
            // The centre plunges in first. The edges follow with a small angular lag.
            float bend = progress / (0.25f + radius);
            float angle = 0.62f * bend;
            float scale = (1f - progress * progress) / (1f + bend);
            float cos = Mathf.Cos(angle) * scale, sin = Mathf.Sin(angle) * scale;
            var point = target + new Vector2(p.x * cos - p.y * sin, p.x * sin + p.y * cos);
            // Feather all four sides as they leave the viewport.
            Vector2 edge = uv * (Vector2.one - uv);
            float feather = 0.02f + 0.2f * Mathf.Clamp01(progress * 6f);
            float opacity = Mathf.SmoothStep(0f, 1f, edge.x / feather)
                * Mathf.SmoothStep(0f, 1f, edge.y / feather)
                * (1f - Mathf.SmoothStep(0f, 1f, progress * (0.95f + radius) - 0.06f));
            float vignette = (uv - Vector2.one * 0.5f).sqrMagnitude;
            opacity *= 1f - Mathf.SmoothStep(0f, 1f, (vignette - 0.08f) * 5f * Mathf.Clamp01(progress * 12f));
            if (flip) uv.y = 1f - uv.y;
            mesh.AddVert(point, new Color(1f, 1f, 1f, opacity), uv);
            if (x != 0 && y != 0) PortalTunnel.Join(mesh, columns + 1);
        }
    }
}

internal sealed class PortalTunnel : RawImage
{
    private const int Segments = 72;
    private const int Rings = 32;
    private static readonly Vector2[] Directions = Circle();
    private float time, exit;
    private Vector2 center;
    internal float GateSize { get; private set; }

    private static Vector2[] Circle()
    {
        var directions = new Vector2[Segments + 1];
        for (int i = 0; i < Segments; i++)
        {
            float angle = i * (2f * Mathf.PI / Segments);
            directions[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }
        directions[Segments] = directions[0];
        return directions;
    }

    internal Vector2 Animate(float age, Vector2 focus, float enter, float reveal)
    {
        time = age;
        exit = reveal;
        var drift = new Vector2(0.03f * Mathf.Sin(time * 1.6f), 0.021f * Mathf.Sin(time * 2.3f));
        var viewport = rectTransform.rect.size;
        center = (focus - Vector2.one * 0.5f) * viewport * (1f - enter)
            + drift * viewport.y * enter * (1f - exit);
        // Keep the single-pixel rune strokes stable as the gate drifts.
        center = new Vector2(Mathf.Round(center.x), Mathf.Round(center.y));
        GateSize = Mathf.Lerp(2f * Mathf.Round(viewport.y * 0.27f), viewport.magnitude * 3.2f, exit * exit);
        SetVerticesDirty();
        return center;
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = rectTransform.rect;
        if (rect.height <= 0) return;
        // Project a curved tube. Rings crowd together at the vanishing point,
        // while the same speed along its length becomes a rush past the camera.
        float outer = (rect.size.magnitude * 0.51f + center.magnitude) / rect.height;
        // Both gate sprites have a clear opening about a third of their width.
        // Reveal the destination through that opening before the frame flies past.
        float aperture = Mathf.Max(1f, GateSize * 0.17f) / rect.height;
        float open = Mathf.SmoothStep(0f, 1f, exit * 4f);
        float fade = 1f - Mathf.SmoothStep(0f, 1f, (exit - 0.5f) * 2f);
        for (int ring = 0; ring <= Rings; ring++)
        {
            float t = (float)ring / Rings;
            float radius = ring == 0 ? 0f : 0.043f * Mathf.Pow(outer / 0.043f, t);
            float depth = Mathf.Pow(0.043f / Mathf.Max(radius, 0.043f), 0.65f);
            float spin = 0.018f * time + depth * 0.12f + 0.012f * Mathf.Sin(time * 1.55f + depth * 6f);
            float travel = depth * 0.88f + time * 0.18f + exit * 0.28f;
            float brightness = Mathf.Lerp(1f, 0.44f, Mathf.SmoothStep(0f, 1f, radius))
                * Mathf.SmoothStep(0f, 1f, radius / 0.13f);
            float radial = radius / outer;
            float alpha = fade * (1f - open * Mathf.SmoothStep(0f, 1f, (1.15f - radius / aperture) * 2.5f));
            Color32 tint = new Color(brightness, brightness, brightness, alpha);
            Vector2 offset = center * (1f - radial);
            for (int i = 0; i <= Segments; i++)
            {
                var point = offset + Directions[i] * (radius * rect.height);
                mesh.AddVert(point, tint, new Vector2((float)i / Segments + spin, travel));
                if (i != 0 && ring != 0) Join(mesh, Segments + 1);
            }
        }
    }

    internal static void Join(VertexHelper mesh, int stride)
    {
        int i = mesh.currentVertCount - 1;
        mesh.AddTriangle(i - stride - 1, i - stride, i);
        mesh.AddTriangle(i - stride - 1, i, i - 1);
    }
}

internal sealed class PortalRunes : RawImage
{
    // The last two cells of the single-row atlas hold a square ember and its wake.
    private const int GlyphCount = 16, Ember = GlyphCount, Wake = Ember + 1;
    private Vector2 center;
    private float time, exit;

    internal void Animate(float age, Vector2 origin, float reveal)
    {
        time = age;
        center = origin;
        exit = reveal;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        float height = rectTransform.rect.height;
        float travel = time + 0.6f * exit * exit;
        for (int i = 0; i < 144; i++)
        {
            float seed = Mathf.Repeat(i * 0.75487766f, 1f);
            float phase = Mathf.Repeat(i * 0.5698403f + travel * (0.5f + 0.095f * (i % 5)), 1f);
            float angle = i * 2.399963f + 0.28f * phase - 0.11f * time;
            Vector2 ray = new(Mathf.Cos(angle), Mathf.Sin(angle));
            float radius = 0.032f * Mathf.Pow(43f, phase);
            Vector2 head = center + ray * (height * radius);
            float size = height * (0.004f + radius * (0.009f + 0.025f * seed));
            float alpha = (1f - exit) * (0.6f + seed * 0.4f) * Mathf.Clamp01(phase * 4f);
            Vector2 tail = ray * (height * radius * radius * (0.12f + seed * 0.13f));
            if (radius > 0.16f) Quad(mesh, Wake, head - tail, tail, size * 0.58f, alpha);
            Quad(mesh, Ember, head, Vector2.up * size, size, alpha);
        }

        // Ten evenly spaced depths at each of three speeds keep the runes
        // distributed even during a long load. Bank them without flipping them.
        const int tracks = 30;
        for (int i = 0; i < tracks; i++)
        {
            float seed = Mathf.Repeat(i * 0.618034f, 1f);
            float cycle = (i * 17 % tracks) / (float)tracks + travel * (0.43f + 0.07f * (i % 3));
            float phase = Mathf.Repeat(cycle, 1f);
            float angle = i * (2f * Mathf.PI / tracks) + 0.23f * phase - 0.11f * time;
            Vector2 ray = new(Mathf.Cos(angle), Mathf.Sin(angle));
            float radius = 0.14f * Mathf.Pow(9f, phase);
            Vector2 point = center + ray * (radius * height);
            float size = height * radius * (0.10f + seed * 0.035f);
            float alpha = (1f - exit) * Mathf.SmoothStep(0f, 1f, phase * 4f)
                * (0.86f - 0.24f * seed) * Mathf.SmoothStep(0f, 1f, (1f - phase) * 4f);
            Vector2 tail = ray * (size * (1f + phase));
            Quad(mesh, Wake, point - tail, tail, size * 0.74f, alpha * 0.65f);
            var up = new Vector2(0.4f * ray.x, 1f) * size;
            int rune = (i * 7 + Mathf.FloorToInt(cycle) * 3) % GlyphCount;
            Quad(mesh, rune, point, up, size, alpha);
        }
    }

    private static void Quad(VertexHelper mesh, int cell, Vector2 point, Vector2 up, float width, float alpha)
    {
        Vector2 right = new Vector2(up.y, -up.x).normalized * width;
        float u0 = (float)cell / (GlyphCount + 2), u1 = (float)(cell + 1) / (GlyphCount + 2);
        Color32 color = new Color(1f, 1f, 1f, alpha);
        int k = mesh.currentVertCount;
        mesh.AddVert(point - right + up, color, new Vector2(u0, 1f));
        mesh.AddVert(point + right + up, color, new Vector2(u1, 1f));
        mesh.AddVert(point + right - up, color, new Vector2(u1, 0f));
        mesh.AddVert(point - right - up, color, new Vector2(u0, 0f));
        mesh.AddTriangle(k, k + 1, k + 2);
        mesh.AddTriangle(k, k + 2, k + 3);
    }
}
