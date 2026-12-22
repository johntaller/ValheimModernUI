using System.Collections;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace ValheimNewUI;

[HarmonyPatch]
internal static class CombatFonts
{
    // Change the live labels only. Both native HUD record types are private.
    private static readonly System.Reflection.FieldInfo Gui = AccessTools.Field(
        AccessTools.Inner(typeof(EnemyHud), "HudData"), "m_gui");
    private static readonly System.Reflection.FieldInfo Name = AccessTools.Field(
        AccessTools.Inner(typeof(EnemyHud), "HudData"), "m_name");
    private static readonly System.Reflection.FieldInfo Number = AccessTools.Field(
        AccessTools.Inner(typeof(DamageText), "WorldTextInstance"), "m_textField");

    private const float NameScale = 0.9f * 1.15f;

    // ShowHud is called repeatedly for the same character. Resize only on creation.
    [HarmonyPrefix, HarmonyPatch(typeof(EnemyHud), "ShowHud")]
    private static void BeforeShowName(Character __0, IDictionary ___m_huds, out bool __state) =>
        __state = NativeMessagePatch.Enabled && __0 && !___m_huds.Contains(__0);

    [HarmonyPostfix, HarmonyPatch(typeof(EnemyHud), "ShowHud")]
    private static void ShowName(Character __0, IDictionary ___m_huds, bool __state)
    {
        if (!__state || ___m_huds[__0] is not { } entry) return;
        if (!__0.IsBoss() && Gui.GetValue(entry) is GameObject gui &&
            gui.transform.Find("Health") is RectTransform health)
        {
            MobHealth.Attach(health, __0);
            gui.AddComponent<WorldIndicator>().Source = __0.transform;
        }
        if (Name?.GetValue(entry) is not TMP_Text label || !label) return;
        Apply(label);
        label.fontSize *= NameScale;
        if (label.enableAutoSizing) label.fontSizeMax *= NameScale;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(DamageText), "AddInworldText")]
    private static void ShowNumber(DamageText.TextType __0, IList ___m_worldTexts)
    {
        if (!NativeMessagePatch.Enabled || ___m_worldTexts.Count == 0 ||
            __0 == DamageText.TextType.Bonus) return;
        Apply(Number?.GetValue(___m_worldTexts[___m_worldTexts.Count - 1]) as TMP_Text);
    }

    private static Material shadow;
    private static TMP_FontAsset shadowFont;

    private static void Apply(TMP_Text text)
    {
        if (!text) return;
        var font = HudStyle.BrandFont(text.font);
        if (!font || !font.material) return;
        text.font = font;
        text.fontStyle &= ~FontStyles.Bold;
        text.fontWeight = FontWeight.Regular;

        // Share one shadow across floating labels without changing the tooltip material.
        if (!shadow || shadowFont != font)
        {
            Release();
            shadowFont = font;
            shadow = new Material(font.material) { name = "ModernUI Combat Shadow" };
            shadow.EnableKeyword("UNDERLAY_ON");
            shadow.SetColor("_UnderlayColor", new Color(0, 0, 0, 0.9f));
            shadow.SetFloat("_UnderlayOffsetX", 0.12f);
            shadow.SetFloat("_UnderlayOffsetY", -0.45f);
            shadow.SetFloat("_UnderlayDilate", 0.18f);
            shadow.SetFloat("_UnderlaySoftness", 0.35f);
        }
        text.fontSharedMaterial = shadow;
    }

    internal static void Release()
    {
        if (shadow) Object.Destroy(shadow);
        shadow = null;
        shadowFont = null;
    }
}
