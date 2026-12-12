using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class LorePage
{
    private enum Section { Texts, Materials, Building, Items }

    private sealed class Entry
    {
        internal readonly string Id, Title, Body;
        internal readonly Sprite Icon;
        internal readonly bool RichText;
        internal int Order;
        internal GoldFrame Highlight;

        internal Entry(string id, string title, string body, Sprite icon, bool richText = false)
        {
            Id = id;
            Title = title;
            Body = body;
            Icon = icon;
            RichText = richText;
        }
    }

    private static readonly Action<TextsDialog> ReadTexts = AccessTools.MethodDelegate<Action<TextsDialog>>(
        AccessTools.Method(typeof(TextsDialog), "UpdateTextsList"));
    private static readonly FieldInfo NativeTexts = AccessTools.Field(typeof(TextsDialog), "m_texts");
    private static readonly FieldInfo NativeTopic = AccessTools.Field(AccessTools.Inner(typeof(TextsDialog), "TextInfo"), "m_topic");
    private static readonly FieldInfo NativeBody = AccessTools.Field(AccessTools.Inner(typeof(TextsDialog), "TextInfo"), "m_text");

    private readonly TextsDialog native;
    private readonly Artwork art;
    private readonly TMP_FontAsset font;
    private readonly JournalScroll index, reader;
    private readonly TextMeshProUGUI heading, body;
    private int revision;
    private readonly Image illustration;
    private readonly HashSet<string> materialIds = new(StringComparer.Ordinal);
    private ObjectDB catalog;
    private readonly Button markRead;
    private readonly TMP_Text[] labels = new TMP_Text[4];
    private readonly GoldFrame[] frames = new GoldFrame[4];
    private readonly HudSparks[] sparks = new HudSparks[4];
    private readonly HashSet<string>[] unseen = new HashSet<string>[4];
    private readonly Button[] sections = new Button[4];
    private readonly List<Image> rowButtons = new();
    private readonly List<Entry> entries = new();
    private readonly string[] selections = new string[4];
    private Player player;
    private Section section;
    private int selected = -1;
    private float readerWidth;
    internal readonly RectTransform Root;

    internal LorePage(Transform parent, TextsDialog native, Artwork art, TMP_FontAsset font, MenuStyle style)
    {
        this.native = native;
        this.art = art;
        this.font = font;
        Root = ItemUi.Rect(parent, "NewUI_Lore");
        ItemUi.Stretch(Root, Vector2.zero, Vector2.zero);
        var tabs = ItemUi.Rect(Root, "LoreSections");
        CraftingMenu.Put(tabs, 0, 0, 0, 34);
        tabs.gameObject.AddComponent<HorizontalLayoutGroup>().spacing = 5;
        for (int i = 0; i < sections.Length; i++)
        {
            var value = (Section)i;
            sections[i] = MenuStyle.Button(tabs, art, font, Title(value), () => SelectSection(value), out var label, 15);
            labels[i] = label;
            label.richText = true;
            unseen[i] = new HashSet<string>(StringComparer.Ordinal);
            frames[i] = GoldFrame.Create(sections[i].transform, true);
            sparks[i] = HudSparks.Create(sections[i].transform, "KnowledgeSparks", 100, 34, 24);
        }

        var columns = ItemUi.Rect(Root, "Columns");
        ItemUi.Stretch(columns, new Vector2(0, 43), Vector2.zero);
        var action = ItemUi.Rect(Root, "MarkSectionRead");
        action.anchorMin = action.anchorMax = action.pivot = new Vector2(0.5f, 0);
        action.sizeDelta = new Vector2(220, 36);
        markRead = action.gameObject.AddComponent<Button>();
        var caption = MenuStyle.Label(action, "Label", HudStyle.BrandFont(font),
            MenuStyle.Translate("Mark as read", "Отметить просмотренным"), 16, ItemUi.Ink, TextAlignmentOptions.Center);
        UIKitButton.Long(markRead, art, caption);
        style.Claim(markRead.targetGraphic);
        markRead.onClick.AddListener(() => NewDiscoveries.ReadSection(unseen[(int)section]));
        index = new JournalScroll(JournalUi.Split(columns, "IndexColumn", 0, 0.43f, 42), art, "LoreIndex");
        var pane = JournalUi.Split(columns, "ReaderColumn", 0.43f, 1, 42);
        var plate = ItemUi.Image(pane, "ReaderPlate", art["slot"]);
        ItemUi.Stretch(plate.rectTransform, new Vector2(4, 0), Vector2.zero);
        reader = new JournalScroll(pane, art, "LoreReader");
        ItemUi.Stretch(reader.Root, new Vector2(16, 8), new Vector2(-6, -8));
        illustration = JournalUi.Icon(reader.Content, "EntryIcon");
        ItemUi.TopLeft(illustration.rectTransform, 7, 4, 66, 66);
        heading = JournalUi.Label(reader.Content, "EntryTitle", font, "", 23, ItemUi.Accent, true);
        heading.alignment = TextAlignmentOptions.TopLeft;
        body = JournalUi.Label(reader.Content, "EntryBody", font, "", 17, ItemUi.Ink, true);
        body.alignment = TextAlignmentOptions.TopLeft;
        Root.gameObject.SetActive(false);
    }

    internal void Open(Player owner)
    {
        if (player != owner)
        {
            player = owner;
            Array.Clear(selections, 0, selections.Length);
            section = Section.Texts;
        }
        Root.gameObject.SetActive(true);
        Populate();
    }

    internal void Refresh()
    {
        if (revision != NewDiscoveries.Revision)
        {
            UpdateCounts();
            foreach (var e in entries)
                if (e.Highlight && !NewDiscoveries.Has(e.Id)) e.Highlight.gameObject.SetActive(false);
        }
        for (int i = 0; i < sections.Length; i++)
            if (unseen[i].Count > 0)
                sparks[i].Animate(Time.unscaledTime, ItemUi.Accent, frames[i].rectTransform.rect.width * 0.43f, 12);
        if (readerWidth != reader.Content.rect.width) LayoutReader(false);
    }

    private void SelectSection(Section value)
    {
        if (value == section) return;
        section = value;
        Populate();
    }

    private void Populate()
    {
        entries.Clear();
        if (section == Section.Texts) PopulateTexts();
        else PopulateDiscoveries();
        for (int i = 0; i < sections.Length; i++)
            ((Image)sections[i].targetGraphic).sprite = art[i == (int)section ? "selected" : "button"];
        UpdateCounts();
        JournalUi.Clear(index.Content);
        rowButtons.Clear();
        for (int i = 0; i < entries.Count; i++)
        {
            int row = i;
            var entry = entries[i];
            var button = MenuStyle.Button(index.Content, art, font, "", () => SelectEntry(row), out var label);
            label.gameObject.SetActive(false);
            button.name = "LoreEntry";
            rowButtons.Add((Image)button.targetGraphic);
            if (NewDiscoveries.Has(entry.Id)) entry.Highlight = GoldFrame.Create(button.transform, true);
            index.Track(button);
            CraftingMenu.Put((RectTransform)button.transform, 0, i * 48, 0, 44);
            var icon = JournalUi.Icon(button.transform, "Icon");
            ItemUi.TopLeft(icon.rectTransform, 6, 5, 34, 34);
            JournalUi.Show(icon, entry.Icon);
            var title = JournalUi.Label(button.transform, "Name", font, entry.Title, 15, ItemUi.Ink);
            CraftingMenu.Put(title.rectTransform, entry.Icon ? 46 : 10, 0, 6, 44);
        }
        index.SetHeight(entries.Count * 48, true);
        int start = entries.FindIndex(e => e.Id == selections[(int)section]);
        Show(entries.Count == 0 ? -1 : Mathf.Max(0, start));
        if (start > 0) index.EnsureVisible(rowButtons[start].rectTransform);
    }

    private void PopulateTexts()
    {
        foreach (var pair in player.GetKnownTexts())
            entries.Add(new Entry("text:" + pair.Key, JournalUi.Local(pair.Key.Replace("\u0016", "")),
                JournalUi.Local(pair.Value.Replace("\u0016", "")), null, true));
        entries.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Title, b.Title));
    }

    private void UpdateCounts()
    {
        foreach (var group in unseen) group.Clear();
        var db = ObjectDB.instance;
        if (db && db != catalog)
        {
            catalog = db;
            materialIds.Clear();
            foreach (var prefab in db.m_items)
                if (prefab && prefab.TryGetComponent<ItemDrop>(out var drop)
                    && drop.m_itemData.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Material)
                    materialIds.Add("item:" + drop.m_itemData.m_shared.m_name);
        }
        foreach (var id in NewDiscoveries.Unread)
        {
            var group = id.StartsWith("text:", StringComparison.Ordinal) ? Section.Texts
                : id.StartsWith("building:", StringComparison.Ordinal) ? Section.Building
                : materialIds.Contains(id) ? Section.Materials : Section.Items;
            unseen[(int)group].Add(id);
        }
        revision = NewDiscoveries.Revision;
        for (int i = 0; i < sections.Length; i++)
        {
            int count = unseen[i].Count;
            labels[i].text = Title((Section)i) + (count > 0 ? $" <color=#FFCC62>{count}</color>" : "");
            frames[i].gameObject.SetActive(count > 0);
            sparks[i].gameObject.SetActive(count > 0);
        }
        markRead.interactable = unseen[(int)section].Count > 0;
    }

    internal string ReadReport(string token)
    {
        ReadTexts(native);
        foreach (object text in (IList)NativeTexts.GetValue(native))
            if (JournalUi.Local((string)NativeTopic.GetValue(text)) == JournalUi.Local(token))
                return JournalUi.Local((string)NativeBody.GetValue(text));
        return "—";
    }

    private void PopulateDiscoveries()
    {
        var db = ObjectDB.instance;
        if (!db) return;
        var ranks = LoreDiscoveries.Ranks(player);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var prefab in db.m_items)
        {
            if (!prefab || !prefab.TryGetComponent<ItemDrop>(out var drop)) continue;
            var item = drop.m_itemData;
            var shared = item.m_shared;
            if (section == Section.Building)
            {
                if (!shared.m_buildPieces) continue;
                foreach (var piecePrefab in shared.m_buildPieces.m_pieces)
                {
                    if (!piecePrefab || !piecePrefab.TryGetComponent<Piece>(out var piece) || !piece.m_enabled ||
                        !player.IsRecipeKnown(piece.m_name) || !seen.Add(piece.m_name)) continue;
                    var costs = new List<string>();
                    foreach (var cost in piece.m_resources ?? Array.Empty<Piece.Requirement>())
                        if (cost != null && cost.m_resItem && cost.GetAmount(1) > 0)
                            costs.Add($"{JournalUi.Local(cost.m_resItem.m_itemData.m_shared.m_name)} × {cost.GetAmount(1)}");
                    string description = JournalUi.Local(piece.m_description);
                    if (costs.Count > 0)
                    {
                        if (description.Length > 0) description += "\n\n";
                        description += MenuStyle.Translate("Materials", "Материалы") + "\n" + string.Join("\n", costs);
                    }
                    Add("building:" + piece.m_name, piece.m_name, description, piece.m_icon);
                }
                continue;
            }

            var type = shared.m_itemType;
            bool material = type == ItemDrop.ItemData.ItemType.Material;
            if ((section == Section.Materials) != material || type == ItemDrop.ItemData.ItemType.Trophy ||
                !player.IsMaterialKnown(shared.m_name) && !player.IsRecipeKnown(shared.m_name) ||
                !seen.Add(shared.m_name)) continue;
            Add("item:" + shared.m_name, shared.m_name, JournalUi.Local(shared.m_description), item.GetIcon());
        }
        entries.Sort((a, b) => a.Order != b.Order ? b.Order.CompareTo(a.Order) :
            StringComparer.CurrentCultureIgnoreCase.Compare(a.Title, b.Title));

        void Add(string id, string name, string description, Sprite icon)
        {
            ranks.TryGetValue(id, out int rank);
            entries.Add(new Entry(id, JournalUi.Local(name), description, icon, richText: true) { Order = NewDiscoveries.Has(id) ? rank + 1000 : rank });
        }
    }

    private void SelectEntry(int row)
    {
        Show(row);
        NewDiscoveries.Read(entries[row].Id);
    }

    private void Show(int row)
    {
        if (selected >= 0 && selected < rowButtons.Count) rowButtons[selected].sprite = art["button"];
        selected = row;
        var entry = row >= 0 ? entries[row] : null;
        if (entry != null)
        {
            rowButtons[row].sprite = art["selected"];
            selections[(int)section] = entry.Id;
        }
        JournalUi.Show(illustration, entry?.Icon);
        heading.text = entry?.Title ?? MenuStyle.Translate("Nothing recorded yet", "Здесь пока нет записей");
        body.richText = entry?.RichText == true;
        body.text = entry == null
            ? MenuStyle.Translate("Discover something in the world to add it to your journal.",
                "Откройте что-нибудь в мире, чтобы добавить запись в журнал.")
            : string.IsNullOrWhiteSpace(entry.Body)
                ? MenuStyle.Translate("Discovered", "Открыто")
                : entry.Body;
        LayoutReader(true);
    }

    private void LayoutReader(bool reset)
    {
        readerWidth = reader.Content.rect.width;
        float width = Mathf.Max(32, readerWidth - 14);
        float top = illustration.enabled ? 78 : 8;
        float titleHeight = Mathf.Max(31, heading.GetPreferredValues(heading.text, width, 0).y + 3);
        float bodyHeight = Mathf.Max(32, body.GetPreferredValues(body.text, width, 0).y + 5);
        CraftingMenu.Put(heading.rectTransform, 7, top, 7, titleHeight);
        CraftingMenu.Put(body.rectTransform, 7, top + titleHeight + 10, 7, bodyHeight);
        reader.SetHeight(top + titleHeight + bodyHeight + 22, reset);
    }

    private static string Title(Section value) => value switch
    {
        Section.Texts => MenuStyle.Translate("Tutorials", "Обучение"),
        Section.Materials => MenuStyle.Translate("Materials", "Материалы"),
        Section.Building => MenuStyle.Translate("Building", "Строения"),
        _ => MenuStyle.Translate("Items", "Предметы")
    };
}

