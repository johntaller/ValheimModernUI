using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class SkillsPage
{
    private readonly Artwork art;
    private readonly TMP_FontAsset font;
    private readonly JournalScroll list, details;
    private readonly TextMeshProUGUI summary, name, level, next, description;
    private readonly Image portrait, levelFill, nextFill;
    private readonly List<Row> rows = new();
    private readonly Dictionary<Skills.SkillType, Skills.Skill> learned = new();
    private Player owner;
    private Skills.SkillType selected;
    private Skills.SkillDef definition;
    private float textWidth;
    internal readonly RectTransform Root;

    internal SkillsPage(Transform parent, Artwork art, TMP_FontAsset font)
    {
        this.art = art;
        this.font = font;
        Root = ItemUi.Rect(parent, "NewUI_Skills");
        ItemUi.Stretch(Root, Vector2.zero, Vector2.zero);
        summary = JournalUi.Label(Root, "SkillsTotal", font, "", 17, ItemUi.Accent);
        CraftingMenu.Put(summary.rectTransform, 4, 0, 4, 35);
        list = new JournalScroll(JournalUi.Split(Root, "SkillsListColumn", 0, 0.53f, 42), art, "SkillsList");
        var right = JournalUi.Split(Root, "SelectedSkill", 0.53f, 1, 42);
        var plate = ItemUi.Image(right, "SkillDetailPlate", art["slot"]);
        ItemUi.Stretch(plate.rectTransform, new Vector2(4, 0), Vector2.zero);
        details = new JournalScroll(right, art, "SkillDetails");
        ItemUi.Stretch(details.Root, new Vector2(14, 8), new Vector2(-4, -8));
        portrait = JournalUi.Icon(details.Content, "SkillPortrait");
        ItemUi.TopLeft(portrait.rectTransform, 4, 8, 60, 60);
        name = JournalUi.Label(details.Content, "SelectedSkillName", font, "", 21, ItemUi.Accent);
        CraftingMenu.Put(name.rectTransform, 72, 10, 4, 28);
        level = JournalUi.Label(details.Content, "SkillLevel", font, "", 16, ItemUi.Ink);
        CraftingMenu.Put(level.rectTransform, 72, 40, 4, 25);
        levelFill = Meter(details.Content, art, "Level", 81, ItemUi.Accent);
        next = JournalUi.Label(details.Content, "NextLevel", font, "", 14, ItemUi.Ink);
        CraftingMenu.Put(next.rectTransform, 4, 103, 4, 22);
        nextFill = Meter(details.Content, art, "Experience", 129, new Color32(155, 204, 170, 255));
        description = JournalUi.Label(details.Content, "SkillDescription", font, "", 16, ItemUi.Ink, true);
        description.alignment = TextAlignmentOptions.TopLeft;
        Root.gameObject.SetActive(false);
    }

    internal void Open(Player player)
    {
        if (owner != player)
        {
            owner = player;
            selected = default;
        }
        Root.gameObject.SetActive(true);
        var skills = player.GetSkills();
        learned.Clear();
        foreach (var skill in skills.GetSkillList()) learned[skill.m_info.m_skill] = skill;
        var definitions = new List<Skills.SkillDef>(skills.m_skills);
        definitions.Sort((a, b) =>
        {
            int byLevel = Level(b).CompareTo(Level(a));
            return byLevel != 0 ? byLevel : StringComparer.CurrentCultureIgnoreCase.Compare(Name(a), Name(b));
        });
        summary.text = skills.m_useSkillCap
            ? MenuStyle.Translate($"Total skill levels  {skills.GetTotalSkill():0} / {skills.GetTotalSkillCap():0}",
                $"Сумма уровней  {skills.GetTotalSkill():0} / {skills.GetTotalSkillCap():0}")
            : MenuStyle.Translate($"Total skill levels  {skills.GetTotalSkill():0}", $"Сумма уровней  {skills.GetTotalSkill():0}");
        var current = definitions.Find(d => d.m_skill == selected) ?? (definitions.Count > 0 ? definitions[0] : null);
        for (int i = 0; i < definitions.Count; i++)
        {
            if (i == rows.Count) rows.Add(new Row(this));
            rows[i].Bind(definitions[i], i);
        }
        for (int i = definitions.Count; i < rows.Count; i++) rows[i].Button.gameObject.SetActive(false);
        list.SetHeight(definitions.Count * 49, true);
        Select(current);
        int currentIndex = definitions.IndexOf(current);
        if (currentIndex > 0) list.EnsureVisible((RectTransform)rows[currentIndex].Button.transform);
    }

    internal void Refresh()
    {
        if (textWidth != details.Content.rect.width) LayoutDetails(false);
    }

    private float Level(Skills.SkillDef skill) => learned.TryGetValue(skill.m_skill, out var value) ? value.m_level : 0;

    private static string Name(Skills.SkillDef skill) => JournalUi.Local("$skill_" + skill.m_skill.ToString().ToLowerInvariant());

    private void Select(Skills.SkillDef skill)
    {
        definition = skill;
        if (definition == null)
        {
            name.text = next.text = level.text = "";
            description.text = MenuStyle.Translate("No skills available", "Навыки недоступны");
            JournalUi.Show(portrait, null);
            levelFill.fillAmount = nextFill.fillAmount = 0;
            LayoutDetails(true);
            return;
        }
        selected = definition.m_skill;
        foreach (var row in rows)
            ((Image)row.Button.targetGraphic).sprite = art[row.Definition.m_skill == selected ? "selected" : "button"];
        name.text = Name(definition);
        JournalUi.Show(portrait, definition.m_icon);
        float baseLevel = Level(definition);
        float effective = owner.GetSkills().GetSkillLevel(selected);
        string bonus = Mathf.Abs(effective - baseLevel) >= 1 ? $" ({effective - baseLevel:+0;-0})" : "";
        level.text = MenuStyle.Translate($"Level {baseLevel:0}{bonus}", $"Уровень {baseLevel:0}{bonus}");
        levelFill.fillAmount = baseLevel / Skills.c_MaxSkillLevel;
        float progress = learned.TryGetValue(selected, out var data) ? Mathf.Clamp01(data.GetLevelPercentage()) : 0;
        bool maxed = baseLevel >= Skills.c_MaxSkillLevel;
        next.text = maxed
            ? MenuStyle.Translate("Maximum level", "Максимальный уровень")
            : MenuStyle.Translate($"Next level  {progress:P0}", $"До нового уровня  {progress:P0}");
        nextFill.fillAmount = maxed ? 1 : progress;
        description.text = JournalUi.Local(definition.m_description);
        LayoutDetails(true);
    }

    private void LayoutDetails(bool reset)
    {
        textWidth = details.Content.rect.width;
        float height = Mathf.Max(40, description.GetPreferredValues(description.text, Mathf.Max(30, textWidth - 8), 0).y + 6);
        CraftingMenu.Put(description.rectTransform, 4, 159, 4, height);
        details.SetHeight(171 + height, reset);
    }

    private static Image Meter(Transform parent, Artwork art, string name, float top, Color tint)
    {
        var track = ItemUi.Image(parent, name + "Track", art["meter-fill"]);
        track.color = MenuStyle.Edge;
        CraftingMenu.Put(track.rectTransform, 4, top, 4, 5);
        var fill = ItemUi.Image(track.transform, name + "Fill", art["meter-fill"]);
        fill.color = tint;
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        ItemUi.Stretch(fill.rectTransform, Vector2.zero, Vector2.zero);
        return fill;
    }

    private sealed class Row
    {
        private readonly SkillsPage page;
        private readonly TextMeshProUGUI name, level;
        private readonly Image icon;
        internal readonly Button Button;
        internal Skills.SkillDef Definition;

        internal Row(SkillsPage page)
        {
            this.page = page;
            Button = MenuStyle.Button(page.list.Content, page.art, page.font, "", () => page.Select(Definition), out var label);
            label.gameObject.SetActive(false);
            Button.name = "SkillRow";
            page.list.Track(Button);
            icon = JournalUi.Icon(Button.transform, "Icon");
            ItemUi.TopLeft(icon.rectTransform, 7, 7, 30, 30);
            name = JournalUi.Label(Button.transform, "SkillName", page.font, "", 16, ItemUi.Ink);
            CraftingMenu.Put(name.rectTransform, 46, 0, 46, 44);
            level = JournalUi.Label(Button.transform, "Level", page.font, "", 16, ItemUi.Accent);
            level.alignment = TextAlignmentOptions.MidlineRight;
            CraftingMenu.Put(level.rectTransform, 5, 0, 10, 44);
        }

        internal void Bind(Skills.SkillDef definition, int index)
        {
            Definition = definition;
            Button.gameObject.SetActive(true);
            CraftingMenu.Put((RectTransform)Button.transform, 0, index * 49, 0, 44);
            JournalUi.Show(icon, definition.m_icon);
            name.text = Name(definition);
            level.text = page.Level(definition).ToString("0");
        }
    }
}
