using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class PortalBeam : MaskableGraphic
{
    private delegate void Project(Minimap map, Vector3 position, out float x, out float y);
    private static readonly Project WorldToMap = AccessTools.MethodDelegate<Project>(
        AccessTools.Method(typeof(Minimap), "WorldToMapPoint"));
    private readonly List<(Vector2 from, Vector2 to, Vector2 bend, float progress)> lines = new();
    private bool round;

    internal static PortalBeam Create(RectTransform parent, bool round)
    {
        var rect = ItemUi.Rect(parent, "PortalBeam");
        ItemUi.Stretch(rect, Vector2.zero, Vector2.zero);
        var beam = rect.gameObject.AddComponent<PortalBeam>();
        beam.raycastTarget = false;
        beam.round = round;
        return beam;
    }

    internal void Clear()
    {
        if (lines.Count == 0) return;
        lines.Clear();
        SetVerticesDirty();
    }

    internal void Add(Minimap map, Rect uv, Vector3 from, Vector3 to, Vector3 bend, float progress)
    {
        if (uv.width <= 0 || uv.height <= 0) return;
        Vector2 Point(Vector3 position)
        {
            WorldToMap(map, position, out float x, out float y);
            return (new Vector2(x, y) - uv.min) / uv.size;
        }
        var origin = Point(from);
        lines.Add((origin, Point(to), Point(from + bend) - origin, progress));
        SetVerticesDirty();
    }

    internal static float Arc(float t) => 4 * t * (1 - t);

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = rectTransform.rect;
        float scale = round ? 0.75f : 1;
        float time = Time.unscaledTime;
        foreach (var line in lines)
        {
            Vector2 a = rect.min + line.from * rect.size;
            Vector2 delta = (line.to - line.from) * rect.size;
            Vector2 bend = line.bend * rect.size;
            float length = delta.magnitude;
            if (length < 1) continue;

            // Project the viewport onto the chord so a long trip at high zoom
            // costs the same as a short one. Include any non-square UV stretch.
            Vector2 dir = delta / length;
            float center = Vector2.Dot(rect.center - a, dir);
            float reach = Mathf.Abs(dir.x) * rect.width * 0.5f + Mathf.Abs(dir.y) * rect.height * 0.5f
                + Mathf.Abs(Vector2.Dot(bend, dir));
            float lo = Mathf.Max(0, center - reach);
            float hi = Mathf.Min(length, center + reach);
            if (hi <= lo) continue;
            int steps = Mathf.Clamp(Mathf.CeilToInt((hi - lo) / (5 * scale)), 12, 144);
            float fade = Mathf.Clamp01(7 * Mathf.Min(line.progress, 1 - line.progress));
            float peak = Mathf.SmoothStep(0, 1, line.progress) * length;
            bool connected = false;
            for (int i = 0; i <= steps; i++)
            {
                float distance = Mathf.Lerp(lo, hi, (float)i / steps);
                float t = distance / length;
                Vector2 p = a + delta * t + bend * Arc(t);
                float edge = Edge(rect, p);
                if (edge < 1)
                {
                    connected = false;
                    continue;
                }
                Vector2 tangent = (delta + bend * (4 - 8 * t)).normalized;
                Vector2 normal = new Vector2(-tangent.y, tangent.x) * Mathf.Min(scale, edge / 8);
                float pulse = Mathf.Clamp01(1 - Mathf.Abs(distance - peak) / (60 * scale));
                float phase = distance / (14 * scale) - time * 5;
                float alpha = fade * Mathf.Clamp01(edge / 8) * (0.62f + 0.38f * pulse);
                float spread = Mathf.Min(1, Mathf.Min(distance, length - distance) / 18);
                float weave = Mathf.Sin(phase) * spread * (4 + 2 * pulse);

                // Two fine strands cross the amber core in opposite phases.
                int column = 0;
                Color rim = new Color(1, 0.16f, 0.02f, 0);
                Color glow = new Color(1, 0.39f, 0.07f, alpha * 0.65f);
                float width = 1 + pulse * 0.55f;
                Vertex(-5 * width, rim);
                Vertex(-width, glow);
                Vertex(0, new Color(1, 0.94f, 0.76f, alpha));
                Vertex(width, glow);
                Vertex(5 * width, rim);
                Strand(weave, new Color(1, 0.72f, 0.28f, alpha * 0.86f));
                Strand(-weave, new Color(1, 0.36f, 0.08f, alpha * 0.75f));
                connected = true;

                void Strand(float offset, Color color)
                {
                    Vertex(offset - 1, rim);
                    Vertex(offset, color);
                    Vertex(offset + 1, rim);
                }

                void Vertex(float offset, Color color)
                {
                    mesh.AddVert(p + normal * offset, color, Vector2.zero);
                    if (connected && column != 0 && column != 5 && column != 8) PortalTunnel.Join(mesh, 11);
                    column++;
                }
            }

            // Small travelling flecks, spaced in map pixels rather than world metres.
            float spacing = 44 * scale;
            for (float d = lo + Mathf.Repeat(time * 32 * scale - lo, spacing); d < hi; d += spacing)
            {
                float t = d / length;
                Vector2 tangent = (delta + bend * (4 - 8 * t)).normalized;
                Vector2 normal = new(-tangent.y, tangent.x);
                float phase = d / spacing * 2.4f - time;
                Vector2 p = a + delta * t + bend * Arc(t) + normal * (Mathf.Sin(phase) * 7 * scale);
                if (Edge(rect, p) < 4) continue;
                float light = fade * (0.6f + 0.4f * Mathf.Cos(phase * 2));
                Color gold = new Color(1, 0.84f, 0.42f, light);
                Color ember = new Color(1, 0.34f, 0.06f, 0);
                int start = mesh.currentVertCount;
                mesh.AddVert(p - tangent * (4 * scale), ember, Vector2.zero);
                mesh.AddVert(p + normal * scale, gold, Vector2.zero);
                mesh.AddVert(p + tangent * (2 * scale), ember, Vector2.zero);
                mesh.AddVert(p - normal * scale, gold, Vector2.zero);
                mesh.AddTriangle(start, start + 1, start + 3);
                mesh.AddTriangle(start + 1, start + 2, start + 3);
            }
        }
    }

    private float Edge(Rect rect, Vector2 p)
    {
        Vector2 offset = p - rect.center;
        return round ? rect.width * 0.46f - offset.magnitude :
            Mathf.Min(rect.width * 0.5f - Mathf.Abs(offset.x), rect.height * 0.5f - Mathf.Abs(offset.y));
    }
}
