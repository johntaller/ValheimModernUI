using System;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class SettingsMenu : IDisposable
{
    private static readonly AccessTools.FieldRef<Settings, GameObject> NativePanel =
        AccessTools.FieldRefAccess<Settings, GameObject>("m_settingsPanel");
    private static readonly AccessTools.FieldRef<Settings, Button> NativeBack =
        AccessTools.FieldRefAccess<Settings, Button>("m_backButton");
    private static readonly AccessTools.FieldRef<Settings, Button> NativeApply =
        AccessTools.FieldRefAccess<Settings, Button>("m_okButton");
    internal static readonly AccessTools.FieldRef<Settings, TabHandler> NativeTabs =
        AccessTools.FieldRefAccess<Settings, TabHandler>("m_tabHandler");

    private readonly MenuStyle style;
    private readonly Artwork art;
    private readonly TabHandler handler;
    private readonly RectTransform frame, rail, bodyPanel, headingBar, modernPage;
    private readonly SettingsPageView[] pages;
    private readonly string[] names;
    private readonly TextMeshProUGUI heading, previewLabel;
    private readonly TMP_Text backCaption, applyCaption;
    private readonly string backText, applyText;
    private readonly string cancel = MenuStyle.Translate("Cancel", "Отмена");
    private readonly string apply = MenuStyle.Translate("Apply", "Применить");
    private int selected = -1, railSelected = -1;
    private float nextScan;
    private readonly System.Collections.Generic.HashSet<Button> placedBacks = new();

    internal Settings Owner { get; }
    internal LiveGraphicsMenu Live { get; private set; }
    private readonly TMP_FontAsset brand;

    internal SettingsMenu(Settings settings, Artwork art)
    {
        Owner = settings;
        this.art = art;
        style = new MenuStyle(art);
        handler = NativeTabs(settings);
        var native = NativePanel(settings);
        var parent = (RectTransform)(native ? native.transform : handler.transform);
        var firstTab = handler.m_tabs.Find(tab => tab.m_button)?.m_button;
        var baseFont = firstTab ? firstTab.GetComponentInChildren<TMP_Text>(true)?.font : TMP_Settings.defaultFontAsset;
        var sans = FindSans(settings.transform) ?? baseFont;
        // Titles, tabs and buttons use the game's carved face; the controls keep the plain one.
        brand = HudStyle.BrandFont(baseFont);

        frame = ItemUi.Image(parent, "NewUI_Settings", art["panel"]).rectTransform;
        ItemUi.Stretch(frame, new Vector2(40, 32), new Vector2(-40, -32));
        frame.GetComponent<Image>().raycastTarget = true;
        frame.SetAsLastSibling();
        HideNativeChrome(parent, frame);

        var title = MenuStyle.Label(frame, "SettingsTitle", brand, Localization.instance.Localize("$menu_settings"),
            25, ItemUi.Accent);
        title.fontStyle = FontStyles.Normal;
        CraftingMenu.Put(title.rectTransform, 18, 8, 18, 34);

        previewLabel = MenuStyle.Label(frame, "Preview", sans, MenuStyle.Translate("Live preview", "Предпросмотр"),
            15, ItemUi.Muted, TextAlignmentOptions.MidlineRight);
        CraftingMenu.Put(previewLabel.rectTransform, 200, 8, 20, 34);
        rail = ItemUi.Rect(frame, "CategoryRail");
        bodyPanel = ItemUi.Image(frame, "SettingsBody", art["slot"]).rectTransform;

        headingBar = ItemUi.Rect(bodyPanel, "Heading");
        CraftingMenu.Put(headingBar, 14, 4, 12, 32);
        heading = MenuStyle.Label(headingBar, "CurrentCategory", brand, "", 21, ItemUi.Accent);
        heading.fontStyle = FontStyles.Normal;
        ItemUi.Stretch(heading.rectTransform, Vector2.zero, new Vector2(-130, 0));
        var separator = ItemUi.Image(bodyPanel, "Divider");
        separator.color = MenuStyle.Edge;
        CraftingMenu.Put(separator.rectTransform, 14, 38, 14, 1);
        var body = ItemUi.Rect(bodyPanel, "SettingsControls");
        ItemUi.Stretch(body, new Vector2(4, 6), new Vector2(-4, -42));

        pages = new SettingsPageView[handler.m_tabs.Count];
        names = new string[pages.Length];
        for (int i = 0; i < pages.Length; i++)
        {
            var tab = handler.m_tabs[i];
            if (tab.m_page && tab.m_page.GetComponent<ModernSettingsPage>())
            {
                modernPage = tab.m_page;
                style.Remember(new MenuRect(modernPage).Restore);
                Move(modernPage, body);
                ItemUi.Stretch(modernPage, Vector2.zero, Vector2.zero);
            }
            else if (tab.m_page) pages[i] = new SettingsPageView(tab.m_page, body, style, art, sans);
            if (!tab.m_button) continue;
            var button = tab.m_button;
            var rect = (RectTransform)button.transform;
            var label = button.GetComponentInChildren<TMP_Text>(true);
            names[i] = label ? label.text : "";
            style.Remember(new MenuRect(rect).Restore);
            Move(rect, rail);
            MenuStyle.StyleButton(button, art, style);
            var colors = button.colors;
            colors.disabledColor = Color.white;
            button.colors = colors;
            var selectedObj = button.transform.Find("Selected");
            if (selectedObj) style.Hide(selectedObj.gameObject);
            if (label)
            {
                style.Font(label, brand);
                FitTab(label);
                style.Text(label, ItemUi.Muted, 16);
                Align(label, TextAlignmentOptions.Center, new Vector4(14, 0, 14, 0));
            }
        }

        backCaption = FooterButton(NativeBack(settings), 160, primary: false);
        applyCaption = FooterButton(NativeApply(settings), 20, primary: true);
        backText = backCaption?.text;
        applyText = applyCaption?.text;
        LayoutCategories(false);
        Refresh();
    }

    // Keep every tab reachable without covering the character in the middle of the scene.
    private void LayoutCategories(bool compact)
    {
        previewLabel.gameObject.SetActive(compact);
        if (!compact) RestoreCaptions();
        const int columns = 4;
        int rows = (rail.childCount + columns - 1) / columns;
        if (compact) CraftingMenu.Put(rail, 14, 48, 14, rows * 39);
        else
        {
            rail.anchorMin = Vector2.zero;
            rail.anchorMax = Vector2.up;
            rail.offsetMin = new Vector2(14, 54);
            rail.offsetMax = new Vector2(194, -50);
        }
        ItemUi.Stretch(bodyPanel, new Vector2(compact ? 14 : 206, 54),
            new Vector2(-14, compact ? -52 - rows * 39 : -50));
        for (int i = 0; i < rail.childCount; i++)
        {
            var rect = (RectTransform)rail.GetChild(i);
            if (!compact) CraftingMenu.Put(rect, 0, i * 39, 0, 34);
            else
            {
                int row = i / columns;
                int count = Math.Min(columns, rail.childCount - row * columns);
                float step = (rail.rect.width + 6) / count;
                ItemUi.TopLeft(rect, (i % columns) * step, row * 39, step - 6, 34);
            }
        }
    }

    private void RestoreCaptions()
    {
        if (backCaption) backCaption.text = backText;
        if (applyCaption) applyCaption.text = applyText;
    }

    internal static TMP_FontAsset FindSans(Transform root)
    {
        foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
            if (text.font && text.font.name.IndexOf("Sans", StringComparison.OrdinalIgnoreCase) >= 0) return text.font;
        return null;
    }

    private void FitTab(TMP_Text label)
    {
        var auto = label.enableAutoSizing;
        var min = label.fontSizeMin;
        var max = label.fontSizeMax;
        var material = label.fontSharedMaterial;
        var original = label.fontStyle;
        var wrapping = label.textWrappingMode;
        style.Remember(() =>
        {
            if (!label) return;
            label.enableAutoSizing = auto;
            label.fontSizeMin = min;
            label.fontSizeMax = max;
            label.fontSharedMaterial = material;
            label.fontStyle = original;
            label.textWrappingMode = wrapping;
        });
        label.fontSharedMaterial = brand.material;
        label.fontStyle = FontStyles.Normal;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.enableAutoSizing = true;
        label.fontSizeMin = 12;
        label.fontSizeMax = 16;
    }

    private void Align(TMP_Text label, TextAlignmentOptions alignment, Vector4 margin)
    {
        var previous = label.alignment;
        var spacing = label.margin;
        style.Remember(() =>
        {
            if (!label) return;
            label.alignment = previous;
            label.margin = spacing;
        });
        label.alignment = alignment;
        label.margin = margin;
    }

    private void HideNativeChrome(RectTransform parent, RectTransform replacement)
    {
        var plate = parent.GetComponent<Image>();
        if (plate) style.Hide(plate);
        foreach (var image in parent.GetComponentsInChildren<Image>(false))
        {
            if (image.transform.IsChildOf(replacement) || image == plate || image.GetComponentInParent<Selectable>()) continue;
            bool tabPage = handler.m_tabs.Exists(tab => tab.m_page && image.transform.IsChildOf(tab.m_page));
            Rect bounds = image.rectTransform.rect;
            if (!tabPage && (image.name == "HeaderLine" || bounds.width >= parent.rect.width * 0.65f &&
                bounds.height >= parent.rect.height * 0.55f)) style.Hide(image);
        }
        string settingsTitle = Localization.instance.Localize("$menu_settings");
        foreach (var label in parent.GetComponentsInChildren<TMP_Text>(true))
        {
            if (!label.transform.IsChildOf(replacement) && (label.text == "$menu_settings" || label.text == settingsTitle))
                style.Hide(label);
        }
    }

    private TMP_Text FooterButton(Button button, float right, bool primary)
    {
        if (!button) return null;
        var rect = (RectTransform)button.transform;
        style.Remember(new MenuRect(rect).Restore);
        Move(rect, frame);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 0);
        rect.sizeDelta = new Vector2(128, 34);
        rect.anchoredPosition = new Vector2(-right, 10);
        MenuStyle.StyleButton(button, art, style);
        var caption = button.GetComponentInChildren<TMP_Text>(true);
        if (!caption) return null;
        style.Remember(new MenuRect(caption.rectTransform).Restore);
        ItemUi.Stretch(caption.rectTransform, new Vector2(10, 4), new Vector2(-10, -4));
        style.Font(caption, brand);
        FitTab(caption);
        style.Text(caption, primary ? ItemUi.Accent : ItemUi.Ink, 16);
        return caption;
    }

    private static void Move(RectTransform rect, Transform parent)
    {
        rect.SetParent(parent, false);
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;
    }

    internal void Refresh()
    {
        if (!handler || !frame) return;
        int tab = ActiveTab();
        if (Live == null && tab != selected && tab >= 0 && tab < pages.Length &&
            Menu.instance && Player.m_localPlayer && UnifiedPopup.IsAvailable() &&
            pages[tab]?.Page is { } page && page.TryGetComponent<Valheim.SettingsGui.GraphicsSettings>(out var graphics))
            Live = new LiveGraphicsMenu(Owner, graphics, frame, art);
        if (Live != null)
        {
            bool wasVisible = Live.Visible;
            Live.Layout();
            if (wasVisible != Live.Visible) LayoutCategories(Live.Visible);
            // Localize rewrites the native captions when a dialog re-enables the buttons.
            if (Live.Visible)
            {
                if (backCaption && backCaption.text != cancel) backCaption.text = cancel;
                if (applyCaption && applyCaption.text != apply) applyCaption.text = apply;
            }
        }
        for (int i = 0; i < pages.Length; i++) pages[i]?.Refresh(i == tab);
        if (tab >= 0 && tab < pages.Length && tab != selected)
        {
            selected = tab;
            // A tab without a rail button, such as the radial menu options, is a subpage of the last rail tab.
            if (handler.m_tabs[tab].m_button) railSelected = tab;
            heading.text = Localization.instance.Localize(names[tab] ?? "");
            if (string.IsNullOrEmpty(heading.text)) heading.text = SubpageTitle(tab);
            for (int i = 0; i < pages.Length; i++)
            {
                var button = handler.m_tabs[i].m_button;
                bool current = i == railSelected;
                var label = button ? button.GetComponentInChildren<TMP_Text>(true) : null;
                if (label) label.color = current ? ItemUi.Accent : ItemUi.Muted;
            }
            nextScan = 0;
        }
        for (int i = 0; i < pages.Length; i++)
        {
            var back = pages[i]?.Back;
            if (!back) continue;
            PlaceSubpageBack(back);
            if (back.gameObject.activeSelf != (i == tab)) back.gameObject.SetActive(i == tab);
        }
        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + 0.2f;
        // Tabs can create additional rows and popups as input devices and settings change.
        style.Scan(frame, modernPage);
    }

    // Opening a subpage such as the radial menu options shows its page without changing the handler's tab.
    private int ActiveTab()
    {
        int tab = handler.GetActiveTab();
        if (tab >= 0 && tab < pages.Length && handler.m_tabs[tab].m_page && handler.m_tabs[tab].m_page.gameObject.activeSelf)
            return tab;
        for (int i = 0; i < handler.m_tabs.Count; i++)
            if (handler.m_tabs[i].m_page && handler.m_tabs[i].m_page.gameObject.activeSelf) return i;
        return tab;
    }

    // The heading of a subpage repeats the caption of the button that opens it.
    private string SubpageTitle(int tab)
    {
        var page = handler.m_tabs[tab].m_page;
        if (!page) return "";
        string key = page.name.Replace("Tab", "").ToLowerInvariant();
        foreach (var button in frame.GetComponentsInChildren<Button>(true))
        {
            if (button.name.Replace(" ", "").ToLowerInvariant().IndexOf(key, StringComparison.Ordinal) < 0) continue;
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label && !string.IsNullOrWhiteSpace(label.text)) return label.text;
        }
        return "";
    }

    // A subpage's own back button moves into the heading, where it stays visible above the list.
    private void PlaceSubpageBack(Button back)
    {
        if (!placedBacks.Add(back)) return;
        var rect = (RectTransform)back.transform;
        bool wasActive = back.gameObject.activeSelf;
        style.Remember(() => { if (back) back.gameObject.SetActive(wasActive); });
        style.Remember(new MenuRect(rect).Restore);
        Move(rect, headingBar);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 0.5f);
        rect.sizeDelta = new Vector2(120, 34);
        rect.anchoredPosition = Vector2.zero;
        MenuStyle.StyleButton(back, art, style);
        var caption = back.GetComponentInChildren<TMP_Text>(true);
        style.Font(caption, brand);
        style.Text(caption, ItemUi.Ink, 15);
    }

    public void Dispose()
    {
        if (Live?.Visible == true) RestoreCaptions();
        Live?.Dispose();
        style.Dispose();
        foreach (var page in pages) page?.Dispose();
        ItemUi.Destroy(frame);
    }
}
