using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

// Read-only tracker in the HUD; an independently paged copy with unpin controls in inventory/chests.
internal sealed class RecipePinsView : IDisposable
{
    private const float HeaderHeight = 27, LineHeight = 27, Padding = 7;
    private static readonly Color32 Enough = new(166, 225, 175, 255);
    private static readonly Color32 Missing = new(245, 139, 126, 255);
    private readonly RectTransform root;
    private readonly RecipePins pins;
    private readonly Artwork art;
    private readonly InventoryGui gui;
    private readonly CanvasGroup controls;
    private readonly TextMeshProUGUI title, pageNumber;
    private readonly List<TextMeshProUGUI> shortages = new();
    private readonly RectTransform hudShadow;
    private float hudHeight;
    private int rowsPerColumn;
    private readonly Button modeButton;
    private readonly TextMeshProUGUI modeLabel;
    private readonly Button previous, next;
    private readonly Row[] visibleRows;
    private readonly List<Line> lines = new();
    private readonly bool interactive;
    private int revision = -1, session = -1, page;
    private float width, titleWidth;
    private bool totals;
    private int columns, pageHeight;
    private readonly List<int> pageStarts = new();
    private int RowControlsWidth => totals ? 2 : 55;

    internal RecipePinsView(Transform parent, string name, RecipePins pins, Artwork art, TMP_FontAsset font,
        InventoryGui gui = null)
    {
        this.pins = pins;
        this.art = art;
        this.gui = gui;
        interactive = gui;
        root = interactive ? ItemUi.Image(parent, name, art["panel"]).rectTransform : ItemUi.Rect(parent, name);
        if (!interactive)
        {
            hudShadow = HudStyle.Shadow(root, art, 0.96f).rectTransform;
            ItemUi.Stretch(hudShadow, new Vector2(-90, -44), new Vector2(90, 44));
        }
        controls = root.gameObject.AddComponent<CanvasGroup>();
        controls.interactable = controls.blocksRaycasts = interactive;
        title = Text(root, "Title", interactive ? font : HudStyle.BrandFont(font), interactive ? 16 : 20);
        pageNumber = Text(root, "PageNumber", font, 12, TextAlignmentOptions.Center);
        if (interactive)
        {
            previous = MakeButton(root, "PreviousPage", "‹", art, font, () => Move(-1));
            next = MakeButton(root, "NextPage", "›", art, font, () => Move(1));
            modeButton = MenuStyle.Button(root, art, font, "", SwitchMode, out modeLabel, 13);
            modeButton.name = "PinListMode";
        }
        visibleRows = new Row[interactive ? 3 : 0];
        for (int i = 0; i < visibleRows.Length; i++) visibleRows[i] = new Row(this, root, art, font);
        root.gameObject.SetActive(false);
    }

    // Matches the rendered hotbar, regardless of the native CanvasScaler and template pivot.
    // The inventory layout reserves the returned height to keep its grid clear of this view.
    internal float Refresh(bool visible, RectTransform first, RectTransform last, RectTransform below, bool blocked = false)
    {
        visible &= pins.Ids.Count > 0 && pins.Plan != null;
        if (root.gameObject.activeSelf != visible) root.gameObject.SetActive(visible);
        if (!visible) return 0;
        if (interactive) controls.interactable = controls.blocksRaycasts = !blocked && RecipePins.CanEdit(gui);
        var parent = (RectTransform)root.parent;
        var left = parent.InverseTransformPoint(first.TransformPoint(new Vector2(first.rect.xMin, 0)));
        var right = parent.InverseTransformPoint(last.TransformPoint(new Vector2(last.rect.xMax, 0)));

        float availableWidth = Mathf.Max(1, right.x - left.x);
        if (!interactive)
        {
            // Reserve the bottom third of the screen for vitals.
            float scale = Mathf.Max(0.01f, parent.TransformVector(Vector3.up).magnitude);
            int rows = Mathf.Max(1, Mathf.FloorToInt((Screen.height * 0.38f / scale - HeaderHeight) / LineHeight));
            if (rowsPerColumn != rows) revision = -1;
            rowsPerColumn = rows;
            availableWidth = Mathf.Min(availableWidth, 285);
        }
        bool resized = !Mathf.Approximately(width, availableWidth);
        if (resized)
        {
            width = availableWidth;
            titleWidth = Mathf.Clamp(width * 0.33f, 88, 174);
        }
        if (session != pins.Session)
        {
            session = pins.Session;
            page = 0;
            totals = false;
            revision = -1;
        }
        if (resized || revision != pins.Revision)
        {
            revision = pins.Revision;
            if (interactive)
            {
                BuildLines();
                page = Mathf.Min(page, PageCount - 1);
                Draw();
            }
            else DrawHud();
        }
        float height = interactive ? HeaderHeight + pageHeight * LineHeight + Padding : hudHeight;
        ItemUi.TopLeft(root, left.x - parent.rect.xMin, -root.anchoredPosition.y, width, height);
        if (below) AlignBelow(below);
        return parent.TransformVector(Vector3.up * (height + Padding)).y;
    }

