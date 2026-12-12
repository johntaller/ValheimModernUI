using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed partial class SelectionMenus : IDisposable
{
    private static readonly Color32 Surface = new(24, 35, 36, 250);
    private static readonly Color32 Inset = new(16, 25, 26, 255);
    private static readonly Color32 Row = new(36, 50, 49, 255);
    private static readonly Color32 Selected = new(79, 74, 49, 255);
    private static readonly Color32 SelectionWash = new(127, 103, 53, 105);
    private static readonly Color32 Hover = new(57, 72, 67, 255);
    private static readonly Color32 Focus = new(92, 102, 80, 255);
    private static readonly Color32 Gold = new(225, 187, 116, 255);
    private static readonly Color32 OnGold = new(29, 26, 19, 255);
    private const float WorldStep = 69;

    private readonly Artwork art;
    private readonly MenuStyle style;
    private readonly float originalWorldStep;
    private readonly AccessTools.FieldRef<FejdStartup, List<PlayerProfile>> profiles;
    private readonly AccessTools.FieldRef<FejdStartup, int> profileIndex;
    private readonly Action<FejdStartup, bool> updateWorldList;
    private readonly Dictionary<RectTransform, (MenuStyle Style, GameObject Selected, TMP_Text Name)> worldRows = new();
    private readonly List<RectTransform> removedWorldRows = new();
    private readonly RectTransform mainMenuBanner;
    private CanvasGroup worldView;
    private RectTransform worldBox;
    private MenuRect worldPanelOriginal;
    private ScrollRect worldScroll;
    private TextMeshProUGUI worldTitle, noWorlds;
    private bool worldFocused;
    private MenuRect worldBoxOriginal;
    private Image worldChrome;
    private bool worldChromeEnabled, worldChromeRaycast, worldExpanded;
    private readonly List<CanvasGroup> worldTabs = new();
    private bool worldTabsBlocked;
    private float nextDialogScan;

    internal FejdStartup Owner { get; }

    internal SelectionMenus(FejdStartup owner, Artwork art)
    {
        Owner = owner;
        this.art = art;
        style = new MenuStyle(art);
        originalWorldStep = owner.m_worldListElementStep;
        profiles = AccessTools.FieldRefAccess<FejdStartup, List<PlayerProfile>>("m_profiles");
        profileIndex = AccessTools.FieldRefAccess<FejdStartup, int>("m_profileIndex");
        updateWorldList = AccessTools.MethodDelegate<Action<FejdStartup, bool>>(
            AccessTools.Method(typeof(FejdStartup), "UpdateWorldList"));

        var logo = owner.m_mainMenu ? owner.m_mainMenu.transform.Find("Logo/Logo DeepNorth1 .0") : null;
        if (logo is RectTransform logoRect)
        {
            var banner = ItemUi.Image(logoRect, "ModernUI_Banner", art["main-menu-banner"]);
            banner.preserveAspect = true;
            mainMenuBanner = banner.rectTransform;
            mainMenuBanner.anchorMin = new Vector2(0.51f, 0.39f);
            mainMenuBanner.anchorMax = new Vector2(0.815f, 0.51f);
            mainMenuBanner.offsetMin = mainMenuBanner.offsetMax = Vector2.zero;
        }
    }

    internal void Refresh()
    {
        if (!Owner) return;
        bool characters = Active(Owner.m_selectCharacterPanel);
        bool worlds = Active(Owner.m_worldListPanel);
        bool saves = Owner.m_manageSavesMenu && Owner.m_manageSavesMenu.isActiveAndEnabled;
        if (characters)
        {
            if (!characterControls) BuildCharacters();
            RefreshCharacters(saves || Active(Owner.m_removeCharacterDialog));
        }
        else HideCharacters();

        if (worlds)
        {
            if (!worldView) BuildWorlds();
            if (worldView)
            {
                ExpandWorldBox();
                bool modal = saves || Active(Owner.m_createWorldPanel) || Active(Owner.m_removeWorldDialog)
                    || Owner.m_serverOptions && Owner.m_serverOptions.isActiveAndEnabled;
                RefreshWorlds(modal);
            }
        }
        else
        {
            worldFocused = false;
            RestoreWorldBox();
        }

        if (Time.unscaledTime < nextDialogScan) return;
        nextDialogScan = Time.unscaledTime + 0.2f;
        SkinDialog(Owner.m_newCharacterPanel);
        SkinDialog(Owner.m_createWorldPanel);
        SkinDialog(Owner.m_removeCharacterDialog);
        SkinDialog(Owner.m_removeWorldDialog);
        if (Owner.m_serverOptions) SkinDialog(Owner.m_serverOptions.gameObject);
    }

    private void BuildWorlds()
    {
        var nativePanel = (RectTransform)Owner.m_worldListPanel.transform;
        worldScroll = Owner.m_worldListRoot.GetComponentInParent<ScrollRect>(true);
        if (!worldScroll) return;
        var nativeTitle = nativePanel.Find("topic")?.GetComponent<TMP_Text>();
        var font = nativeTitle ? nativeTitle.font : Owner.m_worldStart.GetComponentInChildren<TMP_Text>(true).font;
        worldBox = (RectTransform)nativePanel.parent;
        worldBoxOriginal = new MenuRect(worldBox);
        worldChrome = worldBox.Find("bkg")?.GetComponent<Image>();
        if (worldChrome)
        {
            worldChromeEnabled = worldChrome.enabled;
            worldChromeRaycast = worldChrome.raycastTarget;
        }
        foreach (string name in new[] { "Host", "Join" })
        {
            if (worldBox.Find(name)?.GetComponent<Button>() is not Button tab) continue;
            if (tab.targetGraphic is Image face) ButtonPalette(tab, face, false, style, tabFace: true);
            QuietNativeTint(tab, style);
            Format(tab.GetComponentInChildren<TMP_Text>(true), ItemUi.Ink, 19, TextAlignmentOptions.Center);
            var group = tab.gameObject.AddComponent<CanvasGroup>();
            worldTabs.Add(group);
            style.Remember(() => { if (group) UnityEngine.Object.Destroy(group); });
        }
        worldPanelOriginal = new MenuRect(nativePanel);
        style.Remember(worldPanelOriginal.Restore);
        style.Hide(nativeTitle);
        Owner.m_worldListElementStep = WorldStep;
        worldView = Card(nativePanel, "NewUI_WorldSelection", Surface).gameObject.AddComponent<CanvasGroup>();
        ItemUi.Stretch((RectTransform)worldView.transform, new Vector2(0, 0), new Vector2(0, 58));
        worldView.transform.SetAsFirstSibling();
        var frame = (RectTransform)worldView.transform;
        Heading(frame, font, nativeTitle ? nativeTitle.text : Local("$menu_selectworld"), 66);
        Divider(frame, 126);

        var catalog = Card(frame, "WorldCatalog", Inset);
        ItemUi.Stretch(catalog, new Vector2(20, 132), new Vector2(-315, -144));
        var details = Card(frame, "WorldDetails", Inset);
        details.anchorMin = Vector2.right;
        details.anchorMax = Vector2.one;
        details.offsetMin = new Vector2(-301, 76);
        details.offsetMax = new Vector2(-20, -144);
        worldTitle = Label(details, "SelectedWorld", font, "", 27, ItemUi.Ink);
        Format(worldTitle, ItemUi.Ink, 27, TextAlignmentOptions.MidlineLeft);
        CraftingMenu.Put(worldTitle.rectTransform, 14, 8, 14, 44);
        var heading = Label(details, "Hosting", font,
            MenuStyle.Translate("Server", "Сервер"), 20, Gold);
        CraftingMenu.Put(heading.rectTransform, 14, 118, 14, 30);

        var scroll = Move((RectTransform)worldScroll.transform, catalog);
        ItemUi.Stretch(scroll, new Vector2(7, 7), new Vector2(-18, -7));
        if (scroll.TryGetComponent<Image>(out var scrollBackground)) FlatImage(scrollBackground, Color.clear, style);
        style.Remember(new MenuRect(Owner.m_worldListRoot).Restore);
        if (worldScroll.verticalScrollbar is { } scrollbar && scrollbar)
        {
            var bar = Move((RectTransform)scrollbar.transform, catalog);
            bar.anchorMin = Vector2.right;
            bar.anchorMax = Vector2.one;
            bar.offsetMin = new Vector2(-13, 8);
            bar.offsetMax = new Vector2(-5, -8);
            style.Control(scrollbar);
        }

        noWorlds = Label(catalog, "EmptyWorlds", font,
            MenuStyle.Translate("No worlds yet", "Миров пока нет"), 22, ItemUi.Muted);
        CraftingMenu.Put(noWorlds.rectTransform, 18, 18, 18, 40);
        PlaceButton(Owner.m_serverOptionsButton, details, 14, 58, 14, 43);
        PlaceOption(Owner.m_openServerToggle, details, 152);
        PlaceOption(Owner.m_publicServerToggle, details, 195);
        PlaceOption(Owner.m_crossplayServerToggle, details, 238);
        PlaceOption(Owner.m_samePlatformOnlyToggleWorldPanel, details, 238);
        var password = (RectTransform)Owner.m_serverPassword.transform;
        var passwordLabel = nativePanel.Find("Text")?.GetComponent<TMP_Text>();
        if (passwordLabel)
        {
            CraftingMenu.Put(Move(passwordLabel.rectTransform, details), 14, 285, 14, 24);
            Format(passwordLabel, ItemUi.Muted, 16, TextAlignmentOptions.MidlineLeft);
        }
        CraftingMenu.Put(Move(password, details), 14, 312, 14, 39);
        if (password.TryGetComponent<Image>(out var input)) style.Sprite(input, "slot", Color.white);
        if (Owner.m_passwordError)
        {
            var error = Owner.m_passwordError;
            CraftingMenu.Put(Move(error.rectTransform, details), 14, 356, 14, 40);
            style.Text(error, new Color32(255, 163, 138, 255), 16);
        }

        if (Owner.m_worldSourceInfoPanel && Owner.m_worldSourceInfo)
        {
            var note = Move((RectTransform)Owner.m_worldSourceInfoPanel.transform, details);
            PlaceBottom(note, 14, 8, 14, 111);
            style.Hide(note.GetComponent<Image>());
            style.Hide(note.Find("topic")?.GetComponent<TMP_Text>());
            ItemUi.Stretch(Move(Owner.m_worldSourceInfo.rectTransform, note), Vector2.zero, Vector2.zero);
            WrapNote(Owner.m_worldSourceInfo, 16);
        }

        PlaceButton(FindButton(nativePanel, "OnWorldNew"), frame, 20, 76, 630, 44, bottom: true);
        PlaceButton(FindButton(nativePanel, "OnManageSaves"), frame, 222, 76, 315, 44, bottom: true);
        PlaceButton(FindButton(nativePanel, "OnStartGameBack"), frame, 20, 20, 630, 44, bottom: true);
        PlaceButton(Owner.m_worldRemove, frame, 222, 20, 315, 44, bottom: true, danger: true);
        PlaceButton(Owner.m_worldStart, frame, 539, 20, 20, 44, bottom: true, primary: true);
    }

    private void RefreshWorlds(bool modal)
    {
        // Valheim pools the native rows. Keep their callbacks, tooltips and selection state.
        int count = 0;
        string selectedName = "";
        foreach (RectTransform row in Owner.m_worldListRoot)
        {
            if (!row.gameObject.activeSelf || !row.TryGetComponent<Button>(out var button)) continue;
            if (!worldRows.TryGetValue(row, out var item)) item = StyleWorldRow(row, button);
            count++;
            if (item.Selected.activeSelf) selectedName = item.Name.text;
        }
        if (worldRows.Count > count)
        {
            foreach (var row in worldRows.Keys)
                if (!row) removedWorldRows.Add(row);
            foreach (var row in removedWorldRows)
            {
                worldRows[row].Style.Dispose();
                worldRows.Remove(row);
            }
            removedWorldRows.Clear();
        }
        if (worldTitle.text != selectedName) worldTitle.text = selectedName;
        noWorlds.gameObject.SetActive(count == 0);
        Block(worldView, modal);
        if (worldTabsBlocked != modal)
        {
            worldTabsBlocked = modal;
            foreach (var group in worldTabs)
                if (group) Block(group, modal);
        }
        if (modal) worldFocused = false;
        else if (!worldFocused)
        {
            worldFocused = true;
            FocusOnOpen(Owner.m_worldStart, worldBox);
        }
    }

    private (MenuStyle Style, GameObject Selected, TMP_Text Name) StyleWorldRow(RectTransform row, Button button)
    {
        var rowStyle = new MenuStyle(art);
        var selected = (RectTransform)row.Find("selected");
        var item = (rowStyle, selected.gameObject, row.Find("name").GetComponent<TMP_Text>());
        worldRows.Add(row, item);
        rowStyle.Remember(new MenuRect(row).Restore);
        var y = row.anchoredPosition.y;
        row.anchorMin = Vector2.up;
        row.anchorMax = Vector2.one;
        row.pivot = Vector2.up;
        row.anchoredPosition = new Vector2(0, y);
        row.sizeDelta = new Vector2(0, WorldStep - 6);
        if (button.targetGraphic is Image background) ButtonPalette(button, background, false, rowStyle);
        QuietNativeTint(button, rowStyle);

        rowStyle.Remember(new MenuRect(selected).Restore);
        ItemUi.Stretch(selected, Vector2.zero, Vector2.zero);
        var selectedImage = selected.GetComponent<Image>();
        FlatImage(selectedImage, SelectionWash, rowStyle);
        var mark = SelectionMark(selected);
        rowStyle.Remember(() => ItemUi.Destroy(mark));

        StyleCell("name", 18, 5, 37, 29, 24, ItemUi.Ink);
        StyleCell("seed", 18, 34, 340, 23, 16, ItemUi.Muted);
        StyleCell("modifiers", 174, 34, 38, 23, 16, ItemUi.Muted);
        foreach (string source in new[] { "source_cloud", "source_local", "source_legacy" })
        {
            if (row.Find(source) is not RectTransform icon) continue;
            rowStyle.Remember(new MenuRect(icon).Restore);
            icon.anchorMin = icon.anchorMax = icon.pivot = Vector2.one;
            icon.anchoredPosition = new Vector2(-12, -9);
            icon.sizeDelta = new Vector2(20, 20);
        }

        return item;

        void StyleCell(string name, float left, float top, float right, float height, float size, Color ink)
        {
            var label = row.Find(name)?.GetComponent<TMP_Text>();
            if (!label) return;
            rowStyle.Remember(new MenuRect(label.rectTransform).Restore);
            CraftingMenu.Put(label.rectTransform, left, top, right, height);
            Format(label, ink, size, TextAlignmentOptions.MidlineLeft, rowStyle);
        }
    }

    private void ExpandWorldBox()
    {
        if (!worldExpanded)
        {
            worldExpanded = true;
            // The new backing extends under the tabs in the shared Start Game panel.
            Owner.m_worldListPanel.transform.SetAsFirstSibling();
            if (worldChrome)
            {
                worldChrome.enabled = false;
                worldChrome.raycastTarget = false;
            }
        }

        var parent = (RectTransform)worldBox.parent;
        float scale = Mathf.Min(1, parent.rect.width / 1520, parent.rect.height / 850);
        LeftCard(worldBox, 72, 840, 744, scale);
        ItemUi.Stretch((RectTransform)Owner.m_worldListPanel.transform, Vector2.zero, new Vector2(0, -58));
    }

    private void RestoreWorldBox()
    {
        if (!worldExpanded) return;
        worldExpanded = false;
        worldBoxOriginal.Restore();
        worldPanelOriginal.Restore();
        if (worldChrome)
        {
            worldChrome.enabled = worldChromeEnabled;
            worldChrome.raycastTarget = worldChromeRaycast;
        }
        foreach (var group in worldTabs)
            if (group) Block(group, false);
        worldTabsBlocked = false;
    }

    private void PlaceOption(Toggle control, RectTransform parent, float top)
    {
        if (!control || !control.transform.IsChildOf(Owner.m_worldListPanel.transform)) return;
        CraftingMenu.Put(Move((RectTransform)control.transform, parent), 18, top, 12, 35);
        if (control.targetGraphic is Image face) FlatImage(face, Hover, style);
        QuietNativeTint(control, style);
        var label = control.transform.Find("Label")?.GetComponent<TMP_Text>();
        if (!label) return;
        ItemUi.Stretch(Move(label.rectTransform, (RectTransform)control.transform), new Vector2(36, 0), new Vector2(0, 0));
        Format(label, ItemUi.Ink, 19, TextAlignmentOptions.MidlineLeft);
    }

    private void PlaceButton(Button button, RectTransform parent, float left, float y, float right, float height,
        bool bottom = false, bool primary = false, bool danger = false)
    {
        if (!button) return;
        var rect = Move((RectTransform)button.transform, parent);
        if (bottom) PlaceBottom(rect, left, y, right, height);
        else CraftingMenu.Put(rect, left, y, right, height);

        if (button.targetGraphic is Image image) ButtonPalette(button, image, primary, style);
        QuietNativeTint(button, style);
        var label = button.GetComponentInChildren<TMP_Text>(true);
        if (!label) return;
        var labelRect = Move(label.rectTransform, rect);
        ItemUi.Stretch(labelRect, new Vector2(7, 0), new Vector2(-7, 0));
        Format(label, primary ? OnGold : danger ? new Color32(255, 181, 154, 255) : ItemUi.Ink,
            primary ? 25 : 19, TextAlignmentOptions.Center);
    }

    private static void PlaceBottom(RectTransform rect, float left, float bottom, float right, float height)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.right;
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, bottom + height);
    }

    private static void ButtonPalette(Button button, Image background, bool primary, MenuStyle restore, bool tabFace = false)
    {
        var originalTransition = button.transition;
        var originalColors = button.colors;
        restore?.Remember(() =>
        {
            if (!button) return;
            button.colors = originalColors;
            button.transition = originalTransition;
        });
        button.transition = Selectable.Transition.ColorTint;
        FlatImage(background, Color.white, restore);
        button.colors = new ColorBlock
        {
            normalColor = primary ? Gold : Row,
            highlightedColor = primary ? new Color32(244, 211, 151, 255) : Hover,
            selectedColor = primary ? new Color32(255, 226, 156, 255) : Focus,
            pressedColor = primary ? new Color32(198, 155, 86, 255) : Selected,
            disabledColor = tabFace ? Selected : new Color32(115, 119, 108, 255),
            colorMultiplier = 1,
            fadeDuration = 0.10f
        };
    }

    private static void FlatImage(Image image, Color tint, MenuStyle restore)
    {
        if (!image) return;
        var sprite = image.sprite;
        var active = image.overrideSprite;
        var color = image.color;
        var type = image.type;
        restore?.Remember(() =>
        {
            if (!image) return;
            image.sprite = sprite;
            image.overrideSprite = active == sprite ? null : active;
            image.color = color;
            image.type = type;
        });
        restore?.Claim(image);
        image.overrideSprite = null;
        image.sprite = null;
        image.color = tint;
        image.type = Image.Type.Simple;
    }

    private static void QuietNativeTint(Selectable control, MenuStyle restore)
    {
        Disable(control.GetComponent<ButtonTextColor>());
        Disable(control.GetComponent<ButtonImageColor>());

        void Disable(Behaviour component)
        {
            if (!component || !component.enabled) return;
            restore.Remember(() => { if (component) component.enabled = true; });
            component.enabled = false;
        }
    }

    private static TextMeshProUGUI Label(Transform parent, string name, TMP_FontAsset font, string title,
        float size, Color ink)
    {
        var label = MenuStyle.Label(parent, name, font, title, size, ink);
        label.overflowMode = TextOverflowModes.Truncate;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        return label;
    }

    private void WrapNote(TMP_Text note, float size)
    {
        Format(note, ItemUi.Muted, size, TextAlignmentOptions.TopLeft);
        note.textWrappingMode = TextWrappingModes.Normal;
    }

    private void Format(TMP_Text label, Color ink, float size, TextAlignmentOptions alignment, MenuStyle owner = null)
    {
        owner ??= style;
        owner.Text(label, ink, size);
        var previousAlignment = label.alignment;
        var previousOverflow = label.overflowMode;
        var previousWrap = label.textWrappingMode;
        var auto = label.enableAutoSizing;
        var min = label.fontSizeMin;
        var max = label.fontSizeMax;
        owner.Remember(() =>
        {
            if (!label) return;
            label.alignment = previousAlignment;
            label.overflowMode = previousOverflow;
            label.textWrappingMode = previousWrap;
            label.enableAutoSizing = auto;
            label.fontSizeMin = min;
            label.fontSizeMax = max;
        });
        label.alignment = alignment;
        label.overflowMode = TextOverflowModes.Truncate;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.fontSizeMin = size * 0.78f;
        label.fontSizeMax = size;
        label.enableAutoSizing = true;
    }

    private RectTransform Move(RectTransform rect, RectTransform parent)
    {
        style.Remember(new MenuRect(rect).Restore);
        rect.SetParent(parent, false);
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;
        return rect;
    }

    private RectTransform Card(Transform parent, string name, Color tint, bool raycast = false)
    {
        var image = ItemUi.Image(parent, name);
        image.color = tint;
        image.raycastTarget = raycast;
        return image.rectTransform;
    }

    private static void Heading(Transform parent, TMP_FontAsset font, string title, float top)
    {
        var text = Label(parent, "ScreenTitle", font, title, 39, ItemUi.Ink);
        CraftingMenu.Put(text.rectTransform, 20, top, 20, 54);
    }

    private static Image SelectionMark(RectTransform parent)
    {
        var strip = ItemUi.Image(parent, "SelectionMark");
        strip.color = Gold;
        strip.rectTransform.anchorMin = Vector2.zero;
        strip.rectTransform.anchorMax = Vector2.up;
        strip.rectTransform.offsetMin = new Vector2(4, 6);
        strip.rectTransform.offsetMax = new Vector2(8, -6);
        return strip;
    }

    private static void Divider(Transform parent, float top)
    {
        var line = ItemUi.Image(parent, "Divider");
        line.color = Gold;
        CraftingMenu.Put(line.rectTransform, 20, top, 20, 1);
    }

    private static void LeftCard(RectTransform rect, float left, float width, float height, float scale)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0, 0.5f);
        rect.pivot = new Vector2(0, 0.5f);
        rect.sizeDelta = new Vector2(width, height);
        rect.anchoredPosition = new Vector2(left * scale, 0);
        rect.localScale = Vector3.one * scale;
    }

    private void SkinDialog(GameObject dialog)
    {
        if (Active(dialog)) style.Scan(dialog.transform);
    }

    private static void Block(CanvasGroup group, bool modal)
    {
        group.interactable = group.blocksRaycasts = !modal;
    }

    private static void FocusOnOpen(Button target, Transform panel)
    {
        var selected = EventSystem.current?.currentSelectedGameObject;
        if (target && target.gameObject.activeInHierarchy && target.IsInteractable() &&
            (!selected || !selected.activeInHierarchy || !selected.transform.IsChildOf(panel))) target.Select();
    }

    private static bool Active(GameObject target) => target && target.activeInHierarchy;
    private static string Local(string key) => Localization.instance?.Localize(key) ?? key;

    private static Button FindButton(Transform root, string method)
    {
        foreach (var button in root.GetComponentsInChildren<Button>(true))
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                if (button.onClick.GetPersistentMethodName(i) == method) return button;
        return null;
    }

    public void Dispose()
    {
        if (Owner) Owner.m_worldListElementStep = originalWorldStep;
        RestoreWorldBox();
        foreach (var row in worldRows.Values) row.Style.Dispose();
        HideCharacters();
        style.Dispose();
        ItemUi.Destroy(mainMenuBanner);
        ItemUi.Destroy(characterShade);
        ItemUi.Destroy(characterControls);
        ItemUi.Destroy(characterDetails?.Root);
        ItemUi.Destroy(worldView);
        if (Owner && worldBox && Active(Owner.m_worldListPanel)) updateWorldList(Owner, false);
    }
}
