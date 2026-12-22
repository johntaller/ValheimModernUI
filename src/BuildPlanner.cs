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
    private static BuildPlanner active;

    private readonly List<BuildUiPieceButton> pieceButtons = new();
    private readonly Dictionary<BuildUiPieceButton, GoldFrame> highlights = new();
    private readonly Hud hud;
    private readonly RecipePins pins;
    private readonly Artwork art;
    private readonly TMP_FontAsset font;
    private readonly MenuStyle style;
    private readonly RectTransform bar, ui, panel;
    private readonly Vector2 originalPosition;
    private readonly Vector3 originalScale;
    private readonly TextMeshProUGUI hint, empty;
    private readonly JournalScroll list;
    private readonly List<PinRow> rows = new();
    private int revision = -1;
    private float nextStock;
    private bool open;
    private Piece reveal;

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
        RestyleCatalog();

        var backdrop = ItemUi.Image(bar, "NewUI_BuildPlanner", art["panel"]);
        backdrop.raycastTarget = true;
        panel = backdrop.rectTransform;
        panel.anchorMin = Vector2.zero;
        panel.anchorMax = Vector2.up;
        panel.offsetMin = new Vector2(-Gap - Width, 0);
        panel.offsetMax = new Vector2(-Gap, 0);
        var title = JournalUi.Label(panel, "Title", HudStyle.BrandFont(font),
            MenuStyle.Translate("Pinned buildings", "Закреплённые постройки"), 21, ItemUi.Accent);
        CraftingMenu.Put(title.rectTransform, 14, 8, 12, 30);
        hint = MenuStyle.Label(panel, "PinShortcut", font, "", 15, ItemUi.Ink);
        hint.enableAutoSizing = true;
        hint.fontSizeMin = 12;
        hint.fontSizeMax = 15;
        CraftingMenu.Put(hint.rectTransform, 14, 38, 12, 38);
        empty = JournalUi.Label(panel, "Empty", font,
            MenuStyle.Translate("No pinned buildings", "Нет закреплённых построек"), 15, ItemUi.Muted);
        CraftingMenu.Put(empty.rectTransform, 14, 90, 12, 26);
        list = new JournalScroll(panel, art, "PinnedBuildings");
        ItemUi.Stretch(list.Root, new Vector2(10, 12), new Vector2(-6, -80));
        panel.gameObject.SetActive(false);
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
            active = this;
            panel.gameObject.SetActive(true);
            string key = Localization.instance.GetBoundKeyString("Run", true);
            hint.text = MenuStyle.Translate($"<color=#E1BB74>{key} + LMB</color>  Pin building",
                $"<color=#E1BB74>{key} + ЛКМ</color>  Закрепить постройку");
            revision = -1;
        }
        float extra = Gap + Width;
        float scale = Mathf.Min(1, Mathf.Min((ui.rect.width - 30) / Mathf.Max(1, bar.rect.width + extra),
            (ui.rect.height - 30) / Mathf.Max(1, bar.rect.height)));
        scale = Mathf.Max(0.1f, scale);
        var position = originalPosition + Vector2.right * extra * originalScale.x * scale * 0.5f;
        if (bar.anchoredPosition != position) bar.anchoredPosition = position;
        var localScale = originalScale * scale;
        if (bar.localScale != localScale) bar.localScale = localScale;

        if (revision != pins.Revision || reveal)
        {
            revision = pins.Revision;
            int used = 0;
            float top = 0;
            RectTransform target = null;
            for (int i = pins.Ids.Count - 1; i >= 0; i--)
            {
                var value = pins.BuildPiece(i);
                if (!value) continue;
                if (rows.Count == used) rows.Add(new PinRow(this));
                var row = rows[used++];
                top += row.Bind(value, top);
                if (value == reveal) target = row.Root;
            }
            for (int i = used; i < rows.Count; i++) rows[i].Root.gameObject.SetActive(false);
            empty.enabled = used == 0;
            list.SetHeight(top);
            if (target) list.EnsureVisible(target);
            reveal = null;
            nextStock = 0;
        }
        if (Time.unscaledTime >= nextStock)
        {
            nextStock = Time.unscaledTime + 0.15f;
            HighlightPieces();
            foreach (var row in rows)
                if (row.Root.gameObject.activeSelf) row.DrawStock(player.GetInventory());
        }
    }

    private bool CanEdit => open && ui && ui.gameObject.activeInHierarchy &&
        !Menu.IsVisible() && !Console.IsVisible() && !UnifiedPopup.IsVisible();

    [HarmonyPatch(typeof(BuildUiPieceButton), "OnClickButton")]
    private static class PinClick
    {
        private static bool Prefix(BuildUiPieceButton __instance)
        {
            var planner = active;
            if (planner == null || !planner.CanEdit || !__instance.transform.IsChildOf(planner.ui) ||
                !ZInput.GetButton("Run") || !RecipePins.CanPin(__instance.Piece)) return true;

            var piece = __instance.Piece;
            if (planner.pins.BuildCount(piece) == 0) planner.pins.SetBuild(piece, 1, false);
            planner.reveal = piece;
            return false;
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

    private sealed class PinRow
    {
        internal readonly RectTransform Root;
        private readonly BuildPlanner owner;
        private readonly Image icon, infinity;
        private readonly TextMeshProUGUI name, count;
        private readonly Button fewer, more, mode;
        private readonly List<MaterialRow> costs = new();
        private Piece piece;
        private int quantity;

        internal PinRow(BuildPlanner owner)
        {
            this.owner = owner;
            Root = ItemUi.Image(owner.list.Content, "BuildPin", owner.art["slot"]).rectTransform;
            icon = JournalUi.Icon(Root, "Icon");
            ItemUi.TopLeft(icon.rectTransform, 8, 6, 32, 32);
            name = JournalUi.Label(Root, "Name", owner.font, "", 16, ItemUi.Ink);
            CraftingMenu.Put(name.rectTransform, 46, 6, 44, 32);
            Button MakeButton(string id, string caption, Action click, float x, float y, float width)
            {
                var button = MenuStyle.Button(Root, owner.art, owner.font, caption, click, out var label, 17);
                label.font = owner.font;
                button.name = id;
                ItemUi.TopLeft((RectTransform)button.transform, x, y, width, 28);
                return button;
            }
            MakeButton("RemoveBuildPin", "×", () =>
            {
                if (owner.CanEdit && piece) owner.pins.RemoveBuild(piece);
            }, 246, 8, 30);
            fewer = MakeButton("FewerPieces", "−", () => Change(-1), 8, 43, 36);
            more = MakeButton("MorePieces", "+", () => Change(1), 120, 43, 36);
            count = MenuStyle.Label(Root, "Quantity", owner.font, "", 16, ItemUi.Accent, TextAlignmentOptions.Center);
            mode = MakeButton("BuildPinMode", "", () =>
            {
                if (owner.CanEdit && piece) owner.pins.TogglePermanent(RecipePins.BuildId(piece));
            }, 218, 43, 58);
            infinity = ItemUi.Image(mode.transform, "Permanent", owner.art.UiKit("icon-infinity"));
            HudStyle.Center(infinity.rectTransform, 0, 0, 22, 22);
        }

        private void Change(int step)
        {
            if (!owner.CanEdit || !piece || owner.pins.IsPermanent(piece)) return;
            if (ZInput.GetButton("Run")) step *= 10;
            owner.pins.SetBuild(piece, owner.pins.BuildCount(piece) + step, false);
        }

        internal float Bind(Piece value, float top)
        {
            piece = value;
            Root.gameObject.SetActive(true);
            JournalUi.Show(icon, piece.m_icon);
            name.text = JournalUi.Local(piece.m_name);
            bool permanent = owner.pins.IsPermanent(piece);
            quantity = permanent ? 1 : owner.pins.BuildCount(piece);
            fewer.gameObject.SetActive(!permanent);
            more.gameObject.SetActive(!permanent);
            fewer.interactable = quantity > 1;
            more.interactable = quantity < RecipePins.MaxBuildCopies;
            ItemUi.TopLeft(count.rectTransform, permanent ? 8 : 44, 43, permanent ? 202 : 76, 28);
            count.text = permanent ? MenuStyle.Translate("Keep pinned", "Не откреплять") : quantity.ToString();
            infinity.color = permanent ? ItemUi.Accent : ItemUi.Muted;
            ((Image)mode.targetGraphic).sprite = owner.art[permanent ? "selected" : "button"];
            int used = 0;
            foreach (var cost in piece.m_resources ?? Array.Empty<Piece.Requirement>())
            {
                if (!RecipePins.IsBuildMaterial(cost)) continue;
                if (costs.Count == used) costs.Add(new MaterialRow(Root, owner.art, owner.font, 26));
                costs[used].Bind(cost, used, 78);
                used++;
            }
            for (int i = used; i < costs.Count; i++) costs[i].Root.gameObject.SetActive(false);
            float height = 82 + used * 30;
            CraftingMenu.Put(Root, 0, top, 0, height);
            return height + 6;
        }

        internal void DrawStock(Inventory inventory)
        {
            foreach (var row in costs)
                if (row.Root.gameObject.activeSelf) row.Draw(inventory, quantity);
        }
    }

    private void Close()
    {
        if (active == this) active = null;
        reveal = null;
        open = false;
        if (bar)
        {
            bar.anchoredPosition = originalPosition;
            bar.localScale = originalScale;
        }
        if (panel) panel.gameObject.SetActive(false);
    }

    public void Dispose()
    {
        Close();
        foreach (var frame in highlights.Values) if (frame) ItemUi.Destroy(frame.rectTransform);
        style.Dispose();
        ItemUi.Destroy(panel);
    }

    internal sealed class MaterialRow
    {
        private Piece.Requirement requirement;
        private readonly float height;
        private int lastHave, lastNeed;
        private readonly Image icon;
        private readonly TextMeshProUGUI name, count;
        internal readonly RectTransform Root;

        internal MaterialRow(Transform parent, Artwork art, TMP_FontAsset font, float height = 38)
        {
            this.height = height;
            Root = ItemUi.Image(parent, "BuildingMaterial", art["slot"]).rectTransform;
            icon = JournalUi.Icon(Root, "Icon");
            float size = Mathf.Min(28, height - 4);
            ItemUi.TopLeft(icon.rectTransform, 6, (height - size) / 2, size, size);
            name = MenuStyle.Label(Root, "MaterialName", font, "", 15, ItemUi.Ink);
            name.richText = false;
            name.textWrappingMode = TextWrappingModes.NoWrap;
            CraftingMenu.Put(name.rectTransform, size + 12, 0, 76, height);
            count = MenuStyle.Label(Root, "CarriedRequired", font, "", 15, ItemUi.Accent, TextAlignmentOptions.MidlineRight);
            count.textWrappingMode = TextWrappingModes.NoWrap;
            CraftingMenu.Put(count.rectTransform, 40, 0, 7, height);
        }

        internal void Bind(Piece.Requirement cost, int index, float offset = 0)
        {
            Root.gameObject.SetActive(true);
            requirement = cost;
            lastHave = -1;
            JournalUi.Show(icon, cost.m_resItem.m_itemData.GetIcon());
            name.text = JournalUi.Local(cost.m_resItem.m_itemData.m_shared.m_name);
            CraftingMenu.Put(Root, 0, offset + index * (height + 4), 0, height);
        }

        internal void Draw(Inventory inventory, int quantity)
        {
            int need = requirement.m_amount * quantity;
            int have = inventory.CountItems(requirement.m_resItem.m_itemData.m_shared.m_name, -1, true);
            if (lastHave == have && lastNeed == need) return;
            lastHave = have;
            lastNeed = need;
            count.text = $"{have}/{need}";
            count.color = have >= need ? ItemUi.Accent : new Color32(245, 139, 126, 255);
        }
    }
}
