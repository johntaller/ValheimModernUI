using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BepInEx.Configuration;
using BepInEx.Logging;
using GUIFramework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Valheim.SettingsGui;

namespace ValheimNewUI;

internal sealed class ModernSettingsPage : MonoBehaviour, ISettingsTab
{
    private const string Title = "Modern UI";
    private const string Gameplay = "Gameplay";
    private const string Updates = "Updates";
    private const string Theme = ThemeConfig.Section;

    private sealed class Field
    {
        internal ConfigEntryBase Entry;
        internal Selectable Control;
        internal string Label, Displayed;
        internal Action<bool> ToggleChanged;
        internal Action<string> ColorPreview;

        internal string Text => Control is Toggle toggle ? toggle.isOn.ToString() : ((GuiInputField)Control).text;

        internal void Refresh()
        {
            if (Text != Displayed || Control is GuiInputField input && input.isFocused) return;
            var value = Entry.BoxedValue;
            string formatted = Format(value);
            if (formatted == Displayed) return;
            Displayed = formatted;
            Show(value);
        }

        private static string Format(object value) => value is float number ? number.ToString("R", CultureInfo.InvariantCulture)
            : Convert.ToString(value, CultureInfo.InvariantCulture);

        internal void Reset() => Show(Entry.DefaultValue);

        private void Show(object value)
        {
            if (Control is Toggle toggle)
            {
                toggle.SetIsOnWithoutNotify((bool)value);
                ToggleChanged?.Invoke(toggle.isOn);
                return;
            }
            string text = Format(value);
            ((GuiInputField)Control).SetTextWithoutNotify(text);
            ColorPreview?.Invoke(text);
        }
    }

    private readonly List<Field> fields = new();
    private ConfigFile config;
    private ManualLogSource log;
    private Func<bool> reload;
    private TabHandler handler;
    private TabHandler.Tab tab;
    private RectTransform content, viewport, scrollRoot;
    private ScrollRectEnsureVisible ensureVisible;
    private TextMeshProUGUI error;
    private GameObject focus;
    private TMP_FontAsset font;
    private Artwork art;

    internal static void AddTab(TabHandler handler, ConfigFile config, Artwork art, ManualLogSource log, Func<bool> reload)
    {
        if (!handler || Find(handler)) return;
        var template = handler.m_tabs.FindLast(t => t.m_button && t.m_button.gameObject.activeSelf && t.m_page);
        if (template == null) return;

        var page = ItemUi.Rect(template.m_page.parent, "NewUI_ModernUI");
        page.gameObject.SetActive(false);
        new MenuRect(template.m_page).ApplyTo(page);
        Button button = null;
        try
        {
            button = Instantiate(template.m_button, template.m_button.transform.parent, false);
            button.name = "NewUI_ModernTab";
            button.onClick = new Button.ButtonClickedEvent();
            button.interactable = true;
            var selected = button.transform.Find("Selected");
            var selectedLabel = selected ? selected.GetComponentInChildren<TMP_Text>(true) : null;
            if (selected) selected.gameObject.SetActive(false);
            var caption = button.GetComponentInChildren<TMP_Text>();
            foreach (var label in button.GetComponentsInChildren<TMP_Text>(true))
            {
                if (label == caption || label == selectedLabel) label.text = Title;
                else label.gameObject.SetActive(false);
            }

            var modern = page.gameObject.AddComponent<ModernSettingsPage>();
            modern.config = config;
            modern.art = art;
            modern.log = log;
            modern.reload = reload;
            modern.handler = handler;
            modern.tab = new TabHandler.Tab { m_button = button, m_page = page };
            modern.font = SettingsMenu.FindSans(template.m_page) ?? button.GetComponentInChildren<TMP_Text>(true)?.font;
            modern.Build(page);
            handler.m_tabs.Add(modern.tab);
        }
        catch (Exception ex)
        {
            if (button) ItemUi.Destroy(button.transform);
            ItemUi.Destroy(page);
            log.LogError($"Could not add Modern UI settings: {ex}");
        }
    }

    internal static ModernSettingsPage Find(TabHandler handler)
    {
        if (handler)
            foreach (var tab in handler.m_tabs)
                if (tab.m_page && tab.m_page.TryGetComponent<ModernSettingsPage>(out var page)) return page;
        return null;
    }