    internal float AlignBelow(RectTransform below)
    {
        if (!root.gameObject.activeSelf) return 0;
        var parent = (RectTransform)root.parent;
        var bottom = parent.InverseTransformPoint(below.TransformPoint(new Vector2(0, below.rect.yMin)));
        float x = root.anchoredPosition.x;
        if (interactive)
        {
            // Fit the whole row, including controls, to the scaled backpack frame.
            var left = parent.InverseTransformPoint(below.TransformPoint(new Vector2(below.rect.xMin, 0)));
            var right = parent.InverseTransformPoint(below.TransformPoint(new Vector2(below.rect.xMax, 0)));
            x = left.x - parent.rect.xMin;
            root.localScale = Vector3.one * ((right.x - left.x) / width);
        }
        root.anchoredPosition = new Vector2(x, bottom.y - parent.rect.yMax - Padding);
        return parent.TransformVector(Vector3.up * (root.rect.height * root.localScale.y + Padding)).y;
    }

    private int PageCount => pageStarts.Count;

    private void Move(int step)
    {
        if (!controls.interactable || !RecipePins.CanEdit(gui) || PageCount < 2) return;
        page = (page + step + PageCount) % PageCount;
        Draw();
    }

    private void SwitchMode()
    {
        if (!controls.interactable || !RecipePins.CanEdit(gui)) return;
        totals = !totals;
        page = 0;
        BuildLines();
        Draw();
    }

    private void BuildLines()
    {
        lines.Clear();
        pageStarts.Clear();
        pageStarts.Add(0);
        pageHeight = 0;
        columns = Mathf.Clamp(Mathf.FloorToInt((width - Padding * 2 - titleWidth - RowControlsWidth) / 112), 1, 4);
        var plan = pins.Plan;
        bool hasChoices = false;
        for (int i = 0; i < pins.Ids.Count; i++) hasChoices |= pins.HasAlternatives(i);
        if (totals)
        {
            AddLines(-1, hasChoices ? MenuStyle.Translate("Combined plan", "Общий план") : MenuStyle.Translate("All pins", "Все закрепления"),
                null, plan.Ready, plan.Total, MenuStyle.Translate("No materials", "Без ресурсов"));
            return;
        }
        for (int i = 0; i < pins.Ids.Count; i++)
        {
            string name = pins.Title(i);
            var row = plan.Recipes[i];
            string note = row.Ready ? MenuStyle.Translate("No materials", "Без ресурсов") : "—";
            if (pins.HasAlternatives(i) && row.Materials.Length > 0) name += MenuStyle.Translate(" (or)", " (или)");
            AddLines(i, name, pins.Icon(i), row.Ready, row.Materials, note);
        }
    }

