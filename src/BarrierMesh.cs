using System.Collections.Generic;
using UnityEngine;

namespace ValheimNewUI;

internal sealed class BarrierMesh
{
    private readonly List<Vector3> vertices = new();
    private readonly List<Color> colors = new();
    private readonly List<int> triangles = new();

    // One camera-facing mesh. Only rebuild when the absorbed damage changes.
    internal void Build(Mesh mesh, float wear)
    {
        vertices.Clear();
        colors.Clear();
        triangles.Clear();
        var tint = Color.Lerp(new Color(1f, .33f, .12f), new Color(1f, .10f, .035f),
            Mathf.SmoothStep(0, 1, (wear - .55f) / .35f));
        var core = Color.Lerp(tint, new Color(1f, .85f, .52f), .62f);

        void Stroke(Vector2 a, Vector2 b, float width, Color color, float alpha)
        {
            var n = Vector2.Perpendicular((b - a).normalized) * width * .5f;
            int k = vertices.Count;
            vertices.Add(a - n);
            vertices.Add(a + n);
            vertices.Add(b + n);
            vertices.Add(b - n);
            color.a = alpha;
            for (int j = 0; j < 4; j++) colors.Add(color);
            triangles.Add(k); triangles.Add(k + 1); triangles.Add(k + 2);
            triangles.Add(k); triangles.Add(k + 2); triangles.Add(k + 3);
        }

        static Vector2 Point(float degrees, float radius)
        {
            float angle = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }

        for (int i = 0; i < 4; i++)
        {
            float angle = 45 + 90 * i;
            float charge = Mathf.Clamp01((1 - wear) * 4 - i);
            var radial = Point(angle, 1);
            var tangent = Vector2.Perpendicular(radial);
            for (int side = -1; side <= 1; side += 2)
            {
                var tip = radial * 1.052f;
                var corner = radial + tangent * (.077f * side);
                var inner = radial * .948f;
                Stroke(tip, corner, .013f, core, .23f + .49f * charge);
                Stroke(corner, inner, .013f, core, .23f + .49f * charge);
                Stroke(radial, radial + tangent * (.034f * side), .035f, tint, charge);
                for (int j = 0; j < 31; j++)
                {
                    float fade = 1 - j / 31f;
                    var a = Point(angle + side * (4 + j), 1);
                    var b = Point(angle + side * (5 + j), 1);
                    Stroke(a, b, .059f, tint, .075f * fade);
                    Stroke(a, b, .013f, tint, fade * (.20f + .32f * charge));
                }
            }

            // Stable branching paths grow inwards, leaving the central view clear.
            float length = Mathf.Clamp01(wear * 4 - i);
            if (length <= 0) continue;
            var random = new System.Random(73 + i);
            var start = radial * .948f;
            for (int j = 0; j < 8; j++)
            {
                float progress = Mathf.Clamp01(length * 8 - j);
                if (progress <= 0) break;
                var end = start - radial * .034f + tangent * ((float)random.NextDouble() * .11f - .055f);
                var p = Vector2.Lerp(start, end, progress);
                Stroke(start, p, .041f, tint, .18f);
                Stroke(start, p, .016f - .001f * j, core, .93f);
                if (j == 2 || j == 4)
                {
                    var fork = start + tangent * (j == 2 ? .062f : -.068f) * progress;
                    Stroke(start, fork, .011f, core, .82f);
                    Stroke(fork, fork - radial * (.052f * progress), .009f, tint, .75f);
                }
                start = end;
            }
        }
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
    }
}
