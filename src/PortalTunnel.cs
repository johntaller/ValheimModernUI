using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

// The captured frame and the tunnel both use the normal uGUI material. No extra
// camera, CPU pixel readback or platform-specific shader bundle is needed.
internal sealed class PortalPull : RawImage
{
    private const int Segments = 112;
    private static readonly Vector2[] Directions = PortalTunnel.Circle(Segments);
    private Vector2 focus, center;
    private float progress, aperture;

    internal void Animate(Vector2 origin, Vector2 target, float radius, float enter)
    {
        focus = origin;
        center = target;
        progress = enter;
        aperture = radius;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = rectTransform.rect;
        if (rect.height <= 0 || rect.width <= 0) return;
        const int rings = 44;
        float outer = (0.51f * rect.size.magnitude + center.magnitude) / rect.height;
        float travel = progress * (0.25f + 0.75f * progress);
        float reveal = Mathf.SmoothStep(0f, 1f, progress / 0.3f);
        float retreat = Mathf.SmoothStep(0f, 1f, (progress - 0.25f) / 0.75f);
        float front = Mathf.Lerp(outer + 0.32f, 0f, retreat);
        float aspect = rect.height / rect.width;
        bool flip = SystemInfo.graphicsUVStartsAtTop;

        // Sample the captured view backwards along a spiral into the portal.
        // Equal areas flow through successive circles, accelerating near the rim.
        for (int ring = 0; ring <= rings; ring++)
        {
            float t = (float)ring / rings;
            float radius = outer * t * (0.4f + 0.6f * t);
            float source = Mathf.Sqrt(radius * radius + travel * travel);
            float twist = 2.95f * (Mathf.Atan(source * 4f) - Mathf.Atan(radius * 4f));
            float cos = Mathf.Cos(twist), sin = Mathf.Sin(twist);
            float rim = Mathf.SmoothStep(0f, 1f, (radius * rect.height / aperture - 0.8f) * 2.8f);
            float alpha = Mathf.Lerp(1f, rim, reveal) * Mathf.SmoothStep(0f, 1f, (front - radius) / 0.32f);
            float heat = Mathf.Clamp01(0.55f * retreat + 0.25f * twist);
            for (int i = 0; i <= Segments; i++)
            {
                var ray = Directions[i];
                var point = center + ray * (radius * rect.height);
                var uv = focus + new Vector2((ray.x * cos + ray.y * sin) * aspect, ray.y * cos - ray.x * sin) * source;
                // Blend the stretched outermost pixels into the tunnel.
                float edge = Mathf.Max(Mathf.Abs(uv.x - 0.5f), Mathf.Abs(uv.y - 0.5f));
                float fade = Mathf.SmoothStep(0f, 1f, (edge - 0.5f + 0.14f * reveal) / 0.14f);
                if (flip) uv.y = 1f - uv.y;
                Color32 tint = new Color(1f, 1f - 0.32f * heat, 1f - 0.7f * heat, alpha * (1f - fade));
                mesh.AddVert(point, tint, uv);
                if (i != 0 && ring != 0) PortalTunnel.Join(mesh, Segments + 1);
            }
        }
    }
}

internal sealed class PortalTunnel : RawImage
{
    private const int Segments = 72;
    private const int Rings = 32;
    private static readonly Vector2[] Directions = Circle(Segments);
    private float time, exit;
    private Vector2 center;
    internal float RingRadius { get; private set; }

    internal static Vector2[] Circle(int segments)
    {
        var directions = new Vector2[segments + 1];
        for (int i = 0; i < segments; i++)
        {
            float angle = i * (2f * Mathf.PI / segments);
            directions[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }
        directions[segments] = directions[0];
        return directions;
    }

    internal Vector2 Animate(float age, Vector2 focus, float entranceRadius, float enter, float reveal)
    {
        time = age;
        exit = reveal;
        var drift = new Vector2(0.03f * Mathf.Sin(time * 1.6f), 0.021f * Mathf.Sin(time * 2.3f));
        var viewport = rectTransform.rect.size;
        float approach = Mathf.SmoothStep(0f, 1f, enter);
        center = (focus - Vector2.one * 0.5f) * viewport * (1f - approach)
            + drift * viewport.y * approach * (1f - exit);
        float radius = Mathf.SmoothStep(entranceRadius, 0.1f, enter / 0.55f);
        RingRadius = Mathf.Lerp(viewport.y * radius, viewport.magnitude * 0.56f, exit * exit);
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
        // The destination opens inside the moving ring of light.
        float aperture = Mathf.Max(1f, RingRadius) / rect.height;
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
                * Mathf.SmoothStep(0f, 1f, (radius - 0.052f) / 0.09f);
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

internal sealed class PortalGlow : MaskableGraphic
{
    // Radial falloff from the dim centre through the hot core into the haze.
    private static readonly (float offset, Color32 color)[] Profile =
    {
        (-1.00f, new Color32(172, 37, 10, 52)),
        (-0.58f, new Color32(255, 54, 14, 54)),
        (-0.38f, new Color32(255, 68, 23, 102)),
        (-0.19f, new Color32(255, 105, 38, 182)),
        (-0.10f, new Color32(255, 177, 82, 244)),
        (-0.04f, new Color32(255, 221, 159, 255)),
        ( 0.02f, new Color32(255, 239, 199, 255)),
        ( 0.09f, new Color32(255, 199, 121, 250)),
        ( 0.18f, new Color32(255, 120, 45, 193)),
        ( 0.32f, new Color32(255, 79, 24, 98)),
        ( 0.56f, new Color32(255, 63, 12, 36)),
        ( 0.95f, new Color32(255, 54, 8, 0))
    };

    private Vector2 center;
    private float time, radius;

    internal void Animate(float age, Vector2 origin, float ringRadius, float enter, float exit)
    {
        time = age;
        center = origin;
        radius = ringRadius;
        float fade = 1f - Mathf.SmoothStep(0f, 1f, (exit - 0.22f) / 0.74f);
        canvasRenderer.SetAlpha(Mathf.SmoothStep(0f, 1f, enter / 0.26f) * fade);
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        const int segments = 96;
        for (int i = 0; i <= segments; i++)
        {
            float angle = (i % segments) * (2f * Mathf.PI / segments);
            Vector2 ray = new(Mathf.Cos(angle), Mathf.Sin(angle));
            // Uneven bands of light travel around the opening without moving its centre.
            float wave = Mathf.Sin(3f * angle - time * 3.4f);
            float ripple = Mathf.Sin(7f * angle + time * 4.1f) + 0.5f * Mathf.Sin(17f * angle - time * 5f);
            float core = 1f + 0.017f * wave + 0.012f * ripple;
            float width = 1f + 0.22f * wave + 0.14f * ripple;
            for (int j = 0; j < Profile.Length; j++)
            {
                var (offset, tint) = Profile[j];
                var point = j == 0 ? center : center + ray * (radius * (core + offset * width));
                mesh.AddVert(point, tint, Vector2.zero);
                if (i != 0 && j != 0) PortalTunnel.Join(mesh, Profile.Length);
            }
        }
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