    private void Build(RectTransform page)
    {
        scrollRoot = ItemUi.Rect(page, "Scroll");
        ItemUi.Stretch(scrollRoot, Vector2.zero, Vector2.zero);
        viewport = ItemUi.Image(scrollRoot, "Viewport").rectTransform;
        ItemUi.Stretch(viewport, Vector2.zero, new Vector2(-14, 0));
        viewport.gameObject.AddComponent<RectMask2D>();
        var hit = viewport.GetComponent<Image>();
        hit.color = Color.clear;
        hit.raycastTarget = true;
        content = ItemUi.Rect(viewport, "Rows");
        CraftingMenu.Put(content, 0, 0, 0, 0);
        var list = content.gameObject.AddComponent<VerticalLayoutGroup>();
        list.childControlWidth = list.childControlHeight = true;
        list.childForceExpandWidth = true;
        list.childForceExpandHeight = false;
        list.padding = new RectOffset(6, 6, 0, 8);
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = scrollRoot.gameObject.AddComponent<WheelScrollRect>();
        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40;
        var bar = HudStyle.Scrollbar(scrollRoot, art, "Scrollbar");
        var barRect = (RectTransform)bar.transform;
        barRect.anchorMin = Vector2.right;
        barRect.anchorMax = Vector2.one;
        barRect.offsetMin = new Vector2(-7, 4);
        barRect.offsetMax = new Vector2(0, -4);
        scroll.verticalScrollbar = bar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        ensureVisible = scrollRoot.gameObject.AddComponent<ScrollRectEnsureVisible>();

        var status = ItemUi.Image(page, "Error", art["slot"]);
        ItemUi.Stretch(status.rectTransform, new Vector2(6, 0), new Vector2(-6, 0));
        status.rectTransform.anchorMax = Vector2.right;
        status.rectTransform.offsetMax = new Vector2(-6, 32);
        error = MenuStyle.Label(status.transform, "Message", font, "", 15, new Color32(255, 184, 145, 255));
        ItemUi.Stretch(error.rectTransform, new Vector2(10, 0), new Vector2(-10, 0));
        status.gameObject.SetActive(false);

        Header("Theme", "Тема");
        Add<bool>(Theme, "Enabled", "Enable Modern UI", "Включить Modern UI");
        Add<float>(Theme, "CompassHighlightDistance", "Compass highlight distance (m)", "Подсветка меток компаса (м)");
        Add<float>(Theme, "CompassMarkerDistance", "Compass marker distance (m)", "Дальность меток компаса (м)");
        Add<float>(Theme, "PlayerDetectionDistance", "Player detection distance (m)", "Дальность обнаружения игроков (м)");
        Add<float>(Theme, "CookingTimerDistance", "Cooking and furnace dials (0–100 m, 0 = off)", "Таймеры готовки и печей (0–100 м, 0 = выкл.)");
        Add<float>(Theme, "LowHealthAlarm", "Low-health alarm threshold (0–1)", "Порог сигнала о низком здоровье (0–1)");
        Add<float>(Theme, "LowHealthVolume", "Low-health alarm volume (0–1)", "Громкость сигнала (0–1)");
        Add<string>(Theme, "Background", "HUD background color", "Цвет фона интерфейса");
        Add<string>(Theme, "Health", "Health color", "Цвет здоровья");
        Add<string>(Theme, "Stamina", "Stamina color", "Цвет выносливости");
        Add<string>(Theme, "Text", "HUD text color", "Цвет текста интерфейса");

        Header("Gameplay", "Игровой процесс");
        Add<bool>(Gameplay, "MagicBarrier", "Staff of Protection barrier effect", "Новый эффект барьера посоха защиты");
        Add<bool>(Gameplay, "PortalTransition", "Portal light tunnel", "Световой тоннель в портале");
        Add<bool>(Gameplay, "FastPortals", "Faster portals (solo)", "Ускорить телепортацию (одиночная игра)");
        var fast = Add<bool>(Gameplay, "FastDeath", "Fast respawn (Experimental)", "Быстрое возрождение (Экспериментально)");
        if (fast != null)
        {
            var minimum = Add<bool>(Gameplay, "HoldDeathPhoto", "Minimum respawn time (Experimental)",
                "Минимальное время возрождения (Экспериментально)", 24);
            if (minimum != null)
            {
                var row = minimum.Control.transform.parent.gameObject;
                fast.ToggleChanged += row.SetActive;
                row.SetActive(((Toggle)fast.Control).isOn);
            }
        }

        Header("Updates", "Обновления");
        Add<bool>(Updates, "CheckForUpdates", "Check for updates at startup", "Проверять обновления при запуске");
        Add<string>(Updates, "SkippedVersion", "Skipped version", "Пропущенная версия");

        var reset = MenuStyle.Button(content, art, font, MenuStyle.Translate("Reset settings", "Сбросить настройки"),
            ResetSettings, out _);
        MenuStyle.StyleButton(reset, art);
        reset.gameObject.AddComponent<LayoutElement>().preferredHeight = 32;
    }

