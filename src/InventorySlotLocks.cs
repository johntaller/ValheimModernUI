using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class InventorySlotLocks
{
    internal const string Binding = "SecondaryAttack";
    private const string SaveKey = "valheimnewui_locked_slots";
    private const int SideRow = -1;
    private static readonly AccessTools.FieldRef<InventoryGui, GameObject> Drag =
        AccessTools.FieldRefAccess<InventoryGui, GameObject>("m_dragGo");

    private readonly HashSet<Vector2i> locked = new();
    private Player owner;
    private int consumedFrame = -1;
    internal static InventorySlotLocks Current;

    internal void Refresh(Player player)
    {
        if (owner == player) return;
        owner = player;
        consumedFrame = -1;
        locked.Clear();
        HotbarLocked = false;
        if (!owner || !owner.TryGetUniqueKeyValue(SaveKey, out var saved)) return;
        foreach (string value in saved.Split('|'))
        {
            int comma = value.IndexOf(',');
            if (comma <= 0 ||
                !int.TryParse(value.Substring(0, comma), NumberStyles.Integer, CultureInfo.InvariantCulture, out int x) ||
                !int.TryParse(value.Substring(comma + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int y) ||
                x < 0 || y < SideRow || y == SideRow && x >= EquipmentInventory.QuickSlotCount) continue;
            var cell = new Vector2i(x, y);
            if (UsesHotbarLock(cell)) HotbarLocked = true;
            locked.Add(cell);
        }
    }

    // Older saves can have individual hotbar or quick slots locked. Keep those items protected.
    internal bool HotbarLocked { get; private set; }

    internal void ToggleHotbar(InventoryGui gui)
    {
        if (!owner || owner != Player.m_localPlayer || owner.IsDead() || Drag(gui) || !RecipePins.CanEdit(gui)) return;
        HotbarLocked = !HotbarLocked;
        locked.RemoveWhere(UsesHotbarLock);
        if (HotbarLocked) locked.Add(new Vector2i(0, 0));
        Save();
    }

    private static bool UsesHotbarLock(Vector2i cell) =>
        cell.y == SideRow || (cell.y == 0 && cell.x >= 0 && cell.x < ItemInterface.QuickSlots);

    internal bool IsLocked(Inventory inventory, Vector2i position) =>
        owner && inventory == owner.GetInventory() && Canonical(inventory, position, out var key) &&
        (UsesHotbarLock(key) ? HotbarLocked : locked.Contains(key));

    internal static bool TryToggle(InventoryGui gui, InventoryGrid grid, Vector2i position)
    {
        var state = Current;
        if (state == null || !state.owner || state.owner != Player.m_localPlayer || state.owner.IsDead() ||
            !RecipePins.CanEdit(gui) || grid != gui.m_playerGrid || Drag(gui) ||
            ZInput.IsExclusiveGamepadActive() || ZInput.IsTouchActive() || !ZInput.GetButtonDown(Binding)) return false;
        var inventory = grid.GetInventory();
        if (inventory != state.owner.GetInventory() || !Canonical(inventory, position, out var key) || UsesHotbarLock(key)) return false;
        if (state.consumedFrame == Time.frameCount) return true;
        state.consumedFrame = Time.frameCount;
        if (!state.locked.Remove(key)) state.locked.Add(key);
        state.Save();
        return true;
    }

    private void Save()
    {
        if (locked.Count == 0) owner.RemoveUniqueKeyValue(SaveKey);
        else
        {
            var cells = locked.OrderBy(cell => cell.y).ThenBy(cell => cell.x)
                .Select(cell => cell.x.ToString(CultureInfo.InvariantCulture) + "," + cell.y.ToString(CultureInfo.InvariantCulture));
            owner.AddUniqueKeyValue(SaveKey, string.Join("|", cells));
        }
    }

    private static bool Canonical(Inventory inventory, Vector2i position, out Vector2i key)
    {
        key = position;
        if (inventory == null || position.x < 0 || position.x >= inventory.GetWidth() ||
            position.y < 0 || position.y >= inventory.GetHeight() || position.y == EquipmentInventory.ReservedRow(inventory))
            return false;
        if (position.y != EquipmentInventory.QuickRow(inventory)) return true;
        key.y = SideRow;
        return position.x < EquipmentInventory.QuickSlotCount;
    }

    [HarmonyPatch(typeof(InventoryGui), "OnSelectedItem")]
    private static class RemappedPrimary
    {
        private static bool Prefix(InventoryGui __instance, InventoryGrid grid, Vector2i pos, InventoryGrid.Modifier mod) =>
            mod != InventoryGrid.Modifier.Select || !TryToggle(__instance, grid, pos);
    }

    [HarmonyPatch(typeof(Inventory), nameof(Inventory.StackAll))]
    private static class AutoDeposit
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var all = AccessTools.Method(typeof(Inventory), nameof(Inventory.GetAllItems));
            var unlocked = AccessTools.Method(typeof(AutoDeposit), nameof(ItemsToTransfer));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(all))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = unlocked;
                }
                yield return instruction;
            }
        }

        private static List<ItemDrop.ItemData> ItemsToTransfer(Inventory inventory)
        {
            var items = inventory.GetAllItems();
            var state = Current;
            if (state == null || state.locked.Count == 0 || !state.owner ||
                state.owner != Player.m_localPlayer || state.owner.GetInventory() != inventory) return items;
            // Keep the source inventory intact while Valheim runs its usual stack merge,
            // ownership checks, inventory notifications and partial-stack handling.
            return items.FindAll(item => !state.IsLocked(inventory, item.m_gridPos));
        }
    }
}

