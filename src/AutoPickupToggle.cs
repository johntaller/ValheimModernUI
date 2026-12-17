using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class AutoPickupToggle
{
    private const float Height = 32;
    private const float ListSize = 31;
    private const float Gap = 6;
    private const float Inset = 3;
    private readonly RectTransform rect, handleArea;
    private readonly Image handle;
    private readonly Slider slider;
    private readonly TMP_Text[] labels = new TMP_Text[3];
    private readonly AutoPickupFilter filter;
    private AutoPickupMode? previous;

    internal AutoPickupToggle(RectTransform parent, Canvas canvas, Artwork art, TMP_FontAsset font)
    {
        rect = ItemUi.Rect(parent, "AutoPickup");
        var title = JournalUi.Label(rect, "Title", font,
            MenuStyle.Translate(JournalUi.Local("$hud_autopickup"), "Автоподбор"), 13, ItemUi.Muted);
        ItemUi.TopLeft(title.rectTransform, 2, -1, 150, 15);

        var track = ItemUi.Image(rect, "Mode", art["pill"]);
        track.color = new Color32(10, 13, 14, 235);
        track.raycastTarget = true;
        ItemUi.Stretch(track.rectTransform, new Vector2(0, 0), new Vector2(-ListSize - Gap, -14));

        handleArea = ItemUi.Rect(track.transform, "SlidingArea");
        handle = ItemUi.Image(handleArea, "Handle", art["pill"]);
        handle.color = ItemUi.Accent;
        ItemUi.Stretch(handle.rectTransform, Vector2.zero, Vector2.zero);
        slider = track.gameObject.AddComponent<Slider>();
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.wholeNumbers = true;
        slider.maxValue = (int)AutoPickupMode.Whitelist;
        slider.interactable = AutoPickupFilter.ModeAvailable;
        slider.colors = MenuStyle.Palette;
        slider.onValueChanged.AddListener(ChangeMode);

        var captions = ItemUi.Rect(track.transform, "Captions");
        ItemUi.Stretch(captions, new Vector2(Inset, 0), new Vector2(-Inset, 0));
        AddCaption(captions, font, AutoPickupMode.Off, "Off", "Выкл");
        AddCaption(captions, font, AutoPickupMode.All, "All", "Всё");
        AddCaption(captions, font, AutoPickupMode.Whitelist, "List", "Список");

        var list = ItemUi.Rect(rect, "Filter");
        list.anchorMin = list.anchorMax = list.pivot = new Vector2(1, 0.5f);
        list.anchoredPosition = new Vector2(0, -0.5f);
        list.sizeDelta = new Vector2(ListSize, ListSize);
        var options = list.gameObject.AddComponent<Button>();
        UIKitButton.Simple(options, art, art.UiKit("icon-menu"));
        filter = new AutoPickupFilter(canvas, art, font);
        options.onClick.AddListener(filter.Open);
        SetVisible(false);
    }

    private void AddCaption(RectTransform parent, TMP_FontAsset font, AutoPickupMode mode, string english, string russian)
    {
        int index = (int)mode;
        var caption = MenuStyle.Label(parent, mode.ToString(), font, MenuStyle.Translate(english, russian),
            13, ItemUi.Muted, TextAlignmentOptions.Center);
        var area = caption.rectTransform;
        area.anchorMin = new Vector2(index / 3f, 0);
        area.anchorMax = new Vector2((index + 1) / 3f, 1);
        area.offsetMin = area.offsetMax = Vector2.zero;
        labels[index] = caption;
    }

    internal bool IsOpen => filter.IsOpen;

    internal void Align(float left, float top, float width)
    {
        ItemUi.TopLeft(rect, left, top, width, Height);
        float segment = (width - ListSize - Gap - Inset * 2) / labels.Length;
        float margin = Inset + segment / 2;
        ItemUi.Stretch(handleArea, new Vector2(margin, 2), new Vector2(-margin, -2));
        handle.rectTransform.sizeDelta = new Vector2(segment - 2, 0);
    }

    internal void SetVisible(bool visible)
    {
        if (!visible) filter.Close();
        if (rect.gameObject.activeSelf != visible) rect.gameObject.SetActive(visible);
    }

    internal void Dispose()
    {
        filter.Dispose();
        ItemUi.Destroy(rect);
    }

    internal void Refresh()
    {
        if (IsOpen && !RecipePins.CanEdit(InventoryGui.instance)) filter.Close();
        var mode = AutoPickupFilter.GetMode(Player.m_localPlayer);
        if (previous == mode) return;
        previous = mode;
        slider.SetValueWithoutNotify((int)mode);
        for (int i = 0; i < labels.Length; i++)
            labels[i].color = i == (int)mode ? new Color32(29, 24, 18, 255) : ItemUi.Muted;
    }

    private void ChangeMode(float value)
    {
        var player = Player.m_localPlayer;
        if (!player) return;
        AutoPickupFilter.SetMode(player, (AutoPickupMode)value);
        Refresh();
    }
}
