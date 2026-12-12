using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class SkillsPage
{
    private const float Gap = 8;
    private const float MinimumTileWidth = 88;
    private const int MaximumColumns = 4;
    private readonly Artwork art;
    private readonly TMP_FontAsset font;
    private readonly JournalScroll grid;
    private readonly CanvasGroup input;
    private readonly SkillHoverCard tooltip;
    private readonly TextMeshProUGUI summary, empty;
    private readonly List<SkillTile> tiles = new();
    private readonly Dictionary<Skills.SkillType, Skills.Skill> learned = new();
    private SkillTile hovered, focused, shown;
    private Selectable skillsTab;
    private float layoutWidth, showHoverAt;
    private int count;
    internal readonly RectTransform Root;

    internal SkillsPage(Transform parent, Artwork art, TMP_FontAsset font)
    {
        this.art = art;
        this.font = font;
        Root = ItemUi.Rect(parent, "NewUI_Skills");
        ItemUi.Stretch(Root, Vector2.zero, Vector2.zero);
        input = Root.gameObject.AddComponent<CanvasGroup>();
        summary = JournalUi.Label(Root, "SkillsTotal", font, "", 15, ItemUi.Muted);
        CraftingMenu.Put(summary.rectTransform, 4, 0, 4, 28);
        empty = JournalUi.Label(Root, "SkillsEmpty", font, "", 16, ItemUi.Muted);
        CraftingMenu.Put(empty.rectTransform, 4, 40, 4, 32);
        grid = new JournalScroll(Root, art, "SkillsGrid");
        ItemUi.Stretch(grid.Root, Vector2.zero, new Vector2(0, -34));
        tooltip = new SkillHoverCard(Root, art, font);
        Root.gameObject.SetActive(false);
    }

    internal void Open(Player player, Selectable tab)
    {
        skillsTab = tab;
        Root.gameObject.SetActive(true);
        var skills = player.GetSkills();
        learned.Clear();
        foreach (var skill in skills.GetSkillList()) learned[skill.m_info.m_skill] = skill;
        var definitions = skills.m_skills.FindAll(definition => Level(definition) >= 1);
        var names = new Dictionary<Skills.SkillType, string>(definitions.Count);
        foreach (var definition in definitions)
            names[definition.m_skill] = JournalUi.Local("$skill_" + definition.m_skill.ToString().ToLowerInvariant());
        definitions.Sort((a, b) =>
        {
            int byLevel = Level(b).CompareTo(Level(a));
            return byLevel != 0 ? byLevel : StringComparer.CurrentCultureIgnoreCase.Compare(names[a.m_skill], names[b.m_skill]);
        });
        string total = skills.GetTotalSkill().ToString("0");
        if (skills.m_useSkillCap) total += $" / {skills.GetTotalSkillCap():0}";
        summary.text = MenuStyle.Translate("Total skill levels  ", "Сумма уровней  ") + total;
        empty.text = MenuStyle.Translate("No skills learned yet", "Вы ещё не освоили ни одного навыка");
        count = definitions.Count;
        empty.gameObject.SetActive(count == 0);
        for (int i = 0; i < count; i++)
        {
            if (i == tiles.Count) tiles.Add(CreateTile());
            var definition = definitions[i];
            learned.TryGetValue(definition.m_skill, out var data);
            float level = data?.m_level ?? 0;
            float effective = level;
            player.GetSEMan().ModifySkillLevel(definition.m_skill, ref effective);
            int baseLevel = Mathf.FloorToInt(level);
            int modifier = Mathf.FloorToInt(effective) - baseLevel;
            float progress = baseLevel >= Skills.c_MaxSkillLevel ? 1 : data?.GetLevelPercentage() ?? 0;
            tiles[i].Bind(definition, names[definition.m_skill], baseLevel, modifier, progress);
        }
        for (int i = count; i < tiles.Count; i++) tiles[i].gameObject.SetActive(false);
        Layout(true);
        if (count > 0 && ZInput.IsGamepadActive()) tiles[0].Select();
    }

    internal void Close()
    {
        Hover(null);
        Focus(null);
        shown = null;
        tooltip.Hide();
        Root.gameObject.SetActive(false);
    }

    internal void Refresh(bool interactive)
    {
        input.interactable = input.blocksRaycasts = interactive;
        if (!interactive) Hover(null);
        if (layoutWidth != grid.Scroll.viewport.rect.width) Layout(false);
        var target = hovered ? (Time.unscaledTime >= showHoverAt ? hovered : null) : focused;
        if (!interactive || !target || !IsVisible(target.Rect))
        {
            shown = null;
            tooltip.Hide();
            return;
        }
        if (shown != target)
        {
            shown = target;
            tooltip.Bind(target);
        }
        if (hovered) tooltip.Place(ZInput.pointerPosition);
        else tooltip.Place(target.Rect);
    }

    private bool IsVisible(RectTransform tile)
    {
        float offset = grid.Content.anchoredPosition.y;
        float top = -tile.anchoredPosition.y;
        return top < offset + grid.Scroll.viewport.rect.height && top + tile.rect.height > offset;
    }

    private float Level(Skills.SkillDef skill) => learned.TryGetValue(skill.m_skill, out var value) ? value.m_level : 0;

    private SkillTile CreateTile()
    {
        var face = ItemUi.Image(grid.Content, "SkillTile", art["slot"]);
        face.raycastTarget = true;
        var tile = face.gameObject.AddComponent<SkillTile>();
        tile.Build(this, face, art, font);
        grid.Track(tile);
        return tile;
    }

    private void Layout(bool reset)
    {
        layoutWidth = grid.Scroll.viewport.rect.width;
        float width = Mathf.Max(1, layoutWidth);
        int columns = Mathf.Clamp(Mathf.FloorToInt((width + Gap) / (MinimumTileWidth + Gap)), 1, MaximumColumns);
        float tileWidth = (width - Gap * (columns - 1)) / columns;
        int rows = (count + columns - 1) / columns;
        for (int i = 0; i < count; i++)
        {
            int x = i % columns, y = i / columns;
            ItemUi.TopLeft(tiles[i].Rect, x * (tileWidth + Gap), y * (SkillTile.Height + Gap), tileWidth, SkillTile.Height);
            tiles[i].navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnLeft = x > 0 ? tiles[i - 1] : null,
                selectOnRight = x < columns - 1 && i + 1 < count ? tiles[i + 1] : null,
                selectOnUp = y > 0 ? tiles[i - columns] : skillsTab,
                selectOnDown = y + 1 < rows ? tiles[Mathf.Min(i + columns, count - 1)] : null
            };
        }
        grid.SetHeight(Mathf.Max(0, rows * (SkillTile.Height + Gap) - Gap), reset);
        if (focused) grid.EnsureVisible(focused.Rect);
    }

    internal void Hover(SkillTile tile)
    {
        if (hovered == tile) return;
        var previous = hovered;
        hovered = tile;
        showHoverAt = Time.unscaledTime + 0.22f;
        Paint(previous);
        Paint(tile);
    }

    internal void Focus(SkillTile tile)
    {
        if (focused == tile) return;
        if (tile) Hover(null);
        var previous = focused;
        focused = tile;
        Paint(previous);
        Paint(tile);
    }

    internal void Exit(SkillTile tile)
    {
        if (hovered == tile) Hover(null);
    }

    internal void Deselect(SkillTile tile)
    {
        if (focused == tile) Focus(null);
    }

    private void Paint(SkillTile tile)
    {
        if (tile) tile.Highlight(tile == focused, tile == hovered);
    }
}

