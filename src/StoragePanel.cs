using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class StoragePanel : IDisposable
{
    private const float HeaderHeight = 66, FooterHeight = 34;
    internal const float Overhead = HeaderHeight + FooterHeight + 13;
    private readonly InventoryGui gui;
    private readonly RectTransform root, grid, plate, name, takeAll, placeStacks;
    private readonly MenuRect originalName, originalTakeAll, originalPlaceStacks;
    private readonly ScrollRect scroll;
    private readonly RectTransform viewport, scrollbar;
    private readonly MenuRect originalViewport, originalScrollbar;
    private readonly Vector3 originalScale;
    private Inventory current;
    private const int VisibleRows = 4;
    private readonly Vector2 originalPosition;
    private readonly HiddenGraphics nativeWeight;
    private readonly Artwork art;
    private readonly TextMeshProUGUI weight;
    private readonly Image weightIcon;
    private readonly List<(Image Image, bool Enabled, bool Raycasts)> backdrops = new();
    private HiddenGraphics closedStorage;
    private bool styled, gathered;

    internal StoragePanel(InventoryGui gui, Artwork art, TMP_FontAsset font)
    {
        this.gui = gui;
        this.art = art;
        root = gui.m_container;
        grid = gui.ContainerGrid.m_gridRoot;
        viewport = (RectTransform)grid.parent;
        scroll = viewport.GetComponent<ScrollRect>();
        originalViewport = new MenuRect(viewport);
        if (scroll && scroll.verticalScrollbar)
        {
            scrollbar = (RectTransform)scroll.verticalScrollbar.transform;
            originalScrollbar = new MenuRect(scrollbar);
        }
        originalScale = viewport.localScale;
        originalPosition = root.anchoredPosition;
        var background = ItemUi.Image(root, "NewUI_Storage", art["panel"]);
        plate = background.rectTransform;
        plate.SetAsFirstSibling();
        plate.gameObject.SetActive(false);
        name = gui.m_containerName.rectTransform;
        originalName = new MenuRect(name);
        if (gui.m_takeAllButton)
        {
            takeAll = (RectTransform)gui.m_takeAllButton.transform;
            originalTakeAll = new MenuRect(takeAll);
        }
        if (gui.m_stackAllButton)
        {
            placeStacks = (RectTransform)gui.m_stackAllButton.transform;
            originalPlaceStacks = new MenuRect(placeStacks);
        }
        if (gui.m_containerWeight)
        {
            var badge = gui.m_containerWeight.transform;
            if (badge.parent != root && !grid.IsChildOf(badge.parent) && !name.IsChildOf(badge.parent) &&
                (!takeAll || !takeAll.IsChildOf(badge.parent)) &&
                (!placeStacks || !placeStacks.IsChildOf(badge.parent))) badge = badge.parent;
            nativeWeight = new HiddenGraphics(badge.gameObject);
            nativeWeight.SetRaycasts(false);
        }
        weight = MenuStyle.Label(plate, "TotalWeight", font, "", 15, ItemUi.Ink, TextAlignmentOptions.MidlineRight);
        weightIcon = ItemUi.Image(plate, "Weight", art["weight"]);
        weightIcon.color = ItemUi.Accent;
    }

    private float VisibleHeight
    {
        get
        {
            var inventory = gui.ContainerGrid.GetInventory();
            return gui.ContainerGrid.GetWidgetSize().y * Mathf.Min(VisibleRows, inventory.GetHeight())
                / Mathf.Max(1, inventory.GetHeight());
        }
    }

    internal float WorldHeight => root.TransformVector(Vector3.up * (VisibleHeight * originalScale.y)).y;

    internal void Fit(float scale, RectTransform backpack, float pinSpace)
    {
        closedStorage?.Restore();
        closedStorage = null;
        GatherBackdrops();
        foreach (var entry in backdrops)
        {
            if (!entry.Image) continue;
            entry.Image.enabled = false;
            entry.Image.raycastTarget = false;
        }
        // ScrollRect moves the grid. Anchor the frame to its stationary mask instead.
        var inventory = gui.ContainerGrid.GetInventory();
        var size = gui.ContainerGrid.GetWidgetSize();
        viewport.localScale = originalScale * scale;
        float visible = VisibleHeight;
        float gridHeight = visible * viewport.localScale.y;
        float width = Mathf.Max(224, size.x * viewport.localScale.x + 32);
        var desired = backpack.TransformPoint(new Vector2(backpack.rect.xMin, backpack.rect.yMin - 10));
        desired.y -= pinSpace;
        root.position += desired - root.TransformPoint(new Vector2(root.rect.xMin, root.rect.yMax));
        // The game centres the cells using the native viewport width when it builds them.
        float viewWidth = viewport.rect.width;
        ItemUi.TopLeft(viewport, (width - viewWidth * viewport.localScale.x) / 2, HeaderHeight, viewWidth, visible);
        grid.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, size.y);
        if (scrollbar) PositionNative(scrollbar, width - 14, HeaderHeight, 11, gridHeight);
        if (current != inventory)
        {
            current = inventory;
            if (scroll) scroll.StopMovement();
            grid.anchoredPosition = Vector2.zero;
        }
        ItemUi.TopLeft(plate, 0, 0, width, gridHeight + HeaderHeight + FooterHeight);
        PositionNative(name, 13, 4, width - 26, 26);
        if (takeAll) PositionNative(takeAll, 13, 33, 91, 25);
        if (placeStacks) PositionNative(placeStacks, 111, 33, 100, 25);
        float total = inventory.GetTotalWeight();
        weight.text = $"{total:0.##} " + MenuStyle.Translate("kg", "кг");
        float textWidth = Mathf.Ceil(weight.GetPreferredValues(weight.text).x);
        ItemUi.TopLeft(weight.rectTransform, width - textWidth - 15, gridHeight + HeaderHeight + 3, textWidth, 24);
        ItemUi.TopLeft(weightIcon.rectTransform, width - textWidth - 36, gridHeight + HeaderHeight + 7, 16, 16);
        plate.gameObject.SetActive(true);
        styled = true;
    }

    private void PositionNative(RectTransform rect, float x, float y, float width, float height)
    {
        // The original controls can be nested under the chest's stock backdrop.
        var parent = (RectTransform)rect.parent;
        Vector3 point = root.TransformPoint(new Vector2(root.rect.xMin + x, root.rect.yMax - y));
        var local = parent.InverseTransformPoint(point);
        var size = parent.InverseTransformVector(root.TransformVector(new Vector2(width, height)));
        ItemUi.TopLeft(rect, local.x - parent.rect.xMin, parent.rect.yMax - local.y, size.x, size.y);
    }

    private void GatherBackdrops()
    {
        if (gathered) return;
        gathered = true;
        foreach (var image in root.GetComponentsInChildren<Image>(true))
        {
            var transform = image.transform;
            if (transform.IsChildOf(grid) || transform.IsChildOf(plate) ||
                takeAll && transform.IsChildOf(takeAll) || placeStacks && transform.IsChildOf(placeStacks)) continue;
            if (image.name == "Darken" || image.sprite == art["panel"]
                || image.sprite && image.sprite.name.StartsWith("woodpanel", StringComparison.Ordinal))
                backdrops.Add((image, image.enabled, image.raycastTarget));
        }
    }

    internal void Close()
    {
        // Hide() clears the current container before its animated root leaves the screen.
        if (styled && root && root.gameObject.activeInHierarchy)
        {
            closedStorage = new HiddenGraphics(root.gameObject);
            closedStorage.SetRaycasts(false);
        }
        RestoreLayout();
    }

    private void RestoreLayout()
    {
        if (!styled) return;
        styled = false;
        if (!root) return;
        root.anchoredPosition = originalPosition;
        current = null;
        float height = grid.rect.height;
        originalViewport.Restore();
        grid.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        if (scrollbar) originalScrollbar.Restore();
        plate.gameObject.SetActive(false);
        originalName.Restore();
        if (takeAll) originalTakeAll.Restore();
        if (placeStacks) originalPlaceStacks.Restore();
        foreach (var entry in backdrops)
        {
            if (!entry.Image) continue;
            entry.Image.enabled = entry.Enabled;
            entry.Image.raycastTarget = entry.Raycasts;
        }
    }

    public void Dispose()
    {
        RestoreLayout();
        closedStorage?.Restore();
        nativeWeight?.Restore();
        ItemUi.Destroy(plate);
    }
}
