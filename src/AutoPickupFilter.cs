using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

internal enum AutoPickupMode { Off, All, Whitelist }

internal sealed class AutoPickupFilter : IDisposable
{
    private const string SaveKey = "valheimnewui_autopickup_allowed";
    private const string ModeKey = "valheimnewui_autopickup_whitelist";
    private const int VisibleRows = 10;
    private const float Pitch = 40;
    private const float Width = 440;
    private const float Height = 136 + Pitch * VisibleRows;
    private static readonly FieldInfo VanillaEnabled = AccessTools.Field(typeof(Player), "m_enableAutoPickup");
    private static readonly HashSet<string> allowed = new(StringComparer.Ordinal);
    private static AutoPickupFilter current;
    private static Player owner;
    private static bool useWhitelist;
    private readonly List<Entry> known = new(), matches = new();
    private readonly Row[] rows = new Row[VisibleRows + 1];
    private readonly RectTransform layer, panel;
    private readonly TMP_InputField search;
    private readonly TMP_Text empty;
    private readonly JournalScroll list;
    private readonly Artwork art;
    private Player openedFor;
    private int first = -1;

    private readonly struct Entry
    {
        internal readonly string Key, Name;
        internal readonly Sprite Icon;

        internal Entry(string key, Sprite icon)
        {
            Key = key;
            Name = JournalUi.Local(key);
            Icon = icon;
        }
    }

    private sealed class Row
    {
        internal Image Face, Icon;
        internal TMP_Text Name, Status;
        internal string Key;
    }

    internal AutoPickupFilter(Canvas canvas, Artwork art, TMP_FontAsset font)
    {
        this.art = art;
        layer = ItemUi.Rect(canvas.transform, "AutoPickupOverlay");
        layer.gameObject.SetActive(false);
        ItemUi.Stretch(layer, Vector2.zero, Vector2.zero);
        var dismiss = ItemUi.Image(layer, "Dismiss");
        dismiss.color = new Color(0, 0, 0, 0.48f);
        dismiss.raycastTarget = true;
        ItemUi.Stretch(dismiss.rectTransform, Vector2.zero, Vector2.zero);
        var outside = dismiss.gameObject.AddComponent<Button>();
        outside.navigation = new Navigation { mode = Navigation.Mode.None };
        outside.onClick.AddListener(Close);
        var plate = ItemUi.Image(layer, "AutoPickupFilter", art["panel"]);
        plate.raycastTarget = true;
        panel = plate.rectTransform;
        HudStyle.Center(panel, 0, 0, Width, Height);
        var title = MenuStyle.Label(panel, "Title", HudStyle.BrandFont(font),
            MenuStyle.Translate("Auto-pickup whitelist", "Белый список автоподбора"), 22, ItemUi.Accent);
        ItemUi.TopLeft(title.rectTransform, 20, 12, 286, 32);
        var close = ItemUi.Rect(panel, "Close");
        close.anchorMin = close.anchorMax = close.pivot = Vector2.one;
        close.anchoredPosition = new Vector2(-16, -14);
        close.sizeDelta = new Vector2(100, 31);
        var button = close.gameObject.AddComponent<Button>();
        button.onClick.AddListener(Close);
        UIKitButton.Long(button, art, MenuStyle.Label(close, "Label", font,
            MenuStyle.Translate("Close", "Закрыть"), 15, ItemUi.Ink, TextAlignmentOptions.Center));

        var hint = JournalUi.Label(panel, "Hint", font, MenuStyle.Translate(
            "In List mode, only marked items are picked up automatically.",
            "В режиме «Список» автоподбор собирает отмеченные предметы."), 14, ItemUi.Muted);
        ItemUi.TopLeft(hint.rectTransform, 20, 46, Width - 40, 22);
        search = JournalUi.Search(panel, "ItemSearch", art, font, MenuStyle.Translate("Search items", "Поиск предметов"));
        ItemUi.TopLeft((RectTransform)search.transform, 20, 74, Width - 40, 32);
        search.onValueChanged.AddListener(_ => Filter(true));
        empty = JournalUi.Label(panel, "Empty", font, "", 15, ItemUi.Muted);
        ItemUi.TopLeft(empty.rectTransform, 24, 124, Width - 48, 30);
        list = new JournalScroll(panel, art, "Items");
        ItemUi.TopLeft(list.Root, 20, 116, Width - 40, Pitch * VisibleRows);
        for (int i = 0; i < rows.Length; i++) rows[i] = MakeRow(font);
        list.Scroll.onValueChanged.AddListener(_ => BindRows());
        current = this;
    }

