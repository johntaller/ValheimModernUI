using System.Collections;
using HarmonyLib;
using TMPro;

namespace ValheimNewUI;

[HarmonyPatch]
internal static class CombatFonts
{
    // Change the live labels only. Both native HUD record types are private.
    private static readonly System.Reflection.FieldInfo Name = AccessTools.Field(
        AccessTools.Inner(typeof(EnemyHud), "HudData"), "m_name");
    private static readonly System.Reflection.FieldInfo Number = AccessTools.Field(
        AccessTools.Inner(typeof(DamageText), "WorldTextInstance"), "m_textField");

    [HarmonyPostfix, HarmonyPatch(typeof(EnemyHud), "ShowHud")]
    private static void ShowName(Character __0, IDictionary ___m_huds)
    {
        if (!NativeMessagePatch.Enabled || !__0 || __0 is Player || ___m_huds[__0] is not { } entry) return;
        Apply(Name?.GetValue(entry) as TMP_Text);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(DamageText), "AddInworldText")]
    private static void ShowNumber(DamageText.TextType __0, IList ___m_worldTexts)
    {
        if (!NativeMessagePatch.Enabled || ___m_worldTexts.Count == 0 ||
            __0 is DamageText.TextType.Heal or DamageText.TextType.Bonus) return;
        Apply(Number?.GetValue(___m_worldTexts[___m_worldTexts.Count - 1]) as TMP_Text);
    }

    private static void Apply(TMP_Text text)
    {
        if (text) text.font = HudStyle.BrandFont(text.font);
    }
}
