using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class SkillHoverCard
{
    private const float Padding = 14;
    private const float ScreenMargin = 10;
    private readonly RectTransform page, root;
    private readonly Canvas canvas;
    private readonly Image icon, divider;
    private readonly TextMeshProUGUI title, progress, heading, effects;

    internal SkillHoverCard(RectTransform page, Artwork art, TMP_FontAsset font)
    {
        this.page = page;
        canvas = page.GetComponentInParent<Canvas>(true).rootCanvas;
        var plate = ItemUi.Image(page, "NewUI_SkillTooltip", art["item-card"]);
        root = plate.rectTransform;
        icon = JournalUi.Icon(root, "Icon");
        ItemUi.TopLeft(icon.rectTransform, Padding, Padding, 32, 32);
        title = JournalUi.Label(root, "Title", HudStyle.BrandFont(font), "", 20, ItemUi.Accent);
        title.textWrappingMode = TextWrappingModes.Normal;
        progress = JournalUi.Label(root, "Progress", font, "", 15, ItemUi.Ink);
        divider = ItemUi.Image(root, "Divider");
        divider.color = MenuStyle.Edge;
        heading = JournalUi.Label(root, "BonusHeading", font, "", 14, ItemUi.Muted);
        heading.overflowMode = TextOverflowModes.Overflow;
        effects = MenuStyle.Label(root, "Effects", font, "", 16, ItemUi.Ink, TextAlignmentOptions.TopLeft);
        effects.textWrappingMode = TextWrappingModes.Normal;
        effects.overflowMode = TextOverflowModes.Ellipsis;
        effects.lineSpacing = 3;
        Hide();
    }

    internal void Bind(SkillTile tile)
    {
        var definition = tile.Definition;
        bool maxed = tile.Level >= Skills.c_MaxSkillLevel;
        int nextLevel = tile.Level + 1;
        int percent = Mathf.Min(99, Mathf.RoundToInt(tile.Progress * 100));
        string bonus = SkillLevelUpEffects.DescribeTotal(definition.m_skill, tile.EffectiveLevel);
        root.gameObject.SetActive(true);
        JournalUi.Show(icon, definition.m_icon);
        title.text = tile.Title;
        progress.text = maxed
            ? MenuStyle.Translate("Maximum level", "Максимальный уровень")
            : MenuStyle.Translate($"To level {nextLevel} · {percent}%", $"До уровня {nextLevel} · {percent}%");
        heading.text = MenuStyle.Translate("Current bonuses", "Текущие бонусы");
        if (string.IsNullOrEmpty(bonus))
        {
            if (tile.EffectiveLevel == 0)
                bonus = MenuStyle.Translate("No bonuses at this level", "На этом уровне бонусов пока нет");
            else
            {
                heading.text = MenuStyle.Translate("Skill effect", "Эффект навыка");
                bonus = JournalUi.Local(definition.m_description);
            }
        }
        effects.text = bonus;
        Layout();
    }

    private void Layout()
    {
        var bounds = CanvasBounds();
        float width = Mathf.Max(1, Mathf.Min(360, bounds.width - ScreenMargin * 2));
        float innerWidth = Mathf.Max(1, width - Padding * 2);
        float titleLeft = icon.enabled ? Padding + 42 : Padding;
        float titleWidth = Mathf.Max(1, width - titleLeft - Padding);
        float maxTitleHeight = Mathf.Max(25, bounds.height - ScreenMargin * 2 - 150);
        float titleHeight = Mathf.Clamp(Mathf.Ceil(title.GetPreferredValues(title.text, titleWidth, 0).y) + 2, 25, maxTitleHeight);
        const float titleY = 9;
        float progressY = titleY + titleHeight;
        float dividerY = progressY + 25;
        float effectsY = dividerY + 30;
        float maxEffectsHeight = Mathf.Max(1, bounds.height - ScreenMargin * 2 - effectsY - Padding);
        float effectsHeight = Mathf.Min(maxEffectsHeight, Mathf.Ceil(effects.GetPreferredValues(effects.text, innerWidth, 0).y) + 2);
        ItemUi.TopLeft(root, 0, 0, width, effectsY + effectsHeight + Padding);
        CraftingMenu.Put(title.rectTransform, titleLeft, titleY, Padding, titleHeight);
        CraftingMenu.Put(progress.rectTransform, titleLeft, progressY, Padding, 20);
        CraftingMenu.Put(divider.rectTransform, Padding, dividerY, Padding, 1);
        CraftingMenu.Put(heading.rectTransform, Padding, dividerY + 4, Padding, 23);
        ItemUi.TopLeft(effects.rectTransform, Padding, effectsY, innerWidth, effectsHeight);
    }

    internal void Place(RectTransform tile)
    {
        var bounds = CanvasBounds();
        float width = root.rect.width;
        float leftSpace = page.rect.xMin - bounds.xMin - ScreenMargin;
        float rightSpace = bounds.xMax - page.rect.xMax - ScreenMargin;
        var tileTop = page.InverseTransformPoint(tile.TransformPoint(new Vector2(tile.rect.xMin, tile.rect.yMax)));
        var tileRight = page.InverseTransformPoint(tile.TransformPoint(new Vector2(tile.rect.xMax, tile.rect.yMax)));
        const float pageGap = 24, tileGap = 10;
        float x = rightSpace >= width + pageGap ? page.rect.xMax + pageGap
            : leftSpace >= width + pageGap ? page.rect.xMin - width - pageGap
            : tileRight.x + tileGap + width <= bounds.xMax - ScreenMargin ? tileRight.x + tileGap
            : tileTop.x - width - tileGap;
        PlaceWithin(bounds, x, tileTop.y);
    }

    internal void Place(Vector2 screen)
    {
        Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(page, screen, camera, out var pointer)) return;

        var bounds = CanvasBounds();
        const float gap = 18;
        float width = root.rect.width, height = root.rect.height;
        float x = pointer.x + gap;
        if (x + width > bounds.xMax - ScreenMargin) x = pointer.x - width - gap;
        float y = pointer.y - gap;
        if (y - height < bounds.yMin + ScreenMargin) y = pointer.y + height + gap;
        PlaceWithin(bounds, x, y);
    }

    private void PlaceWithin(Rect bounds, float x, float y)
    {
        float minX = bounds.xMin + ScreenMargin, maxY = bounds.yMax - ScreenMargin;
        x = Mathf.Clamp(x, minX, Mathf.Max(minX, bounds.xMax - ScreenMargin - root.rect.width));
        y = Mathf.Clamp(y, Mathf.Min(maxY, bounds.yMin + ScreenMargin + root.rect.height), maxY);
        root.localPosition = new Vector3(x, y, 0);
    }

    private Rect CanvasBounds()
    {
        var canvasRect = (RectTransform)canvas.transform;
        var min = page.InverseTransformPoint(canvasRect.TransformPoint(canvasRect.rect.min));
        var max = page.InverseTransformPoint(canvasRect.TransformPoint(canvasRect.rect.max));
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    internal void Hide()
    {
        if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
    }
}