    private void AddLines(int pinIndex, string name, Sprite icon, bool ready, PinMaterial[] materials, string note)
    {
        // A pin owns one row, even when its materials need a second line.
        int batch = totals ? columns * visibleRows.Length : Mathf.Max(1, materials.Length);
        for (int start = 0; start < Mathf.Max(1, materials.Length); start += batch)
        {
            int length = Mathf.Min(batch, materials.Length - start);
            int height = Mathf.Max(1, (length + columns - 1) / columns);
            if (pageHeight + height > visibleRows.Length && lines.Count > pageStarts[PageCount - 1])
            {
                pageStarts.Add(lines.Count);
                pageHeight = 0;
            }
            lines.Add(new Line(pinIndex, name, icon, ready, materials, start, length, height, note));
            pageHeight += height;
        }
    }

    private void Draw()
    {
        title.text = totals
            ? MenuStyle.Translate("Materials · Have / Need", "Ресурсы · Есть / Нужно")
            : MenuStyle.Translate($"Pinned · {pins.Ids.Count}", $"Закреплено · {pins.Ids.Count}");
        title.color = ItemUi.Accent;
        modeLabel.text = totals ? MenuStyle.Translate("Pins", "Закрепления") : MenuStyle.Translate("Materials", "Ресурсы");
        ItemUi.TopLeft((RectTransform)modeButton.transform, width - 98, 3, 92, 23);
        CraftingMenu.Put(title.rectTransform, 10, 2, PageCount > 1 ? 198 : 104, 23);
        SetVisible(pageNumber, PageCount > 1);
        if (PageCount > 1)
        {
            pageNumber.text = $"{page + 1}/{PageCount}";
            ItemUi.TopLeft(pageNumber.rectTransform, width - 164, 2, 38, 23);
        }
        if (interactive)
        {
            SetVisible(previous, PageCount > 1);
            SetVisible(next, PageCount > 1);
            ItemUi.TopLeft((RectTransform)previous.transform, width - 190, 3, 23, 21);
            ItemUi.TopLeft((RectTransform)next.transform, width - 126, 3, 23, 21);
        }
        int end = page + 1 < PageCount ? pageStarts[page + 1] : lines.Count;
        pageHeight = 0;
        for (int i = 0; i < visibleRows.Length; i++)
        {
            int index = pageStarts[page] + i;
            if (index >= end) SetVisible(visibleRows[i].Root, false);
            else
            {
                visibleRows[i].Draw(lines[index], pageHeight);
                pageHeight += lines[index].Height;
            }
        }
    }

    private void DrawHud()
    {
        pageNumber.enabled = false;
        int count = 0;
        foreach (var material in pins.Plan.Total)
        {
            if (material.Ready) continue;
            var label = HudRow(count++);
            label.text = Name(pins.Material(material.Name), material.Name) + "  ×" + (material.Need - material.Have);
        }
        title.text = count > 0
            ? MenuStyle.Translate($"Missing · {count}", $"Не хватает · {count}")
            : MenuStyle.Translate($"Pinned · {pins.Ids.Count}", $"Закреплено · {pins.Ids.Count}");
        title.color = ItemUi.Accent;
        ItemUi.TopLeft(title.rectTransform, Padding, 0, width - Padding, HeaderHeight);
        if (count == 0)
            HudRow(count++).text = pins.Plan.Ready
                ? MenuStyle.Translate("Materials ready", "Ресурсы собраны")
                : MenuStyle.Translate("Check the plan in inventory", "Проверьте план в инвентаре");
        for (int i = count; i < shortages.Count; i++) SetVisible(shortages[i], false);
        hudHeight = HeaderHeight + Mathf.Min(count, rowsPerColumn) * LineHeight;
        int columnCount = (count + rowsPerColumn - 1) / rowsPerColumn;
        hudShadow.offsetMax = new Vector2(90 + width * (columnCount - 1), 44);
    }

    private TextMeshProUGUI HudRow(int index)
    {
        if (index == shortages.Count)
        {
            var row = Text(root, "MaterialShortage", pageNumber.font, 18);
            row.enableAutoSizing = true;
            row.fontSizeMin = 12;
            row.fontSizeMax = 18;
            shortages.Add(row);
        }
        var label = shortages[index];
        SetVisible(label, true);
        ItemUi.TopLeft(label.rectTransform, Padding + index / rowsPerColumn * width,
            HeaderHeight + index % rowsPerColumn * LineHeight, width - Padding, LineHeight);
        return label;
    }