    private void ResetSettings()
    {
        // Stage defaults like ordinary edits so Cancel still discards them.
        foreach (var field in fields) field.Reset();
        HideError();
    }

    private void Header(string english, string russian)
    {
        var label = MenuStyle.Label(content, "Section", HudStyle.BrandFont(font), MenuStyle.Translate(english, russian),
            19, ItemUi.Accent);
        label.gameObject.AddComponent<LayoutElement>().preferredHeight = 32;
        label.margin = new Vector4(10, 0, 0, 0);
    }

    private Field Add<T>(string section, string key, string english, string russian, float indent = 0)
    {
        if (!config.TryGetEntry<T>(section, key, out var entry)) return null;
        var row = ItemUi.Rect(content, "Row");
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 36;
        var label = MenuStyle.Label(row, "Label", font, MenuStyle.Translate(english, russian), 15, ItemUi.Ink);
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.enableAutoSizing = true;
        label.fontSizeMin = 12;
        label.fontSizeMax = 15;
        ItemUi.Stretch(label.rectTransform, new Vector2(10 + indent, 0), new Vector2(typeof(T) == typeof(bool) ? -84 : -178, 0));
        var divider = ItemUi.Image(row, "Divider");
        divider.color = new Color32(74, 90, 87, 100);
        var line = divider.rectTransform;
        line.anchorMin = Vector2.zero;
        line.anchorMax = Vector2.right;
        line.offsetMin = new Vector2(10, 0);
        line.offsetMax = new Vector2(-10, 1);

        var plate = ItemUi.Image(row, "Modern" + key, art["slot"]);
        plate.raycastTarget = true;
        var rect = plate.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 0.5f);
        rect.anchoredPosition = new Vector2(-10, 0);
        rect.sizeDelta = typeof(T) == typeof(bool)
            ? new Vector2(UIKitToggleButton.Width, UIKitToggleButton.Height) : new Vector2(152, 28);
        var field = new Field { Entry = entry, Label = label.text };
        if (typeof(T) == typeof(bool))
        {
            var toggle = plate.gameObject.AddComponent<Toggle>();
            plate.enabled = false;
            UIKitToggleButton.Attach(toggle, art);
            toggle.onValueChanged.AddListener(on => field.ToggleChanged?.Invoke(on));
            toggle.onValueChanged.AddListener(_ => HideError());
            field.Control = toggle;
        }
        else
        {
            var input = plate.gameObject.AddComponent<GuiInputField>();
            input.VirtualKeyboardTitle = label.text;
            input.lineType = TMP_InputField.LineType.SingleLine;
            bool color = typeof(T) == typeof(string) && section == Theme;
            var textArea = ItemUi.Rect(rect, "TextArea");
            ItemUi.Stretch(textArea, new Vector2(9, 0), new Vector2(color ? -35 : -9, 0));
            textArea.gameObject.AddComponent<RectMask2D>();
            var text = MenuStyle.Label(textArea, "Value", font, "", 16, ItemUi.Ink);
            text.richText = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            ItemUi.Stretch(text.rectTransform, Vector2.zero, Vector2.zero);
            input.textViewport = textArea;
            input.textComponent = text;
            input.onValueChanged.AddListener(_ => HideError());
            if (color)
            {
                var preview = ItemUi.Image(rect, "ColorPreview");
                var previewRect = preview.rectTransform;
                previewRect.anchorMin = previewRect.anchorMax = previewRect.pivot = new Vector2(1, 0.5f);
                previewRect.anchoredPosition = new Vector2(-8, 0);
                previewRect.sizeDelta = new Vector2(18, 18);
                void Show(string value)
                {
                    preview.enabled = ThemeConfig.TryParseTint(value.Trim(), out var tint);
                    preview.color = tint;
                }
                field.ColorPreview = Show;
                input.onValueChanged.AddListener(Show);
                Show(input.text);
            }
            else if (section == Updates)
            {
                var placeholder = MenuStyle.Label(textArea, "Placeholder", font, MenuStyle.Translate("None", "Нет"),
                    16, ItemUi.Muted);
                ItemUi.Stretch(placeholder.rectTransform, Vector2.zero, Vector2.zero);
                input.placeholder = placeholder;
            }
            field.Control = input;
        }
        field.Control.targetGraphic = plate;
        field.Control.colors = MenuStyle.Palette;
        field.Displayed = field.Text;
        field.Refresh();
        fields.Add(field);
        return field;
    }

    public event Action<string, int> SharedSettingChanged { add { } remove { } }
    public void Initialize() { }
    public void OnTabOpen(Button back, Button ok)
    {
        if (ZInput.IsExclusiveGamepadActive() && fields.Count > 0) fields[0].Control.Select();
    }
    public void OnOkAsync(OkActionCompletedHandler completed) => completed();

    private void LateUpdate()
    {
        foreach (var field in fields) field.Refresh();
        var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
        if (selected == focus) return;
        focus = selected;
        if (!selected || !selected.transform.IsChildOf(content)) return;
        var target = (RectTransform)selected.transform;
        var center = viewport.InverseTransformPoint(target.TransformPoint(target.rect.center));
        if (!viewport.rect.Contains(center, true)) ensureVisible.CenterOnItem(target);
    }

    private void HideError()
    {
        if (!error.transform.parent.gameObject.activeSelf) return;
        error.transform.parent.gameObject.SetActive(false);
        scrollRoot.offsetMin = Vector2.zero;
    }

    private bool ShowError(string message, Selectable select = null)
    {
        handler.SetActiveTab(handler.m_tabs.IndexOf(tab));
        error.text = message;
        error.transform.parent.gameObject.SetActive(true);
        scrollRoot.offsetMin = new Vector2(0, 36);
        if (select) select.Select();
        return false;
    }

    internal bool TrySave()
    {
        var edits = new List<(ConfigEntryBase Entry, object Value, object Previous)>();
        foreach (var field in fields)
        {
            if (field.Text == field.Displayed) continue;
            var entry = field.Entry;
            string raw = field.Text.Trim();
            object value;
            if (field.Control is Toggle toggle) value = toggle.isOn;
            else if (entry.SettingType == typeof(float))
            {
                if (!float.TryParse(raw.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float numeric)
                    || float.IsNaN(numeric) || !entry.Description.AcceptableValues.IsValid(numeric))
                    return ShowError(field.Label + " · " + MenuStyle.Translate("Enter a number in range", "Введите число в допустимом диапазоне"), field.Control);
                value = numeric;
            }
            else
            {
                if (entry.Definition.Section == Theme && !ThemeConfig.TryParseTint(raw, out _))
                    return ShowError(field.Label + " · #RRGGBB / #RRGGBBAA", field.Control);
                value = raw;
            }
            edits.Add((entry, value, null));
        }
        if (edits.Count == 0) return true;

        string failed = MenuStyle.Translate("Could not save Modern UI settings", "Не удалось сохранить настройки Modern UI");
        if (File.Exists(config.ConfigFilePath) && !reload()) return ShowError(failed);
        bool autosave = config.SaveOnConfigSet;
        config.SaveOnConfigSet = false;
        try
        {
            for (int i = 0; i < edits.Count; i++)
            {
                var (entry, value, _) = edits[i];
                edits[i] = (entry, value, entry.BoxedValue);
                entry.BoxedValue = value;
            }
            config.Save();
            return true;
        }
        catch (Exception ex)
        {
            foreach (var (entry, _, previous) in edits)
                if (previous != null) entry.BoxedValue = previous;
            log.LogWarning($"{failed}: {ex.Message}");
            return ShowError(failed);
        }
        finally
        {
            config.SaveOnConfigSet = autosave;
        }
    }
}
