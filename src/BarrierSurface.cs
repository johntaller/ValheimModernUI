using UnityEngine;

namespace ValheimNewUI;

// A translucent shell with a travelling rim and small embers, all in one dynamic mesh.
internal sealed class BarrierSurface
{
    private const int Sides = 80, Bands = 32, Embers = 24;
    private const int ShellCount = Sides * (Bands + 1);
    private readonly Vector3[] points = new Vector3[ShellCount + Embers * 4];
    private readonly Color[] colors = new Color[ShellCount + Embers * 4];
    private readonly Vector2[] directions = new Vector2[Sides];
    private float nextFrame;
    internal readonly Mesh Mesh = new() { name = "NewUI_BarrierSurface" };

    internal BarrierSurface()
    {
        var indices = new int[(Sides * Bands + Embers) * 6];
        int cursor = 0;
        void Quad(int a, int b, int c, int d)
        {
            indices[cursor++] = a; indices[cursor++] = b; indices[cursor++] = c;
            indices[cursor++] = a; indices[cursor++] = c; indices[cursor++] = d;
        }

        for (int i = 0; i < Sides; i++)
        {
            float angle = 2 * Mathf.PI * i / Sides;
            directions[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            for (int j = 0; j < Bands; j++)
            {
                int a = j * Sides + i, b = j * Sides + (i + 1) % Sides;
                Quad(a, b, b + Sides, a + Sides);
            }
        }
        for (int i = ShellCount; i < points.Length; i += 4) Quad(i, i + 1, i + 2, i + 3);
        Mesh.MarkDynamic();
        Mesh.vertices = points;
        Mesh.triangles = indices;
        Mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2.3f);
    }

    internal void Update(float time)
    {
        if (time < nextFrame) return;
        nextFrame = time + 1f / 30;
        for (int j = 0; j <= Bands; j++)
        {
            float latitude = Mathf.PI * (j / (float)Bands - .5f);
            float radius = Mathf.Cos(latitude), depth = Mathf.Sin(latitude);
            float rim = Mathf.Pow(radius, 26);
            float falloff = radius * radius * radius;
            for (int i = 0; i < Sides; i++)
            {
                int k = j * Sides + i;
                float angle = i * (2 * Mathf.PI / Sides);
                float swell = Mathf.Sin(angle * 3 - time * 1.65f + depth * 6);
                float ripple = Mathf.Sin(15 * latitude + 2.4f * swell + 2 * angle + time);
                float glint = (.5f + .5f * swell) * rim;
                var xy = directions[i] * (radius * (.986f + .016f * swell));
                points[k] = new Vector3(xy.x, xy.y, depth);
                float mist = .012f + .020f * Mathf.Max(0, ripple) + .060f * glint;
                colors[k] = new Color(1, .26f + .21f * glint, .08f, falloff * mist);
            }
        }

        for (int i = 0; i < Embers; i++)
        {
            float phase = Mathf.Repeat(time * .31f + i * .618f, 1);
            float angle = i * 2.4f + phase * .42f + .16f * time;
            var radial = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            var tangent = Vector2.Perpendicular(radial);
            float depth = .48f * Mathf.Sin(i * 8 + phase * 3);
            var xy = radial * (Mathf.Sqrt(1 - depth * depth) + .08f * (phase - .5f));
            var center = new Vector3(xy.x, xy.y, depth);
            float pulse = Mathf.Sin(phase * Mathf.PI);
            int k = ShellCount + i * 4;
            var x = (Vector3)radial * (.010f * pulse);
            var y = (Vector3)tangent * (.024f * pulse);
            points[k] = center - x; points[k + 1] = center + y;
            points[k + 2] = center + x; points[k + 3] = center - y;
            for (int n = 0; n < 4; n++) colors[k + n] = new Color(1, .64f, .29f, .68f * pulse);
        }
        Mesh.vertices = points;
        Mesh.colors = colors;
    }
}
