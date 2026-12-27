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
    private const int Segments = 96;
    private const int Rings = 40;
    private static readonly Vector2[] Directions = Circle();
    private float time, exit;
    private Vector2 center;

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
        var drift = new Vector2(0.046f * Mathf.Sin(time * 1.6f), 0.032f * Mathf.Sin(time * 2.3f));
        center = (focus - Vector2.one * 0.5f) * rectTransform.rect.size * (1f - enter)
            + drift * Screen.height * enter * (1f - exit);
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
        for (int ring = 0; ring <= Rings; ring++)
        {
            float t = (float)ring / Rings;
            float radius = ring == 0 ? 0f : 0.043f * Mathf.Pow(outer / 0.043f, t);
            float depth = Mathf.Pow(0.043f / Mathf.Max(radius, 0.043f), 0.65f);
            float spin = 0.025f * time + depth * 0.14f + 0.023f * Mathf.Sin(time * 1.55f + depth * 6f);
            float travel = depth * 0.88f + time * 0.18f + exit * 0.28f;
            float brightness = Mathf.Lerp(1f, 0.34f, Mathf.SmoothStep(0f, 1f, radius));
            float radial = radius / outer;
            float alpha = 1f - Mathf.SmoothStep(0f, 1f, 1.65f * exit - radial * 0.6f);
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

internal sealed class PortalStreaks : RawImage
{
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
        for (int i = 0; i < 240; i++)
        {
            float seed = Mathf.Repeat(i * 0.75487766f, 1f);
            float phase = Mathf.Repeat(i * 0.5698403f + time * (0.52f + seed * 0.53f), 1f);
            float angle = i * 2.399963f + 0.22f * phase - 0.14f * time;
            Vector2 ray = new(Mathf.Cos(angle), Mathf.Sin(angle));
            float radius = 0.048f / (1.025f - phase);
            Vector2 head = center + ray * (height * radius);
            Vector2 width = new Vector2(-ray.y, ray.x) * (1.2f + seed * radius * 1.8f) * (height / 720f);
            Vector2 tail = head - ray * (height * radius * radius * (0.15f + seed * 0.38f));
            Color light = seed < 0.36f ? new Color(1f, 0.76f, 0.42f) : new Color(0.77f, 0.95f, 1f);
            light.a = (1f - exit) * Mathf.Clamp01(phase * 2f);
            int k = mesh.currentVertCount;
            mesh.AddVert(head - width, light, Vector2.up);
            mesh.AddVert(head + width, light, Vector2.one);
            mesh.AddVert(tail + width, light, Vector2.right);
            mesh.AddVert(tail - width, light, Vector2.zero);
            mesh.AddTriangle(k, k + 1, k + 2);
            mesh.AddTriangle(k, k + 2, k + 3);
        }
    }
}
