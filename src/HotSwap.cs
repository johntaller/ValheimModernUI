using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using Item = ItemDrop.ItemData;

namespace ValheimNewUI;

[HarmonyPatch]
internal static class HotSwap
{
    private static readonly AccessTools.FieldRef<Humanoid, Item> HiddenLeft =
        AccessTools.FieldRefAccess<Humanoid, Item>("m_hiddenLeftItem");
    private static readonly AccessTools.FieldRef<Humanoid, Item> HiddenRight =
        AccessTools.FieldRefAccess<Humanoid, Item>("m_hiddenRightItem");
    private static readonly Action<Humanoid, VisEquipment, bool> UpdateVisuals =
        AccessTools.MethodDelegate<Action<Humanoid, VisEquipment, bool>>(AccessTools.Method(typeof(Humanoid), "SetupVisEquipment"));

    // The game borrows both hidden slots for swimming, crafting and eating.
    // Remember only the pair explicitly put away by the local player.
    private static Player owner;
    private static Item left, right;

    internal static bool IsOnBack(Item item)
    {
        var player = Player.m_localPlayer;
        return item != null && player && (item == HiddenLeft(player) || item == HiddenRight(player));
    }

    // Replace just the Hide action. Player.Update still handles bindings, controller
    // input, attack/dodge checks and the empty-handed ShowHandItems path.
    [HarmonyPatch(typeof(Player), "Update"), HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> ReplaceHide(IEnumerable<CodeInstruction> instructions)
    {
        var hide = AccessTools.Method(typeof(Humanoid), nameof(Humanoid.HideHandItems));
        var swap = AccessTools.Method(typeof(HotSwap), nameof(Swap));
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(hide))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = swap;
            }
            yield return instruction;
        }
    }

    private static bool Swap(Player player, bool rightOnly, bool animate)
    {
        if (!NativeMessagePatch.Enabled || player != Player.m_localPlayer || rightOnly)
            return player.HideHandItems(rightOnly, animate);

        var drawLeft = HiddenLeft(player);
        var drawRight = HiddenRight(player);
        if (!player.HideHandItems(false, animate)) return false;

        owner = player;
        left = HiddenLeft(player);
        right = HiddenRight(player);
        // Match ShowHandItems' order. EquipItem enforces inventory membership,
        // durability and handedness, and the hide already played the animation.
        if (drawLeft != null) player.EquipItem(drawLeft, true);
        if (drawRight != null) player.EquipItem(drawRight, true);
        return true;
    }

    // Equipping a hand item clears both hidden fields just before SetupEquipment.
    // Restore them before Valheim publishes the visual state to other players.
    [HarmonyPatch(typeof(Humanoid), "SetupEquipment"), HarmonyPrefix]
    private static void BeforeSetup(Humanoid __instance)
    {
        if (__instance != owner || (left == null && right == null)) return;
        if (owner.LeftItem != null || owner.RightItem != null) RestoreBack(false);
    }

    // If the player already drew something during the eating animation, the
    // deferred right-hand restore would otherwise draw the reserve weapon.
    [HarmonyPatch(typeof(Humanoid), "ShowHandItems"), HarmonyPrefix]
    private static bool BeforeShow(Humanoid __instance, bool __0) =>
        !__0 || __instance != owner || right == null || HiddenRight(owner) != right;

    // A temporary hide can finish with just the left hand occupied. In that case
    // ShowHandItems clears the right slot without a final EquipItem call.
    [HarmonyPatch(typeof(Humanoid), "ShowHandItems"), HarmonyPostfix]
    private static void AfterShow(Humanoid __instance)
    {
        if (__instance == owner) RestoreBack(true);
    }

    private static void RestoreBack(bool refreshVisuals)
    {
        if (left != null && owner.IsItemEquiped(left)) left = null;
        if (right != null && owner.IsItemEquiped(right)) right = null;
        var currentLeft = HiddenLeft(owner);
        var currentRight = HiddenRight(owner);
        if (currentLeft == left && currentRight == right) return;
        // A temporary use of the back slots takes precedence until the game draws those items.
        if ((currentLeft != null && currentLeft != left) || (currentRight != null && currentRight != right)) return;
        HiddenLeft(owner) = left;
        HiddenRight(owner) = right;
        if (refreshVisuals) UpdateVisuals(owner, owner.GetVisEquipment(), false);
    }

    [HarmonyPatch(typeof(Player), "OnInventoryChanged"), HarmonyPostfix]
    private static void InventoryChanged(Player __instance)
    {
        if (__instance != owner) return;
        var inventory = owner.GetInventory();
        if (left != null && !inventory.ContainsItem(left)) left = null;
        if (right != null && !inventory.ContainsItem(right)) right = null;
        var hiddenLeft = HiddenLeft(owner);
        var hiddenRight = HiddenRight(owner);
        if (hiddenLeft != null && !inventory.ContainsItem(hiddenLeft)) owner.UnequipItem(hiddenLeft, false);
        if (hiddenRight != null && !inventory.ContainsItem(hiddenRight)) owner.UnequipItem(hiddenRight, false);
    }

    // Moving between player slots can replace both ItemData instances with clones.
    // Follow this specific move, even when two identical items trade places.
    [HarmonyPatch(typeof(InventoryGrid), nameof(InventoryGrid.DropItem))]
    private static class MoveInBackpack
    {
        private static void Prefix(InventoryGrid __instance, Inventory __0, Item __1, int __2, Vector2i __3,
            out (Vector2i? Left, Vector2i? Right) __state)
        {
            __state = default;
            if (!owner || __0 != owner.GetInventory() || __instance.GetInventory() != __0 || __2 != __1.m_stack) return;
            var target = __0.GetItemAt(__3.x, __3.y);
            Vector2i? Destination(Item item)
            {
                if (item == null) return null;
                if (item == __1) return __3;
                return item == target ? __1.m_gridPos : null;
            }
            __state = (Destination(left), Destination(right));
        }

        private static void Postfix(Inventory __0, bool __result, (Vector2i? Left, Vector2i? Right) __state)
        {
            if (!__result || !owner || (__state.Left == null && __state.Right == null)) return;
            if (__state.Left is Vector2i l) left = __0.GetItemAt(l.x, l.y);
            if (__state.Right is Vector2i r) right = __0.GetItemAt(r.x, r.y);
            RestoreBack(true);
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.OnDeath)), HarmonyPrefix]
    private static void OnDeath(Player __instance)
    {
        if (__instance != owner) return;
        Reset();
        HiddenLeft(__instance) = HiddenRight(__instance) = null;
        UpdateVisuals(__instance, __instance.GetVisEquipment(), false);
    }

    [HarmonyPatch(typeof(Player), "OnDestroy"), HarmonyPrefix]
    private static void OnPlayerDestroyed(Player __instance)
    {
        if (__instance == owner) Reset();
    }

    internal static void Reset()
    {
        owner = null;
        left = right = null;
    }
}
