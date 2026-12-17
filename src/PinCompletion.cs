using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;

namespace ValheimNewUI;

internal static class PinCompletion
{
    internal static RecipePins Current;

    [HarmonyPatch(typeof(Player), nameof(Player.TryPlacePiece))]
    private static class PiecePlacement
    {
        private static void Postfix(Player __instance, Piece piece, bool __result)
        {
            if (__result && __instance == Player.m_localPlayer) Current?.Built(__instance, piece);
        }
    }

    [HarmonyPatch(typeof(InventoryGui), "DoCrafting")]
    private static class CraftOutput
    {
        private static readonly AccessTools.FieldRef<InventoryGui, Recipe> Craft =
            AccessTools.FieldRefAccess<InventoryGui, Recipe>("m_craftRecipe");
        private static readonly AccessTools.FieldRef<InventoryGui, ItemDrop.ItemData> Upgrade =
            AccessTools.FieldRefAccess<InventoryGui, ItemDrop.ItemData>("m_craftUpgradeItem");

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var update = AccessTools.Method(typeof(InventoryGui), "UpdateCraftingPanel");
            var anchor = code.FindIndex(instruction => instruction.Calls(update));
            if (anchor < 0 || code.FindLastIndex(instruction => instruction.Calls(update)) != anchor)
            {
                UnityEngine.Debug.LogWarning("[Valheim Modern UI] Could not locate successful recipe output for pin completion.");
                return code;
            }
            // Valheim calls UpdateCraftingPanel here only after adding the crafted item and consuming resources.
            // Failed outputs can reach the statistics further down DoCrafting, so those are not a success signal.
            code.InsertRange(anchor + 1, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(CraftOutput), nameof(Completed)))
            });
            return code;
        }

        private static void Completed(InventoryGui gui, Player player)
        {
            if (Current == null || player != Player.m_localPlayer || Upgrade(gui) != null ||
                player.GetCurrentCraftingStation() is CraftingStation station && station && station.m_upgrader) return;
            Current.Crafted(player, Craft(gui));
        }
    }
}