internal sealed class SkillTile : Selectable
{
    internal const float Height = 100;
    private const float LevelBottomPadding = 9;
    private SkillsPage page;
    private Image face, icon, fill, focus;
    private Sprite normal, highlight;
    private TextMeshProUGUI skillName, level;
    internal Skills.SkillDef Definition { get; private set; }
    internal string Title => skillName.text;
    internal int Level { get; private set; }
    internal int EffectiveLevel { get; private set; }
    internal float Progress => fill.fillAmount;
    internal RectTransform Rect => (RectTransform)transform;

    internal void Build(SkillsPage owner, Image background, Artwork art, TMP_FontAsset font)
    {
        page = owner;
        face = background;
        normal = face.sprite;
        highlight = art["button"];
        transition = Transition.None;
        focus = ItemUi.Image(transform, "Focus", art["selected"]);
        focus.color = new Color(1, 1, 1, 0.48f);
        ItemUi.Stretch(focus.rectTransform, Vector2.zero, Vector2.zero);
        focus.enabled = false;

        var track = ItemUi.Image(transform, "ProgressTrack", art["disc"]);
        track.color = new Color32(99, 112, 106, 255);
        CenterAtTop(track.rectTransform, 5, 47);
        fill = ItemUi.Image(track.transform, "SkillProgress", art["disc"]);
        ItemUi.Stretch(fill.rectTransform, Vector2.zero, Vector2.zero);
        fill.color = ItemUi.Accent;
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Radial360;
        fill.fillOrigin = (int)Image.Origin360.Top;
        fill.fillClockwise = true;
        var well = ItemUi.Image(track.transform, "IconWell", art["disc"]);
        ItemUi.Stretch(well.rectTransform, Vector2.one * 4, -Vector2.one * 4);
        well.color = new Color32(21, 33, 35, 255);
        icon = JournalUi.Icon(well.transform, "Icon");
        ItemUi.Stretch(icon.rectTransform, Vector2.one * 6, -Vector2.one * 6);

        skillName = JournalUi.Label(transform, "SkillName", HudStyle.BrandFont(font), "", 18, ItemUi.Ink);
        skillName.alignment = TextAlignmentOptions.Center;
        skillName.enableAutoSizing = true;
        skillName.fontSizeMin = 14;
        skillName.fontSizeMax = 18;
        CraftingMenu.Put(skillName.rectTransform, 4, 51, 4, 23);
        level = JournalUi.Label(transform, "SkillLevel", font, "", 16, ItemUi.Accent);
        level.alignment = TextAlignmentOptions.Center;
        level.overflowMode = TextOverflowModes.Overflow;
        const float levelHeight = 20;
        CraftingMenu.Put(level.rectTransform, 4, Height - LevelBottomPadding - levelHeight, 4, levelHeight);
    }