    internal bool IsOpen => layer.gameObject.activeSelf;
    internal static bool ModeAvailable => VanillaEnabled != null;

    internal static AutoPickupMode GetMode(Player player)
    {
        if (!player || VanillaEnabled?.GetValue(null) is not true) return AutoPickupMode.Off;
        Load(player);
        return useWhitelist ? AutoPickupMode.Whitelist : AutoPickupMode.All;
    }

    internal static void SetMode(Player player, AutoPickupMode mode)
    {
        if (!player || !ModeAvailable) return;
        Load(player);
        // The game's keybind pauses or resumes the last enabled mode.
        if (mode != AutoPickupMode.Off)
        {
            useWhitelist = mode == AutoPickupMode.Whitelist;
            if (useWhitelist) player.m_customData[ModeKey] = "1";
            else player.m_customData.Remove(ModeKey);
        }
        VanillaEnabled.SetValue(null, mode != AutoPickupMode.Off);
    }

    private Row MakeRow(TMP_FontAsset font)
    {
        var row = new Row { Face = ItemUi.Image(list.Content, "Item", art["button"]) };
        row.Face.raycastTarget = true;
        var button = row.Face.gameObject.AddComponent<Button>();
        button.targetGraphic = row.Face;
        button.colors = MenuStyle.Palette;
        button.onClick.AddListener(() => Toggle(row.Key));
        list.Track(button);
        row.Icon = JournalUi.Icon(row.Face.transform, "Icon");
        ItemUi.TopLeft(row.Icon.rectTransform, 8, 3, 30, 30);
        row.Name = JournalUi.Label(row.Face.transform, "Name", font, "", 15, ItemUi.Ink);
        CraftingMenu.Put(row.Name.rectTransform, 46, 0, 112, 36);
        row.Status = MenuStyle.Label(row.Face.transform, "Status", font, "", 14, ItemUi.Muted, TextAlignmentOptions.MidlineRight);
        CraftingMenu.Put(row.Status.rectTransform, 276, 0, 12, 36);
        return row;
    }

