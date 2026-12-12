using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class BuildPlanner : IDisposable
{
    private const float Gap = 10, Width = 318;
    private static readonly AccessTools.FieldRef<Hud, Piece> Hovered =
        AccessTools.FieldRefAccess<Hud, Piece>("m_hoveredPiece");

    private readonly List<BuildUiPieceButton> pieceButtons = new();
    private readonly Dictionary<BuildUiPieceButton, GoldFrame> highlights = new();
    private readonly Hud hud;
    private readonly RecipePins pins;
    private readonly Artwork art;
    private readonly TMP_FontAsset font;
    private readonly MenuStyle style;
    private readonly RectTransform bar, ui, panel, actions;
    private readonly Vector2 originalPosition;
    private readonly Vector3 originalScale;
    private readonly CanvasGroup nativeInfo;
    private readonly float originalInfoAlpha;
    private readonly TextMeshProUGUI title, station, quantityLabel, confirmLabel, summary, description, materialLabel, modeLabel;
    private readonly Button fewer, more, confirm, remove, mode;
    private readonly Image preview;
    private readonly JournalScroll materials;
    private readonly List<MaterialRow> rows = new();
    private Piece piece, lastSelected;
    private int quantity = 1, savedCount;
    private float nextStock;
    private bool open, permanent, savedPermanent;

    internal static BuildPlanner Create(Hud hud, RecipePins pins, Artwork art, TMP_FontAsset font)
    {
        if (!hud.m_buildUi || hud.m_buildUi.transform.Find("bar") is not RectTransform bar) return null;
        return new BuildPlanner(hud, bar, pins, art, font);
    }

    private BuildPlanner(Hud hud, RectTransform bar, RecipePins pins, Artwork art, TMP_FontAsset font)
    {
        this.hud = hud;
        this.pins = pins;
        this.art = art;
        this.font = font;
        this.bar = bar;
        ui = (RectTransform)hud.m_buildUi.transform;
        originalPosition = bar.anchoredPosition;
        originalScale = bar.localScale;
        style = new MenuStyle(art);
        if (hud.m_buildHud)
        {
            nativeInfo = hud.m_buildHud.GetComponent<CanvasGroup>();
            if (!nativeInfo)
            {
                nativeInfo = hud.m_buildHud.AddComponent<CanvasGroup>();
                style.Remember(() => { if (nativeInfo) UnityEngine.Object.Destroy(nativeInfo); });
            }
            originalInfoAlpha = nativeInfo.alpha;
        }

        RestyleCatalog();

        var backdrop = ItemUi.Image(bar, "NewUI_BuildPlanner", art["panel"]);
        backdrop.raycastTarget = true;
        panel = backdrop.rectTransform;
        panel.anchorMin = Vector2.right;
        panel.anchorMax = Vector2.one;
        panel.pivot = new Vector2(0, 0.5f);
        panel.offsetMin = new Vector2(Gap, 0);
        panel.offsetMax = new Vector2(Gap + Width, 0);
        preview = JournalUi.Icon(panel, "PieceIcon");
        ItemUi.TopLeft(preview.rectTransform, 12, 12, 58, 58);
        title = JournalUi.Label(panel, "SelectedPiece", font, "", 21, ItemUi.Accent, true);
        title.overflowMode = TextOverflowModes.Ellipsis;
        CraftingMenu.Put(title.rectTransform, 80, 10, 10, 55);
        station = JournalUi.Label(panel, "Station", font, "", 15, ItemUi.Ink);
        CraftingMenu.Put(station.rectTransform, 12, 79, 10, 24);

        description = JournalUi.Label(panel, "PieceDescription", font, "", 15, ItemUi.Ink, true);
        description.richText = true;
        description.overflowMode = TextOverflowModes.Ellipsis;
        CraftingMenu.Put(description.rectTransform, 12, 109, 12, 44);
        materialLabel = JournalUi.Label(panel, "RequirementsLabel", font,
            MenuStyle.Translate("Materials · Have / Need", "Ресурсы · Есть / Нужно"), 15, ItemUi.Muted);
        materials = new JournalScroll(panel, art, "BuildMaterials");
        summary = JournalUi.Label(panel, "BuildSummary", font, "", 15, ItemUi.Muted, true);
        summary.overflowMode = TextOverflowModes.Ellipsis;
        CraftingMenu.Put(summary.rectTransform, 12, 164, 12, 45);

        actions = ItemUi.Rect(panel, "PlanActions");
        actions.anchorMin = Vector2.zero;
        actions.anchorMax = Vector2.right;
        actions.offsetMin = new Vector2(12, 12);
        actions.offsetMax = new Vector2(-12, 149);
        var amount = JournalUi.Label(actions, "QuantityLabel", font, MenuStyle.Translate("Quantity", "Количество"), 15, ItemUi.Muted);
        ItemUi.TopLeft(amount.rectTransform, 0, 2, 91, 33);
        fewer = MakeAction("FewerPieces", "−", () => Change(-1), 93, 2, 42, 33);
        quantityLabel = JournalUi.Label(actions, "Quantity", font, "1", 19, ItemUi.Accent);
        quantityLabel.alignment = TextAlignmentOptions.Center;
        ItemUi.TopLeft(quantityLabel.rectTransform, 139, 2, 62, 33);
        more = MakeAction("MorePieces", "+", () => Change(1), 205, 2, 42, 33);
        remove = MakeAction("RemoveBuildPin", "×", Remove, 251, 2, 40, 33);
        mode = MenuStyle.Button(actions, art, font, "", ToggleMode, out modeLabel, 16);
        mode.name = "BuildPinMode";
        CraftingMenu.Put((RectTransform)mode.transform, 0, 42, 0, 38);
        confirm = MenuStyle.Button(actions, art, font, "", Save, out confirmLabel, 18);
        confirm.name = "SaveBuildPin";
        ((Image)confirm.targetGraphic).sprite = art["selected"];
        CraftingMenu.Put((RectTransform)confirm.transform, 0, 87, 0, 48);
        panel.gameObject.SetActive(false);
    }

    private Button MakeAction(string name, string label, Action click, float x, float y, float width, float height)
    {
        var control = MenuStyle.Button(actions, art, font, label, click, out var text, 19);
        text.font = font;
        control.name = name;
        ItemUi.TopLeft((RectTransform)control.transform, x, y, width, height);
        return control;
    }

    private void RestyleCatalog()
    {
        if (bar.Find("SelectionWindow/Main View") is not RectTransform main) return;
        foreach (var scroll in main.GetComponentsInChildren<ScrollRect>(true))
        {
            if (scroll.TryGetComponent<Image>(out var surface)) style.Sprite(surface, "slot", Color.white, force: true);
            var grip = scroll.verticalScrollbar ? scroll.verticalScrollbar.targetGraphic as Image : null;
            if (grip) style.Sprite(grip, "meter-fill", MenuStyle.MutedScrollbar, force: true);
        }
        foreach (var tab in bar.GetComponentsInChildren<Button>(true))
        {
            if (tab.transform.parent.name != "Tabs") continue;
            var text = tab.GetComponentInChildren<TMP_Text>(true);
            if (text) style.Font(text, HudStyle.BrandFont(font));
        }
    }

    internal void Refresh(Player player, bool shown)
    {
        shown &= player && hud.m_buildUi && ui.gameObject.activeInHierarchy;
        if (!shown)
        {
            if (open) Close();
            return;
        }
        if (!open)
        {
            open = true;
            piece = lastSelected = null;
            panel.gameObject.SetActive(true);
            Select(player.GetSelectedPiece());
            if (nativeInfo) nativeInfo.alpha = 0;
        }
        float extra = Gap + Width;
        float scale = Mathf.Min(1, Mathf.Min((ui.rect.width - 30) / Mathf.Max(1, bar.rect.width + extra),
            (ui.rect.height - 30) / Mathf.Max(1, bar.rect.height)));
        scale = Mathf.Max(0.1f, scale);
        var position = originalPosition + Vector2.left * extra * originalScale.x * scale * 0.5f;
        if (bar.anchoredPosition != position) bar.anchoredPosition = position;
        var localScale = originalScale * scale;
        if (bar.localScale != localScale) bar.localScale = localScale;

        var chosen = player.GetSelectedPiece();
        var hover = Hovered(hud);
        Piece next = hover ? hover : chosen != lastSelected || !piece ? chosen : piece;
        lastSelected = chosen;
        if (next != piece) Select(next);
        if (Time.unscaledTime >= nextStock)
        {
            nextStock = Time.unscaledTime + 0.15f;
            HighlightPieces();
            DrawStock(player);
        }
    }

    // BuildUi pools and rebinds buttons when the user changes tag or search.
    private void HighlightPieces()
    {
        if (NewDiscoveries.Count == 0 && highlights.Count == 0) return;
        hud.m_buildUi.GetComponentsInChildren(false, pieceButtons);
        foreach (var button in pieceButtons)
        {
            bool show = button.Piece && NewDiscoveries.Has("building:" + button.Piece.m_name);
            highlights.TryGetValue(button, out var mark);
            if (show && !mark) highlights[button] = mark = GoldFrame.Create(button.transform, true);
            if (mark && mark.gameObject.activeSelf != show) mark.gameObject.SetActive(show);
        }
    }

    [HarmonyPatch]
    private static class PieceHover
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(BuildUiPieceButton), "OnPointerEnter");
            yield return AccessTools.Method(typeof(BuildUiPieceButton), "OnClickButton");
        }

        private static void Postfix(BuildUiPieceButton __instance)
        {
            if (__instance.Piece) NewDiscoveries.Read("building:" + __instance.Piece.m_name);
        }
    }

    private void Select(Piece value)
    {
        piece = value;
        bool canPin = RecipePins.CanPin(piece);
        savedCount = canPin ? pins.BuildCount(piece) : 0;
        permanent = savedPermanent = savedCount > 0 && pins.IsPermanent(piece);
        quantity = Mathf.Max(1, savedCount);
        title.text = piece ? JournalUi.Local(piece.m_name) : MenuStyle.Translate("Choose a piece", "Выберите постройку");
        JournalUi.Show(preview, piece ? piece.m_icon : null);
        description.text = piece ? JournalUi.Local(piece.m_description) : "";
        float materialsTop = string.IsNullOrWhiteSpace(description.text) ? 106 : 158;
        materialLabel.enabled = canPin;
        CraftingMenu.Put(materialLabel.rectTransform, 12, materialsTop, 12, 22);
        ItemUi.Stretch(materials.Root, new Vector2(12, 160), new Vector2(-11, -materialsTop - 25));
        actions.gameObject.SetActive(canPin);
        summary.enabled = !canPin;
        summary.text = piece
            ? MenuStyle.Translate("No materials to track", "Нет материалов для закрепления")
            : MenuStyle.Translate("Hover over a piece to see its materials.", "Наведите на постройку, чтобы увидеть материалы.");
        int used = 0;
        if (canPin)
            foreach (var requirement in piece.m_resources)
            {
                if (!RecipePins.IsBuildMaterial(requirement)) continue;
                if (rows.Count == used) rows.Add(new MaterialRow(materials.Content, art, font));
                rows[used].Bind(requirement, used);
                used++;
            }
        for (int i = used; i < rows.Count; i++) rows[i].Root.gameObject.SetActive(false);
        materials.SetHeight(used * 42, true);
        DrawActions();
        DrawStock(Player.m_localPlayer);
    }

    private void DrawStock(Player player)
    {
        if (!player) return;
        var stationType = piece ? piece.m_craftingStation : null;
        string stationName = stationType ? JournalUi.Local(stationType.m_name) : "";
        bool inRange = !stationType || CraftingStation.HaveBuildStationInRange(stationType.m_name, player.transform.position);
        station.text = !stationType ? "" : inRange
            ? MenuStyle.Translate($"Nearby: {stationName}", $"Рядом: {stationName}")
            : MenuStyle.Translate($"Needs nearby {stationName}", $"Нужен рядом: {stationName}");
        station.color = inRange ? ItemUi.Muted : ItemUi.Ink;
        var inventory = player.GetInventory();
        foreach (var row in rows)
            if (row.Root.gameObject.activeSelf) row.Draw(inventory, quantity);
    }

    private void DrawActions()
    {
        quantityLabel.text = quantity.ToString();
        fewer.interactable = quantity > 1;
        more.interactable = quantity < RecipePins.MaxBuildCopies;
        remove.gameObject.SetActive(savedCount > 0);
        modeLabel.text = permanent ? MenuStyle.Translate("Keep permanently", "Оставлять постоянно") :
            MenuStyle.Translate("Remove as built", "Убирать после постройки");
        ((Image)mode.targetGraphic).sprite = art[permanent ? "selected" : "button"];
        bool changed = savedCount != quantity || savedPermanent != permanent;
        confirmLabel.text = savedCount == 0 ? MenuStyle.Translate("Pin materials", "Закрепить материалы") :
            !changed ? MenuStyle.Translate("Pinned", "Закреплено") :
            MenuStyle.Translate("Update pin", "Обновить закрепление");
        confirm.interactable = changed;
    }

    private void Change(int step)
    {
        if (!CanEdit()) return;
        if (ZInput.GetKey(KeyCode.LeftShift, false) || ZInput.GetKey(KeyCode.RightShift, false)) step *= 10;
        quantity = Mathf.Clamp(quantity + step, 1, RecipePins.MaxBuildCopies);
        DrawActions();
        DrawStock(Player.m_localPlayer);
    }

    private void ToggleMode()
    {
        if (!CanEdit()) return;
        permanent = !permanent;
        DrawActions();
    }

    private bool CanEdit() => open && RecipePins.CanPin(piece) && !Menu.IsVisible() && !Console.IsVisible() && !UnifiedPopup.IsVisible();

    private void Save()
    {
        if (!CanEdit()) return;
        pins.SetBuild(piece, quantity, permanent);
        savedCount = pins.BuildCount(piece);
        savedPermanent = pins.IsPermanent(piece);
        DrawActions();
    }

    private void Remove()
    {
        if (!CanEdit()) return;
        pins.RemoveBuild(piece);
        savedCount = pins.BuildCount(piece);
        DrawActions();
    }

    private void Close()
    {
        open = false;
        if (bar)
        {
            bar.anchoredPosition = originalPosition;
            bar.localScale = originalScale;
        }
        if (nativeInfo) nativeInfo.alpha = originalInfoAlpha;
        if (panel) panel.gameObject.SetActive(false);
    }

    public void Dispose()
    {
        Close();
        foreach (var frame in highlights.Values) if (frame) ItemUi.Destroy(frame.rectTransform);
        style.Dispose();
        ItemUi.Destroy(panel);
    }

    private sealed class MaterialRow
    {
        private Piece.Requirement requirement;
        private readonly Image icon;
        private readonly TextMeshProUGUI name, count;
        internal readonly RectTransform Root;

        internal MaterialRow(Transform parent, Artwork art, TMP_FontAsset font)
        {
            Root = ItemUi.Image(parent, "BuildingMaterial", art["slot"]).rectTransform;
            icon = JournalUi.Icon(Root, "Icon");
            ItemUi.TopLeft(icon.rectTransform, 6, 5, 28, 28);
            name = JournalUi.Label(Root, "MaterialName", font, "", 15, ItemUi.Ink);
            CraftingMenu.Put(name.rectTransform, 40, 1, 76, 35);
            count = JournalUi.Label(Root, "CarriedRequired", font, "", 15, ItemUi.Accent);
            count.alignment = TextAlignmentOptions.MidlineRight;
            CraftingMenu.Put(count.rectTransform, 40, 1, 7, 35);
        }

        internal void Bind(Piece.Requirement cost, int index)
        {
            Root.gameObject.SetActive(true);
            requirement = cost;
            JournalUi.Show(icon, cost.m_resItem.m_itemData.GetIcon());
            name.text = JournalUi.Local(cost.m_resItem.m_itemData.m_shared.m_name);
            CraftingMenu.Put(Root, 0, index * 42, 0, 38);
        }

        internal void Draw(Inventory inventory, int quantity)
        {
            int need = requirement.m_amount * quantity;
            int have = inventory.CountItems(requirement.m_resItem.m_itemData.m_shared.m_name, -1, true);
            count.text = $"{have}/{need}";
            count.color = have >= need ? ItemUi.Accent : new Color32(245, 139, 126, 255);
        }
    }
}