    internal void Bind(Skills.SkillDef definition, string title, int baseLevel, int modifier, float progress)
    {
        Definition = definition;
        Level = baseLevel;
        EffectiveLevel = Mathf.Clamp(baseLevel + modifier, 0, (int)Skills.c_MaxSkillLevel);
        gameObject.name = "SkillTile_" + definition.m_skill;
        gameObject.SetActive(true);
        JournalUi.Show(icon, definition.m_icon);
        skillName.text = title;
        string bonus = modifier != 0 ? $" ({modifier:+0;-0})" : "";
        level.text = MenuStyle.Translate($"Lvl. {baseLevel}{bonus}", $"Ур. {baseLevel}{bonus}");
        fill.fillAmount = progress;
    }

    internal void Highlight(bool focused, bool hovered)
    {
        face.sprite = hovered ? highlight : normal;
        focus.enabled = focused;
    }

    public override void OnPointerEnter(PointerEventData eventData)
    {
        base.OnPointerEnter(eventData);
        if (IsInteractable()) page.Hover(this);
    }

    public override void OnPointerExit(PointerEventData eventData)
    {
        base.OnPointerExit(eventData);
        page.Exit(this);
    }

    public override void OnSelect(BaseEventData eventData)
    {
        base.OnSelect(eventData);
        if (eventData is not PointerEventData) page.Focus(this);
    }

    public override void OnDeselect(BaseEventData eventData)
    {
        base.OnDeselect(eventData);
        page.Deselect(this);
    }

    private static void CenterAtTop(RectTransform rect, float top, float size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1);
        rect.anchoredPosition = new Vector2(0, -top);
        rect.sizeDelta = Vector2.one * size;
    }
}
