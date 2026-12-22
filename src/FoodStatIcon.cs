using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

internal enum FoodStat { None, Health, Stamina, Eitr }

// Small, font-independent silhouettes on the 18-unit button icon grid.
internal sealed class FoodStatIcon : MaskableGraphic
{
    private static readonly Vector2[] Heart =
    {
        new(0, 5), new(3, 8), new(6, 8), new(9, 5), new(9, 2), new(7, -1),
        new(0, -8), new(-7, -1), new(-9, 2), new(-9, 5), new(-6, 8), new(-3, 8)
    };
    private static readonly Vector2[] Bolt =
    {
        new(-7, -2), new(0, 9), new(6, 9), new(1, 2), new(7, 2), new(-4, -9), new(-1, -2)
    };
    private static readonly Vector2[] Drop =
    {
        new(0, 9), new(6, 0), new(6, -4), new(4, -7), new(0, -9),
        new(-4, -7), new(-6, -4), new(-6, 0)
    };
    private Vector2[] shape;

    internal void Setup(FoodStat stat)
    {
        raycastTarget = false;
        (shape, color) = stat switch
        {
            FoodStat.Health => (Heart, new Color32(248, 90, 88, 255)),
            FoodStat.Stamina => (Bolt, new Color32(255, 207, 72, 255)),
            _ => (Drop, new Color32(202, 142, 255, 255))
        };
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        mesh.AddVert(Vector2.zero, color, Vector2.zero);
        foreach (var point in shape) mesh.AddVert(point, color, Vector2.zero);
        for (int i = 0; i < shape.Length; i++)
            mesh.AddTriangle(0, i + 1, (i + 1) % shape.Length + 1);
    }
}