internal static class LoreDiscoveries
{
    private const string SaveKey = "valheimnewui_lore_discoveries";
    private const int HistoryLimit = 200;

    internal static Dictionary<string, int> Ranks(Player player)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        if (!player.TryGetUniqueKeyValue(SaveKey, out var saved)) return result;
        int rank = 0;
        foreach (string key in saved.Split('|'))
            if (key.Length > 0) result[Uri.UnescapeDataString(key)] = ++rank;
        return result;
    }

    private static void Record(Player player, string key)
    {
        if (player != Player.m_localPlayer) return;
        string encoded = Uri.EscapeDataString(key);
        player.TryGetUniqueKeyValue(SaveKey, out var saved);
        var values = string.IsNullOrEmpty(saved) ? Array.Empty<string>() : saved.Split('|');
        if (Array.IndexOf(values, encoded) >= 0) return;
        int offset = Mathf.Max(0, values.Length - HistoryLimit + 1);
        string previous = string.Join("|", values, offset, values.Length - offset);
        player.AddUniqueKeyValue(SaveKey, previous.Length == 0 ? encoded : previous + "|" + encoded);
    }

    [HarmonyPatch(typeof(Player), nameof(Player.AddKnownText))]
    private static class TextDiscovery
    {
        private static void Prefix(Dictionary<string, string> ___m_knownTexts, out int __state) =>
            __state = ___m_knownTexts.Count;

        private static void Postfix(Player __instance, string __0, Dictionary<string, string> ___m_knownTexts, int __state)
        {
            if (___m_knownTexts.Count > __state) NewDiscoveries.Record(__instance, "text:" + __0);
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.AddKnownItem))]
    private static class ItemDiscovery
    {
        private static void Prefix(Player __instance, ItemDrop.ItemData item, out bool __state) =>
            __state = item != null && !__instance.IsMaterialKnown(item.m_shared.m_name);

        private static void Postfix(Player __instance, ItemDrop.ItemData item, bool __state)
        {
            if (__state && __instance.IsMaterialKnown(item.m_shared.m_name))
            {
                string key = "item:" + item.m_shared.m_name;
                Record(__instance, key);
                if (item.m_shared.m_itemType != ItemDrop.ItemData.ItemType.Trophy)
                    NewDiscoveries.Record(__instance, key);
            }
        }
    }

    [HarmonyPatch(typeof(Player), "AddKnownPiece")]
    private static class PieceDiscovery
    {
        private static void Prefix(Player __instance, Piece piece, out bool __state) =>
            __state = piece && !__instance.IsRecipeKnown(piece.m_name);

        private static void Postfix(Player __instance, Piece piece, bool __state)
        {
            if (!__state || !__instance.IsRecipeKnown(piece.m_name)) return;
            string key = "building:" + piece.m_name;
            Record(__instance, key);
            if (piece.m_enabled && !piece.m_repairPiece && !piece.m_removePiece)
                NewDiscoveries.Record(__instance, key);
        }
    }

    [HarmonyPatch(typeof(Player), "AddKnownRecipe")]
    private static class RecipeDiscovery
    {
        private static void Prefix(Player __instance, Recipe recipe, out bool __state) =>
            __state = recipe && recipe.m_item && !__instance.IsRecipeKnown(recipe.m_item.m_itemData.m_shared.m_name);

        private static void Postfix(Player __instance, Recipe recipe, bool __state)
        {
            if (!__state) return;
            string name = recipe.m_item.m_itemData.m_shared.m_name;
            if (__instance.IsRecipeKnown(name)) Record(__instance, "item:" + name);
        }
    }
}
