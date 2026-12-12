using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class TrophiesPage
{
    private readonly Artwork art;
    private readonly TMP_FontAsset font;
    private readonly JournalScroll gallery, reader;
    private readonly TextMeshProUGUI summary, name, lore, empty;
    private readonly Image portrait;
    private readonly Button back;
    private readonly List<Trophy> trophies = new();
    private readonly List<Image> cards = new();
    private Trophy active;
    private float cardWidth, detailWidth;
    internal readonly RectTransform Root;

    internal TrophiesPage(Transform parent, Artwork art, TMP_FontAsset font)
    {
        this.art = art;
        this.font = font;
        Root = ItemUi.Rect(parent, "NewUI_Trophies");
        ItemUi.Stretch(Root, Vector2.zero, Vector2.zero);
        summary = JournalUi.Label(Root, "CollectionSize", font, "", 18, ItemUi.Accent);
        CraftingMenu.Put(summary.rectTransform, 4, 0, 4, 34);
        gallery = new JournalScroll(JournalUi.Split(Root, "Collection", 0, 1, 42), art, "TrophyGallery");
        empty = JournalUi.Label(gallery.Content, "EmptyCollection", font,
            MenuStyle.Translate("Defeat creatures to discover your first trophies.", "Побеждайте существ, чтобы найти первые трофеи."),
            18, ItemUi.Ink, true);
        CraftingMenu.Put(empty.rectTransform, 12, 14, 12, 58);

        back = MenuStyle.Button(Root, art, font, MenuStyle.Translate("‹  Collection", "‹  Коллекция"), Back, out _);
        back.name = "BackToTrophies";
        ItemUi.TopLeft((RectTransform)back.transform, 0, 0, 146, 34);
        reader = new JournalScroll(JournalUi.Split(Root, "TrophyDisplay", 0, 1, 42), art, "TrophyDetails");
        var backdrop = ItemUi.Image(reader.Content, "DisplayPlate", art["slot"]);
        CraftingMenu.Put(backdrop.rectTransform, 0, 0, 0, 160);
        portrait = JournalUi.Icon(backdrop.transform, "TrophyPortrait");
        portrait.rectTransform.anchorMin = portrait.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        portrait.rectTransform.sizeDelta = new Vector2(142, 142);
        portrait.rectTransform.anchoredPosition = Vector2.zero;
        name = JournalUi.Label(reader.Content, "TrophyName", font, "", 23, ItemUi.Accent, true);
        lore = JournalUi.Label(reader.Content, "TrophyLore", font, "", 17, ItemUi.Ink, true);
        lore.alignment = TextAlignmentOptions.TopLeft;
        lore.richText = true;
        reader.Root.parent.gameObject.SetActive(false);
        back.gameObject.SetActive(false);
        Root.gameObject.SetActive(false);
    }

    internal void Open(Player owner)
    {
        Root.gameObject.SetActive(true);
        var db = ObjectDB.instance;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        trophies.Clear();
        if (db)
            foreach (string prefab in owner.GetTrophies())
            {
                if (!seen.Add(prefab)) continue;
                var obj = db.GetItemPrefab(prefab);
                if (obj && obj.TryGetComponent<ItemDrop>(out var item)) trophies.Add(new Trophy(item.m_itemData));
            }
        trophies.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name));
        summary.text = MenuStyle.Translate($"Collected  {trophies.Count}", $"Собрано  {trophies.Count}");
        foreach (var card in cards) ItemUi.Destroy(card);
        cards.Clear();
        empty.enabled = trophies.Count == 0;
        foreach (var trophy in trophies)
        {
            var button = MenuStyle.Button(gallery.Content, art, font, "", () => Show(trophy), out var label);
            label.gameObject.SetActive(false);
            button.name = "TrophyCard";
            trophy.Button = button;
            gallery.Track(button);
            cards.Add((Image)button.targetGraphic);
            var icon = JournalUi.Icon(button.transform, "TrophyIcon");
            ItemUi.Stretch(icon.rectTransform, new Vector2(10, 32), new Vector2(-10, -9));
            JournalUi.Show(icon, trophy.Item.GetIcon());
            var caption = JournalUi.Label(button.transform, "TrophyLabel", font, trophy.Name, 15, ItemUi.Ink);
            caption.alignment = TextAlignmentOptions.Center;
            ItemUi.TopLeft(caption.rectTransform, 0, 0, 1, 1);
            caption.rectTransform.anchorMin = Vector2.zero;
            caption.rectTransform.anchorMax = Vector2.right;
            caption.rectTransform.offsetMin = new Vector2(5, 5);
            caption.rectTransform.offsetMax = new Vector2(-5, 29);
        }

        active = null;
        Back();
        LayoutGallery(true);
    }

    internal void Refresh()
    {
        if (active == null)
        {
            if (cardWidth != gallery.Content.rect.width) LayoutGallery(false);
        }
        else if (detailWidth != reader.Content.rect.width) LayoutDetail(false);
    }

    private void LayoutGallery(bool reset)
    {
        cardWidth = gallery.Content.rect.width;
        const float gap = 6;
        int columns = Mathf.Clamp(Mathf.FloorToInt((cardWidth + gap) / 136), 2, 4);
        float width = Mathf.Max(1, (cardWidth - (columns - 1) * gap) / columns);
        float height = Mathf.Clamp(width, 92, 130);
        for (int i = 0; i < cards.Count; i++)
            ItemUi.TopLeft(cards[i].rectTransform, i % columns * (width + gap), i / columns * (height + gap), width, height);
        gallery.SetHeight(Mathf.Max(80, Mathf.CeilToInt((float)cards.Count / columns) * (height + gap)), reset);
    }

    private void Show(Trophy trophy)
    {
        active = trophy;
        gallery.Root.parent.gameObject.SetActive(false);
        reader.Root.parent.gameObject.SetActive(true);
        summary.enabled = false;
        back.gameObject.SetActive(true);
        JournalUi.Show(portrait, trophy.Item.GetIcon());
        name.text = trophy.Name;
        string token = trophy.Item.m_shared.m_name + "_lore";
        string text = JournalUi.Local(token);
        lore.text = text == token || text == "[" + token.TrimStart('$') + "]"
            ? JournalUi.Local(trophy.Item.m_shared.m_description) : text;
        LayoutDetail(true);
        if (ZInput.IsGamepadActive()) back.Select();
    }

    private void Back()
    {
        var previous = active;
        active = null;
        summary.enabled = true;
        back.gameObject.SetActive(false);
        reader.Root.parent.gameObject.SetActive(false);
        gallery.Root.parent.gameObject.SetActive(true);
        if (previous != null && ZInput.IsGamepadActive()) previous.Button.Select();
    }

    private void LayoutDetail(bool reset)
    {
        detailWidth = reader.Content.rect.width;
        float width = Mathf.Max(32, detailWidth - 16);
        float titleHeight = Mathf.Max(32, name.GetPreferredValues(name.text, width, 0).y + 4);
        float loreHeight = Mathf.Max(32, lore.GetPreferredValues(lore.text, width, 0).y + 6);
        CraftingMenu.Put(name.rectTransform, 8, 172, 8, titleHeight);
        CraftingMenu.Put(lore.rectTransform, 8, 180 + titleHeight, 8, loreHeight);
        reader.SetHeight(188 + titleHeight + loreHeight, reset);
    }

    private sealed class Trophy
    {
        internal readonly ItemDrop.ItemData Item;
        internal readonly string Name;
        internal Button Button;

        internal Trophy(ItemDrop.ItemData item)
        {
            Item = item;
            Name = JournalUi.Local(item.m_shared.m_name);
        }
    }
}
