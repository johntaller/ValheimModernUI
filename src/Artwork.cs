using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Logging;
using UnityEngine;

namespace ValheimNewUI;

internal sealed class Artwork : IDisposable
{
    private readonly Dictionary<string, Sprite> sprites = new();
    internal Sprite this[string name] => sprites[name];
    internal Sprite UiKit(string name) => sprites["uikit." + name];

    internal Artwork(string directory, ManualLogSource log)
    {
        try
        {
            foreach (string name in new[] { "panel", "slot", "button", "selected", "map-frame", "item-card",
                "reticle", "player-marker", "meter-fill", "quality-star", "pickup-ring", "disc",
                "radial-shadow", "map-ornament", "shelter", "campfire", "weight", "player-portrait", "pill",
                "map-ring", "wind", "glow", "food-empty", "locate-player", "pin-player", "pvp-swords", "build-hammer",
                "main-menu-banner", "portal-stream", "portal-horizon", "portal-stone", "portal-runes" })
                Load(name, Path.Combine(directory, name + ".png"), log);

            foreach (string name in new[] { "toogle-button-off", "toogle-button-on", "button-long", "button-simple", "icon-arrow", "icon-backpack", "icon-bin",
                "icon-info", "icon-play",
                "icon-craft", "icon-character", "icon-skills", "icon-lore", "icon-trophies", "icon-achievements", "icon-players", "icon-journal", "icon-stats", "icon-menu", "icon-infinity",
                "ornament-line", "ornament-quadedges" })
                Load("uikit." + name, Path.Combine(directory, "uikit", name + ".png"), log);
        }
        catch { Dispose(); throw; }
    }

    private void Load(string name, string path, ManualLogSource log)
    {
        if (File.Exists(path))
        {
            try
            {
                sprites.Add(name, Decode(name, File.ReadAllBytes(path)));
                return;
            }
            catch (Exception ex) { log.LogWarning($"Invalid artwork {path}: {ex.Message}"); }
        }
        using var stream = typeof(Artwork).Assembly.GetManifestResourceStream("ValheimNewUI.artwork." + name + ".png");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        sprites.Add(name, Decode(name, buffer.ToArray()));
    }

    private static Sprite Decode(string name, byte[] png)
    {
        bool svgArtwork = name.StartsWith("uikit.", StringComparison.Ordinal);
        // Keep the SVG coverage on diagonals when the button or icon is drawn below its source size.
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, svgArtwork || name == "map-ring");
        try
        {
            if (!ImageConversion.LoadImage(texture, png, true)) throw new InvalidDataException("Invalid PNG");
            var border = name switch
            {
                "panel" or "slot" or "button" or "selected" or "map-frame" or "item-card" or "pill" => Vector4.one * 12,
                "uikit.button-long" => new Vector4(50, 0, 50, 0),
                _ => Vector4.zero
            };
            if (texture.width <= border.x + border.z || texture.height <= border.y + border.w)
                throw new InvalidDataException("Image too small for its slice borders");
            texture.wrapMode = name == "portal-stream" ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            texture.filterMode = name.StartsWith("portal-", StringComparison.Ordinal) ? FilterMode.Point
                : svgArtwork ? FilterMode.Trilinear : FilterMode.Bilinear;
            // The supplied toggle art has 74 transparent pixels on its right edge.
            int width = name.StartsWith("uikit.toogle-button-", StringComparison.Ordinal) &&
                texture.width == 433 && texture.height == 192 ? 359 : texture.width;
            var rect = new Rect(0, 0, width, texture.height);
            var sprite = Sprite.Create(texture, rect, Vector2.one * 0.5f, 100, 0, SpriteMeshType.FullRect, border);
            sprite.name = "ValheimNewUI/" + name;
            return sprite;
        }
        catch { UnityEngine.Object.Destroy(texture); throw; }
    }

    public void Dispose()
    {
        foreach (var sprite in sprites.Values)
        {
            UnityEngine.Object.Destroy(sprite.texture);
            UnityEngine.Object.Destroy(sprite);
        }
        sprites.Clear();
    }
}
