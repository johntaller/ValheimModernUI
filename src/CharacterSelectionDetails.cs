using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class CharacterSelectionDetails
{
    private static readonly (PlayerStatType Stat, string English, string Russian)[] Metrics =
    {
        (PlayerStatType.EnemyKills, "Enemies defeated", "Врагов побеждено"),
        (PlayerStatType.Deaths, "Deaths", "Смертей"),
        (PlayerStatType.Crafts, "Items crafted", "Предметов создано"),
        (PlayerStatType.BuiltPieces, "Pieces placed", "Деталей построено"),
        (PlayerStatType.DistanceTraveled, "Distance travelled", "Пройдено"),
        (PlayerStatType.PortalsUsed, "Portal trips", "Порталы использованы")
    };

    private readonly Artwork art;
    private readonly TMP_FontAsset font;
    private readonly RectTransform panel;
    private readonly TextMeshProUGUI title, profileName;
    private readonly Button close;
    private readonly Canvas canvas;
    private RectTransform body;

    internal RectTransform Root { get; }
    internal bool IsOpen => Root && Root.gameObject.activeSelf;

    internal CharacterSelectionDetails(RectTransform parent, Artwork art, TMP_FontAsset font,
        TMP_FontAsset display, Material displayMaterial, UnityAction dismiss)
    {
        this.art = art;
        this.font = font;
        canvas = parent.GetComponentInParent<Canvas>(true);
        var shield = ItemUi.Image(parent, "NewUI_CharacterDetails");
        Root = shield.rectTransform;
        Root.gameObject.SetActive(false);
        shield.color = new Color32(6, 14, 16, 173);
        shield.raycastTarget = true;
        ItemUi.Stretch(Root, Vector2.zero, Vector2.zero);

        var plate = ItemUi.Image(Root, "DetailsPanel", art["panel"]);
        panel = plate.rectTransform;
        HudStyle.Center(panel, 0, 0, 650, 492);
        title = MenuStyle.Label(panel, "Title", display, "", 37, ItemUi.Accent);
        if (displayMaterial) title.fontSharedMaterial = displayMaterial;
        CraftingMenu.Put(title.rectTransform, 32, 24, 32, 47);
        profileName = MenuStyle.Label(panel, "Profile", font, "", 20, ItemUi.Ink);
        profileName.richText = false;
        CraftingMenu.Put(profileName.rectTransform, 33, 74, 32, 27);
        var rule = UIKitImage.In(panel, "Rule", art.UiKit("ornament-line"));
        rule.color = new Color(1, 1, 1, 0.60f);
        CraftingMenu.Put(rule.rectTransform, 32, 114, 32, 2);

        var closeRect = ItemUi.Rect(panel, "Close");
        closeRect.anchorMin = closeRect.anchorMax = closeRect.pivot = new Vector2(1, 0);
        closeRect.anchoredPosition = new Vector2(-32, 24);
        closeRect.sizeDelta = new Vector2(42, 42);
        close = closeRect.gameObject.AddComponent<Button>();
        close.onClick.AddListener(dismiss);
        var label = MenuStyle.Label(closeRect, "Label", display, Translate("Close", "Закрыть"),
            23, ItemUi.Ink, TextAlignmentOptions.Center);
        UIKitButton.Long(close, art, label);
        var shortcut = close.gameObject.AddComponent<UIGamePad>();
        shortcut.m_keyCode = KeyCode.Escape;
        shortcut.m_zinputKey = "JoyButtonB";
        shortcut.m_availableForConsoleMouse = true;
    }

    internal void Layout(float scale)
    {
        panel.localScale = Vector3.one * scale;
        var closeRect = (RectTransform)close.transform;
        closeRect.anchoredPosition = new Vector2(-32, 24);
        UiPixelGrid.Align(closeRect, canvas);
    }

    internal void Show(bool inventory, PlayerProfile profile, Player preview, float scale)
    {
        Hide();
        title.text = inventory ? Translate("Inventory", "Инвентарь") : Translate("Statistics", "Статистика");
        profileName.text = profile.GetName();
        body = ItemUi.Rect(panel, inventory ? "Inventory" : "Statistics");
        ItemUi.Stretch(body, new Vector2(32, 78), new Vector2(-32, -132));
        if (inventory) BuildInventory(preview.GetInventory());
        else BuildStatistics(profile, preview);
        Root.SetAsLastSibling();
        Root.gameObject.SetActive(true);
        Layout(scale);
        close.Select();
    }

    internal void Hide()
    {
        if (!IsOpen) return;
        Root.gameObject.SetActive(false);
        ItemUi.Destroy(body);
        body = null;
    }

    private void BuildInventory(Inventory inventory)
    {
        if (inventory == null)
        {
            Line(body, "Unavailable", Translate("Inventory unavailable", "Инвентарь недоступен"), 0, 0, 23);
            return;
        }
        var items = inventory.GetAllItems();
        int columns = inventory.GetWidth(), rows = inventory.GetHeight();
        const float gap = 5, usableWidth = 586, usableHeight = 208;
        if (columns <= 0 || rows <= 0) return;
        float cell = Mathf.Min((usableWidth + gap) / columns, (usableHeight + gap) / rows) - gap;
        if (cell <= 0) return;
        float left = (usableWidth - columns * (cell + gap) + gap) * 0.5f;
        var itemName = Line(body, "ItemName", "", 0, 247, 20);
        itemName.richText = false;
        var weight = Line(body, "Weight", $"{Translate("Weight", "Вес")}  {inventory.GetTotalWeight():0.#}", 0, 214, 18);
        weight.color = ItemUi.Accent;

        for (int y = 0; y < rows; y++)
        for (int x = 0; x < columns; x++)
        {
            var item = inventory.GetItemAt(x, y);
            var slot = ItemUi.Image(body, $"Slot_{x}_{y}", art[item?.m_equipped == true ? "selected" : "slot"]);
            ItemUi.TopLeft(slot.rectTransform, left + x * (cell + gap), y * (cell + gap), cell, cell);
            if (item == null) continue;
            var icon = ItemUi.Image(slot.transform, "ItemIcon", item.GetIcon());
            icon.enabled = icon.sprite;
            icon.preserveAspect = true;
            ItemUi.Stretch(icon.rectTransform, new Vector2(4, 4), new Vector2(-4, -4));
            if (item.m_stack > 1)
            {
                var count = MenuStyle.Label(slot.transform, "Stack", font, item.m_stack.ToString(), Mathf.Min(17, cell * 0.45f),
                    ItemUi.Ink, TextAlignmentOptions.BottomRight);
                ItemUi.Stretch(count.rectTransform, new Vector2(2, 1), new Vector2(-4, -2));
            }
            string description = Localization.instance.Localize(item.m_shared.m_name) +
                (item.m_equipped ? Translate("  ·  Equipped", "  ·  Экипировано") : "");
            var tip = slot.gameObject.AddComponent<CharacterSelectionHover>();
            tip.Changed = over => { if (over) itemName.text = description; };
            tip.Selected = () => itemName.text = description;
            slot.raycastTarget = true;
            var select = slot.gameObject.AddComponent<Button>();
            select.targetGraphic = slot;
            select.colors = MenuStyle.Palette;
            select.onClick.AddListener(() => itemName.text = description);
        }
        itemName.text = items.Count == 0 ? Translate("The inventory is empty", "Инвентарь пуст") : "";
    }

    private void BuildStatistics(PlayerProfile profile, Player preview)
    {
        var skills = preview ? preview.GetSkills() : null;
        string total = skills ? skills.GetTotalSkill().ToString("0") : "—";
        Line(body, "SkillTotal", $"{Translate("Total skill levels", "Сумма уровней навыков")}  {total}", 0, 0, 22)
            .color = ItemUi.Accent;
        for (int i = 0; i < Metrics.Length; i++)
        {
            var (stat, english, russian) = Metrics[i];
            float value = profile.GetStat(stat, DifficultyRequirement.RawStats);
            string number = stat == PlayerStatType.DistanceTraveled ? Distance(value) : value.ToString("N0");
            var metric = ItemUi.Image(body, stat.ToString(), art["slot"]);
            ItemUi.TopLeft(metric.rectTransform, i % 2 * 298, 46 + i / 2 * 61, 288, 51);
            var label = MenuStyle.Label(metric.transform, "Label", font, Translate(english, russian), 18, ItemUi.Ink);
            label.enableAutoSizing = true;
            label.fontSizeMin = 14;
            label.fontSizeMax = 18;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            ItemUi.Stretch(label.rectTransform, new Vector2(12, 0), new Vector2(-85, 0));
            var amount = MenuStyle.Label(metric.transform, "Value", font, number, 19, ItemUi.Accent,
                TextAlignmentOptions.MidlineRight);
            ItemUi.Stretch(amount.rectTransform, new Vector2(194, 0), new Vector2(-11, 0));
        }

        static string Distance(float meters) => meters >= 1000
            ? $"{meters / 1000:N1} {Translate("km", "км")}"
            : $"{meters:N0} {Translate("m", "м")}";
    }

    private TextMeshProUGUI Line(Transform parent, string name, string text, float x, float y, float size)
    {
        var label = MenuStyle.Label(parent, name, font, text, size, ItemUi.Ink);
        CraftingMenu.Put(label.rectTransform, x, y, 0, 31);
        return label;
    }

    private static string Translate(string english, string russian) => MenuStyle.Translate(english, russian);
}