internal sealed class HotbarLock
{
    private readonly RectTransform rect;
    private readonly Button button;
    private readonly SlotLockBadge icon;
    private readonly InventoryGui gui;

    internal HotbarLock(RectTransform parent, InventoryGui gui, Artwork art)
    {
        this.gui = gui;
        var face = ItemUi.Image(parent, "NewUI_HotbarLock", art["slot"]);
        face.raycastTarget = true;
        rect = face.rectTransform;
        rect.anchorMin = rect.anchorMax = Vector2.one * 0.5f;
        rect.pivot = Vector2.one;
        rect.sizeDelta = Vector2.one * (32f / 1.5f);
        button = face.gameObject.AddComponent<Button>();
        button.targetGraphic = face;
        button.onClick.AddListener(() => InventorySlotLocks.Current?.ToggleHotbar(gui));
        icon = SlotLockBadge.Create(rect);
        var inset = rect.sizeDelta / 16;
        ItemUi.Stretch(icon.rectTransform, inset, -inset);
        icon.enabled = true;
    }

    internal bool IsTarget(GameObject target) => target == button.gameObject;

    internal void ShowTooltip(ItemTooltip tooltip) =>
        tooltip.RefreshInfo(null, MenuStyle.Translate("Hotbar lock", "Блокировка хотбара"),
            MenuStyle.Translate(
                "When locked, quick stacking skips items in the hotbar and quick slots.",
                "Если замок закрыт, быстрое складывание не переносит в хранилище предметы с хотбара и из быстрых слотов."),
            null, ZInput.pointerPosition);

    internal void Refresh(RectTransform first, bool blocked)
    {
        var edge = first.TransformPoint(new Vector2(first.rect.xMin, first.rect.yMax));
        rect.position = edge - first.TransformVector(Vector3.right * 6);
        button.interactable = !blocked && RecipePins.CanEdit(gui);
        bool locked = InventorySlotLocks.Current?.HotbarLocked == true;
        icon.SetOpen(!locked);
        icon.color = locked ? ItemUi.Accent : ItemUi.Muted;
    }
}

internal sealed class SlotLockBadge : MaskableGraphic
{
    internal static SlotLockBadge Create(RectTransform slot)
    {
        var rect = ItemUi.Rect(slot, "SlotLock");
        rect.anchorMin = rect.anchorMax = new Vector2(1, 0.5f);
        rect.pivot = new Vector2(1, 0.5f);
        rect.anchoredPosition = new Vector2(-2, 0);
        rect.sizeDelta = Vector2.one * 15;
        var badge = rect.gameObject.AddComponent<SlotLockBadge>();
        badge.color = new Color32(184, 231, 210, 255);
        badge.raycastTarget = false;
        badge.enabled = false;
        return badge;
    }

    internal void Show(bool visible, Image teleport = null)
    {
        enabled = visible;
        if (!visible || !teleport) return;
        var slot = (RectTransform)rectTransform.parent;
        bool overlaps = false;
        if (teleport.isActiveAndEnabled)
        {
            Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(slot, teleport.rectTransform);
            float right = slot.rect.xMax - 2;
            float halfHeight = rectTransform.rect.height * 0.5f;
            overlaps = bounds.max.x > right - rectTransform.rect.width && bounds.min.x < right &&
                bounds.max.y > -halfHeight && bounds.min.y < halfHeight;
        }
        var anchor = new Vector2(overlaps ? 0 : 1, 0.5f);
        if (rectTransform.anchorMin == anchor) return;
        rectTransform.anchorMin = rectTransform.anchorMax = rectTransform.pivot = anchor;
        rectTransform.anchoredPosition = new Vector2(overlaps ? 2 : -2, 0);
    }

    private bool open;

    internal void SetOpen(bool value)
    {
        if (open == value) return;
        open = value;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var bounds = GetPixelAdjustedRect();
        Quad(0, 0, 15, 15, new Color32(15, 30, 30, 242));
        float body = open ? 1 : 2.5f;
        float shackle = open ? 7 : 4;
        Quad(shackle, 7, shackle + 2, 12, color);
        Quad(shackle + 5, open ? 9 : 7, shackle + 7, 12, color);
        Quad(shackle + 1, 11, shackle + 6, 13, color);
        Quad(body, 2, body + 10, 8, color);
        Quad(body + 4, 3.5f, body + 6, 6, new Color32(15, 30, 30, 255));

        void Quad(float x0, float y0, float x1, float y1, Color tint)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(Point(x0, y0), tint, Vector2.zero);
            mesh.AddVert(Point(x0, y1), tint, Vector2.zero);
            mesh.AddVert(Point(x1, y1), tint, Vector2.zero);
            mesh.AddVert(Point(x1, y0), tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start + 2, start + 3, start);
        }

        Vector3 Point(float x, float y) => new(bounds.xMin + x * bounds.width / 15, bounds.yMin + y * bounds.height / 15);
    }
}
