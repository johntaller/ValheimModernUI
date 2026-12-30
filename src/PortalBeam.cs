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
    private readonly List<(Vector2 from, Vector2 to, Vector2 head, float fade)> lines = new();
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

    internal void Add(Minimap map, Rect uv, Vector3 from, Vector3 to, Vector3 head, float progress)
    {
        if (uv.width <= 0 || uv.height <= 0) return;
        Vector2 Point(Vector3 position)
        {
            WorldToMap(map, position, out float x, out float y);
            return (new Vector2(x, y) - uv.min) / uv.size;
        }
        lines.Add((Point(from), Point(to), Point(head), Mathf.Clamp01(6 * Mathf.Min(progress, 1 - progress))));
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var rect = rectTransform.rect;
        foreach (var line in lines)
        {
            Vector2 a = rect.min + line.from * rect.size;
            Vector2 b = rect.min + line.to * rect.size;
            Vector2 head = rect.min + line.head * rect.size;
            Vector2 axis = (b - a).normalized;
            if (axis == Vector2.zero) continue;
            float lo = 0, hi = (b - a).magnitude;
            if (round)
            {
                float radius = rect.width * 0.46f;
                float center = Vector2.Dot(rect.center - a, axis);
                float span = radius * radius - (a + axis * center - rect.center).sqrMagnitude;
                if (span <= 0) continue;
                float half = Mathf.Sqrt(span);
                lo = Mathf.Max(lo, center - half);
                hi = Mathf.Min(hi, center + half);
            }
            else if (!Clip(a.x, axis.x, rect.xMin, rect.xMax, ref lo, ref hi) ||
                     !Clip(a.y, axis.y, rect.yMin, rect.yMax, ref lo, ref hi)) continue;
            if (hi <= lo) continue;

            float scale = round ? 0.65f : 1;
            Vector2 normal = new Vector2(-axis.y, axis.x) * scale;
            float peak = Vector2.Dot(head - a, axis);
            float width = 60 * scale;
            int first = mesh.currentVertCount;
            Slice(lo);
            if (peak - width > lo && peak - width < hi) Slice(peak - width);
            if (peak > lo && peak < hi) Slice(peak);
            if (peak + width > lo && peak + width < hi) Slice(peak + width);
            Slice(hi);

            void Slice(float distance)
            {
                float pulse = Mathf.Clamp01(1 - Mathf.Abs(distance - peak) / width);
                Vector2 p = a + axis * distance;
                Vector2 n = normal * (1 + pulse * 0.65f);
                float alpha = line.fade * (0.46f + pulse * 0.5f);
                Color rim = new Color(1, 0.22f, 0.05f, 0);
                Color glow = new Color(1, 0.44f, 0.12f, alpha * 0.65f);
                int start = mesh.currentVertCount;
                mesh.AddVert(p - n * 4, rim, Vector2.zero);
                mesh.AddVert(p - n, glow, Vector2.zero);
                mesh.AddVert(p, new Color(1, 0.92f, 0.73f, alpha), Vector2.zero);
                mesh.AddVert(p + n, glow, Vector2.zero);
                mesh.AddVert(p + n * 4, rim, Vector2.zero);
                if (start == first) return;
                for (int i = start; i < start + 4; i++)
                {
                    mesh.AddTriangle(i - 5, i - 4, i);
                    mesh.AddTriangle(i, i - 4, i + 1);
                }
            }
        }
    }

    private static bool Clip(float origin, float direction, float min, float max, ref float lo, ref float hi)
    {
        if (Mathf.Abs(direction) < 0.000001f) return origin >= min && origin <= max;
        float a = (min - origin) / direction, b = (max - origin) / direction;
        lo = Mathf.Max(lo, Mathf.Min(a, b));
        hi = Mathf.Min(hi, Mathf.Max(a, b));
        return lo < hi;
    }
}
