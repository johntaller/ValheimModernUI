using System;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Logging;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace ValheimNewUI;

internal sealed class Theme
{
    internal readonly bool Enabled;
    internal readonly float Padding, CompassHighlightDistance, CompassMarkerDistance, PlayerDetectionDistance, CookingTimerDistance;
    internal readonly float LowHealthAlarm, LowHealthVolume;
    internal readonly Color Frame, Background, Health, Stamina, Text;

    internal Theme(bool enabled, float padding, float compassHighlightDistance, float compassMarkerDistance,
        float playerDetectionDistance, float cookingTimerDistance, float lowHealthAlarm, float lowHealthVolume,
        Color frame, Color background, Color health, Color stamina, Color text)
    {
        Enabled = enabled;
        Padding = padding;
        CompassHighlightDistance = compassHighlightDistance;
        CompassMarkerDistance = compassMarkerDistance;
        PlayerDetectionDistance = playerDetectionDistance;
        CookingTimerDistance = cookingTimerDistance;
        LowHealthAlarm = lowHealthAlarm;
        LowHealthVolume = lowHealthVolume;
        Frame = frame;
        Background = background;
        Health = health;
        Stamina = stamina;
        Text = text;
    }
}

internal sealed class ThemeConfig
{
    internal const string Section = "Theme";
    private readonly ConfigEntry<bool> enabled;
    private readonly ConfigEntry<float> padding, compassHighlightDistance, compassMarkerDistance, playerDetectionDistance, cookingTimerDistance;
    private readonly ConfigEntry<float> lowHealthAlarm, lowHealthVolume;
    private readonly ConfigEntry<string> frame, background, health, stamina, text;
    private readonly string migratedLegacyContent;

    internal ThemeConfig(ConfigFile config, string legacyPath, ManualLogSource log)
    {
        var legacy = ReadLegacy(config.ConfigFilePath, legacyPath, log, out string legacyContent, out bool hasThemeSection);

        ConfigEntry<T> Bind<T>(string key, T defaultValue, string description, AcceptableValueBase range = null)
        {
            var entry = config.Bind(Section, key, defaultValue, new ConfigDescription(description, range));
            string legacyKey = char.ToLowerInvariant(key[0]) + key.Substring(1);
            var oldValue = legacy?[legacyKey];
            object importedValue = null;
            switch (oldValue?.Type)
            {
                case JTokenType.Boolean when defaultValue is bool:
                    importedValue = oldValue.Value<bool>();
                    break;
                case JTokenType.Integer or JTokenType.Float when range is AcceptableValueRange<float> limits:
                    if (float.TryParse(oldValue.ToString(Newtonsoft.Json.Formatting.None), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out float number) && number >= limits.MinValue && number <= limits.MaxValue)
                        importedValue = number;
                    break;
                case JTokenType.String when defaultValue is string:
                    string hex = oldValue.Value<string>();
                    if (TryParseTint(hex, out _)) importedValue = hex;
                    break;
            }
            if (importedValue != null)
            {
                if (!hasThemeSection) entry.BoxedValue = importedValue;
                if (Equals(entry.BoxedValue, importedValue)) legacy.Remove(legacyKey);
            }
            return entry;
        }

        ConfigEntry<float> BindNumber(string key, float defaultValue, float max, string description) =>
            Bind(key, defaultValue, description, new AcceptableValueRange<float>(0, max));
        ConfigEntry<string> BindTint(string key, string defaultValue, string description) =>
            Bind(key, defaultValue, description + " Use #RRGGBB or #RRGGBBAA.");

        enabled = Bind("Enabled", true, "Enable the Valheim Modern UI theme.");
        padding = BindNumber("Padding", 2f, 57f, "HUD padding.");
        compassHighlightDistance = BindNumber("CompassHighlightDistance", 500f, float.MaxValue,
            "Maximum distance for highlighting compass markers.");
        compassMarkerDistance = BindNumber("CompassMarkerDistance", 500f, float.MaxValue,
            "Maximum distance for showing compass markers.");
        playerDetectionDistance = BindNumber("PlayerDetectionDistance", 500f, float.MaxValue,
            "Maximum distance for detecting nearby players.");
        cookingTimerDistance = BindNumber("CookingTimerDistance", 20f, 100f,
            "Cooking and furnace dial visibility in metres. Set to 0 to hide the dials.");
        lowHealthAlarm = BindNumber("LowHealthAlarm", 0.25f, 1f, "Health fraction below which the alarm plays.");
        lowHealthVolume = BindNumber("LowHealthVolume", 1f, 1f, "Low-health alarm volume.");
        frame = BindTint("Frame", "#99856D", "Frame color.");
        background = BindTint("Background", "#211F20F0", "Background color.");
        health = BindTint("Health", "#943C40", "Health color.");
        stamina = BindTint("Stamina", "#836227", "Stamina color.");
        text = BindTint("Text", "#FFF5E0", "Text color.");

        // Keep any legacy file with settings that could not be carried over.
        if (legacy?.Count == 0) migratedLegacyContent = legacyContent;
    }

    internal void DeleteMigratedLegacy(string legacyPath, ManualLogSource log)
    {
        if (migratedLegacyContent == null) return;
        try
        {
            if (File.Exists(legacyPath) && File.ReadAllText(legacyPath) == migratedLegacyContent)
                File.Delete(legacyPath);
        }
        catch (Exception ex)
        {
            log.LogWarning($"Could not remove migrated theme {legacyPath}: {ex.Message}");
        }
    }

    internal Theme Read(bool defaults = false)
    {
        T Value<T>(ConfigEntry<T> entry) => defaults ? (T)entry.DefaultValue : entry.Value;
        float Number(ConfigEntry<float> entry)
        {
            float value = Value(entry);
            if (!float.IsNaN(value)) return value;
            throw new FormatException($"'{entry.Definition.Key}' must be a number.");
        }
        Color Tint(ConfigEntry<string> entry)
        {
            if (TryParseTint(Value(entry), out var color)) return color;
            throw new FormatException($"'{entry.Definition.Key}' must be #RRGGBB or #RRGGBBAA.");
        }

        return new Theme(Value(enabled), Number(padding), Number(compassHighlightDistance), Number(compassMarkerDistance),
            Number(playerDetectionDistance), Number(cookingTimerDistance), Number(lowHealthAlarm), Number(lowHealthVolume),
            Tint(frame), Tint(background), Tint(health), Tint(stamina), Tint(text));
    }

    private static JObject ReadLegacy(string configPath, string legacyPath, ManualLogSource log,
        out string content, out bool hasThemeSection)
    {
        content = null;
        hasThemeSection = false;
        if (!File.Exists(legacyPath)) return null;
        try
        {
            hasThemeSection = File.Exists(configPath) && File.ReadLines(configPath).Any(line => line.Trim() == $"[{Section}]");
            content = File.ReadAllText(legacyPath);
            return JObject.Parse(content,
                new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        }
        catch (Exception ex)
        {
            log.LogWarning($"Could not import {legacyPath}: {ex.Message}");
            return null;
        }
    }

    internal static bool TryParseTint(string hex, out Color color)
    {
        color = default;
        if (hex == null || (hex.Length != 7 && hex.Length != 9) || hex[0] != '#' ||
            !uint.TryParse(hex.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint rgba))
            return false;
        if (hex.Length == 7) rgba = (rgba << 8) | 255;
        color = new Color32((byte)(rgba >> 24), (byte)(rgba >> 16), (byte)(rgba >> 8), (byte)rgba);
        return true;
    }
}