    internal void Open()
    {
        var player = Player.m_localPlayer;
        if (!player || !ObjectDB.instance || !RecipePins.CanEdit(InventoryGui.instance)) return;
        Load(player);
        openedFor = player;
        known.Clear();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var prefab in ObjectDB.instance.m_items)
        {
            if (!prefab || !prefab.TryGetComponent<ItemDrop>(out var drop) || !drop.m_autoPickup || drop.IsPiece()) continue;
            var item = drop.m_itemData;
            string key = item?.m_shared?.m_name;
            if (string.IsNullOrEmpty(key) || (!allowed.Contains(key) && !NewDiscoveries.KnownItem(player, key)) ||
                !seen.Add(key)) continue;
            known.Add(new Entry(key, item.GetIcon()));
        }
        known.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name));
        layer.SetAsLastSibling();
        layer.gameObject.SetActive(true);
        panel.localScale = Vector3.one * Mathf.Min(1, layer.rect.height / (Height + 32), layer.rect.width / (Width + 32));
        search.SetTextWithoutNotify("");
        Filter(true);
        UITooltip.HideTooltip();
    }

    private void Filter(bool reset)
    {
        string query = search.text.Trim();
        matches.Clear();
        // Keep both groups alphabetized without re-sorting the catalog on every keystroke.
        for (int group = 0; group < 2; group++)
            foreach (var entry in known)
                if (allowed.Contains(entry.Key) == (group == 0) &&
                    entry.Name.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0)
                    matches.Add(entry);
        empty.text = known.Count == 0 ? MenuStyle.Translate("No items discovered yet", "Нет открытых предметов")
            : MenuStyle.Translate("No matching items", "Ничего не найдено");
        empty.enabled = matches.Count == 0;
        list.SetHeight(Pitch * matches.Count, reset);
        first = -1;
        BindRows();
    }

    private void BindRows()
    {
        int start = Mathf.Max(0, Mathf.FloorToInt(list.Content.anchoredPosition.y / Pitch));
        if (start == first) return;
        first = start;
        for (int i = 0; i < rows.Length; i++)
        {
            int index = start + i;
            var row = rows[i];
            row.Face.gameObject.SetActive(index < matches.Count);
            if (index >= matches.Count) continue;
            var entry = matches[index];
            bool included = allowed.Contains(entry.Key);
            row.Key = entry.Key;
            CraftingMenu.Put(row.Face.rectTransform, 0, index * Pitch, 0, Pitch - 4);
            row.Face.sprite = art[included ? "selected" : "button"];
            JournalUi.Show(row.Icon, entry.Icon);
            row.Name.text = entry.Name;
            row.Status.text = included ? MenuStyle.Translate("In list", "В списке") : MenuStyle.Translate("Add", "Добавить");
            row.Status.color = included ? ItemUi.Accent : ItemUi.Muted;
        }
    }

    private static void Load(Player player)
    {
        if (ReferenceEquals(owner, player)) return;
        owner = player;
        useWhitelist = player.m_customData.TryGetValue(ModeKey, out var savedMode) && savedMode == "1";
        allowed.Clear();
        if (owner.m_customData.TryGetValue(SaveKey, out var saved) && !string.IsNullOrEmpty(saved))
            foreach (string key in saved.Split('|')) allowed.Add(Uri.UnescapeDataString(key));
    }

    private void Toggle(string key)
    {
        if (!openedFor || openedFor != Player.m_localPlayer || !IsOpen) return;
        Load(openedFor);
        if (!allowed.Remove(key)) allowed.Add(key);
        if (allowed.Count == 0) owner.m_customData.Remove(SaveKey);
        else
        {
            var values = new List<string>(allowed.Count);
            foreach (string name in allowed) values.Add(Uri.EscapeDataString(name));
            owner.m_customData[SaveKey] = string.Join("|", values);
        }
        Filter(false);
    }

    internal void Close()
    {
        if (!IsOpen) return;
        search.DeactivateInputField();
        layer.gameObject.SetActive(false);
        openedFor = null;
    }

    public void Dispose()
    {
        if (current == this) current = null;
        ItemUi.Destroy(layer);
    }

    [HarmonyPatch(typeof(InventoryGui), "Update")]
    private static class Input
    {
        private static bool Prefix()
        {
            if (current?.IsOpen != true) return true;
            bool close = ZInput.GetKeyDown(KeyCode.Escape, true) || ZInput.GetButtonDown("JoyButtonB")
                || ZInput.GetButtonDown("JoyButtonY") || ZInput.GetButtonDown("Inventory")
                && (!current.search.isFocused || ZInput.GetKeyDown(KeyCode.Tab, true));
            ZInput.ResetButtonStatus("Inventory");
            ZInput.ResetButtonStatus("Use");
            if (!close) return true;
            ZInput.ResetButtonStatus("JoyButtonB");
            ZInput.ResetButtonStatus("JoyButtonY");
            current.Close();
            return false;
        }
    }

    [HarmonyPatch(typeof(Player), "AutoPickup")]
    private static class Pickup
    {
        // Extend just the vanilla auto-pickup gate, before ownership requests or attraction.
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var flag = AccessTools.Field(typeof(ItemDrop), nameof(ItemDrop.m_autoPickup));
            var check = AccessTools.Method(typeof(Pickup), nameof(Allowed));
            foreach (var instruction in instructions)
            {
                if (instruction.LoadsField(flag))
                {
                    instruction.opcode = OpCodes.Ldarg_0;
                    instruction.operand = null;
                    yield return instruction;
                    yield return new CodeInstruction(OpCodes.Call, check);
                }
                else yield return instruction;
            }
        }

        private static bool Allowed(ItemDrop drop, Player player)
        {
            if (!drop.m_autoPickup) return false;
            if (player != Player.m_localPlayer) return true;
            Load(player);
            return !useWhitelist || allowed.Contains(drop.m_itemData.m_shared.m_name);
        }
    }
}
