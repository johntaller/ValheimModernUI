using System.Collections.Generic;
using UnityEngine;

namespace ValheimNewUI;

// Sort whole nameplates and workshop timers together under EnemyHud's canvas.
internal sealed class WorldIndicator : MonoBehaviour
{
    private static readonly List<WorldIndicator> active = new();
    private static readonly System.Comparison<WorldIndicator> ByDistance = Compare;
    internal Transform Source;
    private float distance;

    private void OnEnable() => active.Add(this);
    private void OnDisable() => active.Remove(this);

    internal static void Sort(Player player)
    {
        if (!player || active.Count < 2) return;
        var origin = player.transform.position;
        foreach (var indicator in active)
            indicator.distance = indicator.Source ? (indicator.Source.position - origin).sqrMagnitude : float.MaxValue;
        active.Sort(ByDistance);
        // Keep other HUD children (including the boss bar) above the floating labels.
        for (int i = 0; i < active.Count; i++)
        {
            var rect = active[i].transform;
            if (rect.GetSiblingIndex() != i) rect.SetSiblingIndex(i);
        }
    }

    private static int Compare(WorldIndicator a, WorldIndicator b)
    {
        int order = b.distance.CompareTo(a.distance);
        return order != 0 ? order : a.GetInstanceID().CompareTo(b.GetInstanceID());
    }
}