    private static void SetVisible(Component component, bool visible)
    {
        if (component.gameObject.activeSelf != visible) component.gameObject.SetActive(visible);
    }

    private static string Name(ItemDrop.ItemData item, string fallback)
    {
        string value = item?.m_shared.m_name ?? fallback;
        return Localization.instance?.Localize(value) ?? value;
    }

    private static TextMeshProUGUI Text(Transform parent, string name, TMP_FontAsset font, float size,
        TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
    {
        var label = MenuStyle.Label(parent, name, font, "", size, ItemUi.Ink, alignment);
        label.richText = false;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Truncate;
        return label;
    }

    private static Button MakeButton(Transform parent, string name, string text, Artwork art, TMP_FontAsset font, Action action)
    {
        var button = MenuStyle.Button(parent, art, font, text, action, out var label, 16);
        button.name = name;
        label.font = font;
        return button;
    }

    public void Dispose() => ItemUi.Destroy(root);

    private readonly struct Line
    {
        internal readonly int PinIndex, Start, Length, Height;
        internal readonly string Name, Note;
        internal readonly Sprite Icon;
        internal readonly bool Ready;
        internal readonly PinMaterial[] Materials;
        internal Line(int pinIndex, string name, Sprite icon, bool ready, PinMaterial[] materials, int start, int length, int height, string note) =>
            (PinIndex, Name, Icon, Ready, Materials, Start, Length, Height, Note) = (pinIndex, name, icon, ready, materials, start, length, height, note);
    }

    private sealed class Row
    {
        internal readonly RectTransform Root;
        private readonly RecipePinsView view;
        private readonly Image icon;
        private readonly TextMeshProUGUI name, note;
        private readonly Button remove, mode;
        private readonly TextMeshProUGUI modeLabel;
        private readonly UITooltip modeTip;
        private readonly Image infinity;
        private readonly List<MaterialCell> materials = new();
        private readonly TMP_FontAsset font;
        private string id;

        internal Row(RecipePinsView view, Transform parent, Artwork art, TMP_FontAsset font)
        {
            this.view = view;
            Root = ItemUi.Image(parent, "RecipePinRow", art["slot"]).rectTransform;
            icon = ItemUi.Image(Root, "RecipeIcon");
            icon.preserveAspect = true;
            name = Text(Root, "RecipeName", font, 14);
            note = Text(Root, "Note", font, 12);
            note.color = ItemUi.Muted;
            if (view.interactive)
            {
                remove = MakeButton(Root, "UnpinRecipe", "×", art, font, Remove);
                mode = MenuStyle.Button(Root, art, font, "", ChangeMode, out modeLabel, 18);
                mode.name = "KeepPinned";
                modeLabel.font = font;
                infinity = ItemUi.Image(mode.transform, "Permanent", art.UiKit("icon-infinity"));
                HudStyle.Center(infinity.rectTransform, 0, 0, 18, 18);
                if (view.gui.m_repairButton && view.gui.m_repairButton.TryGetComponent<UITooltip>(out var nativeTip)
                    && nativeTip.m_tooltipPrefab)
                {
                    var tip = remove.gameObject.AddComponent<UITooltip>();
                    tip.m_tooltipPrefab = nativeTip.m_tooltipPrefab;
                    tip.m_text = MenuStyle.Translate("Unpin", "Открепить");
                    modeTip = mode.gameObject.AddComponent<UITooltip>();
                    modeTip.m_tooltipPrefab = nativeTip.m_tooltipPrefab;
                }
            }
            this.font = font;
        }

        private void Remove()
        {
            if (id != null && view.controls.interactable && RecipePins.CanEdit(view.gui)) view.pins.Remove(id);
        }

        private void ChangeMode()
        {
            if (id != null && view.controls.interactable && RecipePins.CanEdit(view.gui)) view.pins.TogglePermanent(id);
        }

        internal void Draw(Line line, int position)
        {
            SetVisible(Root, true);
            float width = view.width - Padding * 2;
            ItemUi.TopLeft(Root, Padding, HeaderHeight + position * LineHeight, width, line.Height * LineHeight - 2);
            if (line.Icon) ItemUi.TopLeft(icon.rectTransform, 4, 3, 19, 19);
            icon.sprite = line.Icon;
            icon.enabled = line.Icon;
            float left = line.Icon ? 27 : 7;
            ItemUi.TopLeft(name.rectTransform, left, 0, view.titleWidth - left - 3, LineHeight - 2);
            name.text = line.Name;
            name.color = line.Ready ? Enough : Missing;
            id = line.PinIndex >= 0 ? view.pins.Ids[line.PinIndex] : null;
            if (remove)
            {
                SetVisible(remove, id != null);
                SetVisible(mode, id != null);
                ItemUi.TopLeft((RectTransform)remove.transform, width - 24, 2, 22, 21);
                if (id != null)
                {
                    bool permanent = view.pins.IsPermanent(id);
                    modeLabel.text = permanent ? "" : "1";
                    infinity.enabled = permanent;
                    ((Image)mode.targetGraphic).sprite = view.art[permanent ? "selected" : "button"];
                    ItemUi.TopLeft((RectTransform)mode.transform, width - 50, 2, 24, 21);
                    if (modeTip) modeTip.m_text = permanent
                        ? MenuStyle.Translate("Kept permanently. Click to remove as you finish.", "Оставляется постоянно. Нажмите, чтобы убирать по завершении.")
                        : MenuStyle.Translate("Removed as you finish. Click to keep permanently.", "Убирается по завершении. Нажмите, чтобы оставлять постоянно.");
                }
            }
            float area = width - view.titleWidth - view.RowControlsWidth;
            int count = Mathf.Clamp(line.Length, 1, view.columns);
            float cellWidth = area / count;
            while (materials.Count < line.Length) materials.Add(new MaterialCell(Root, font));
            for (int i = 0; i < materials.Count; i++)
            {
                int index = line.Start + i;
                bool show = i < line.Length;
                SetVisible(materials[i].Root, show);
                if (show) materials[i].Draw(view.pins, line.Materials[index], view.titleWidth + i % count * cellWidth, i / count * LineHeight, cellWidth);
            }
            note.enabled = line.Materials.Length == 0;
            if (note.enabled)
            {
                note.text = line.Note;
                ItemUi.TopLeft(note.rectTransform, view.titleWidth, 0, area, LineHeight - 2);
            }
        }
    }

    private sealed class MaterialCell
    {
        internal readonly RectTransform Root;
        private readonly Image icon;
        private readonly TextMeshProUGUI name, amount;

        internal MaterialCell(RectTransform parent, TMP_FontAsset font)
        {
            Root = ItemUi.Rect(parent, "Material");
            icon = ItemUi.Image(Root, "Icon");
            icon.preserveAspect = true;
            name = Text(Root, "Name", font, 14);
            name.color = ItemUi.Muted;
            amount = Text(Root, "Count", font, 16, TextAlignmentOptions.MidlineRight);
            amount.enableAutoSizing = true;
            amount.fontSizeMin = 8;
            amount.fontSizeMax = 16;
        }

        internal void Draw(RecipePins pins, PinMaterial material, float left, float top, float width)
        {
            var item = pins.Material(material.Name);
            ItemUi.TopLeft(Root, left, top, width, LineHeight - 2);
            icon.sprite = item?.GetIcon();
            icon.enabled = icon.sprite;
            ItemUi.TopLeft(icon.rectTransform, 1, 4, 16, 16);
            float amountWidth = Mathf.Clamp(width * 0.38f, 32, 65);
            ItemUi.TopLeft(name.rectTransform, 20, 0, width - 23 - amountWidth, LineHeight - 2);
            ItemUi.TopLeft(amount.rectTransform, width - amountWidth - 4, 0, amountWidth, LineHeight - 2);
            name.text = Name(item, material.Name);
            amount.text = $"{material.Have}/{material.Need}";
            amount.color = material.Ready ? Enough : Missing;
        }
    }
}
