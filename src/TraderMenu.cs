using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

// Keep StoreGui active for distance checks, gamepad navigation, purchases (including
// player-key upgrades) and single-stack sales. Its generated buttons own selection.
internal sealed class TraderMenu : IDisposable
{
    private const float Width = 480, Height = 604, Step = 56;
    private static readonly AccessTools.FieldRef<StoreGui, Trader> Merchant =
        AccessTools.FieldRefAccess<StoreGui, Trader>("m_trader");
    private static readonly AccessTools.FieldRef<StoreGui, List<GameObject>> Stock =
        AccessTools.FieldRefAccess<StoreGui, List<GameObject>>("m_itemList");
    private static readonly AccessTools.FieldRef<StoreGui, Trader.TradeItem> Selected =
        AccessTools.FieldRefAccess<StoreGui, Trader.TradeItem>("m_selectedItem");
    private static readonly Func<StoreGui, ItemDrop.ItemData> Sellable =
        AccessTools.MethodDelegate<Func<StoreGui, ItemDrop.ItemData>>(AccessTools.Method(typeof(StoreGui), "GetSellableItem"));
    private static readonly Action<StoreGui> FillList =
        AccessTools.MethodDelegate<Action<StoreGui>>(AccessTools.Method(typeof(StoreGui), "FillList"));

    private sealed class Row
    {
        internal Trader.TradeItem Offer;
        internal ItemDrop.ItemData Item;
        internal RectTransform Rect;
        internal GoldFrame Selection;
        internal string Title, Description;
    }

    private readonly Artwork art;
    private readonly TMP_FontAsset font;
    private readonly List<Row> rows = new();
    private readonly List<ItemDrop.ItemData> valuables = new();
    private StoreGui gui;
    private Canvas canvas;
    private HiddenGraphics original;
    private RectTransform panel;
    private JournalScroll list;
    private ItemTooltip tooltip;
    private TMP_Text balance, sellLabel, hint;
    private Button buy, sell;
    private UITooltip buyTip;
    private GameObject first;
    private Trader.TradeItem selection;
    private bool sellingAll;

    internal RectTransform Panel => panel;

    internal TraderMenu(Artwork art, TMP_FontAsset font)
    {
        this.art = art;
        this.font = font;
    }

    internal void Refresh(bool covered)
    {
        var store = StoreGui.instance;
        if (!store || !store.m_rootPanel || !store.m_rootPanel.activeInHierarchy || !Player.m_localPlayer || !Merchant(store))
        {
            if (gui || panel) Dispose();
            return;
        }
        if (gui != store || !panel)
        {
            Dispose();
            Open(store);
        }
        if (panel.gameObject.activeSelf == covered) panel.gameObject.SetActive(!covered);
        if (covered)
        {
            tooltip.Clear();
            return;
        }

        var bounds = ((RectTransform)canvas.transform).rect;
        float scale = Mathf.Clamp01(Mathf.Min((bounds.width - 32) / Width, (bounds.height - 148) / Height));
        if (panel.localScale.x != scale) panel.localScale = Vector3.one * scale;
        var stock = Stock(gui);
        // FillList replaces all native rows after each trade, even at equal item count.
        if (rows.Count != stock.Count || stock.Count > 0 && first != stock[0])
            Populate(stock);
        balance.text = gui.m_coinText.text;
        buy.interactable = gui.m_buyButton.IsInteractable();
        sell.interactable = gui.m_sellButton.IsInteractable();
        bool shift = CraftingRepair.ShiftHeld;
        if (sellingAll != shift)
        {
            sellingAll = shift;
            sellLabel.text = shift ? MenuStyle.Translate("Sell all", "Продать всё") : MenuStyle.Translate("Sell", "Продать");
            hint.color = shift ? ItemUi.Accent : ItemUi.Muted;
        }
        RefreshHover();
    }

    private void Open(StoreGui store)
    {
        gui = store;
        canvas = gui.m_rootPanel.GetComponentInParent<Canvas>().rootCanvas;
        original = new HiddenGraphics(gui.m_rootPanel);
        original.SetRaycasts(false);
        var plate = ItemUi.Image(canvas.transform, "NewUI_Trader", art["panel"]);
        plate.raycastTarget = true;
        panel = plate.rectTransform;
        HudStyle.Center(panel, 0, 0, Width, Height);
        tooltip = new ItemTooltip(canvas, art, font);
        var title = JournalUi.Label(panel, "Trader", HudStyle.BrandFont(font), JournalUi.Local(Merchant(gui).m_name), 26, ItemUi.Accent);
        ItemUi.TopLeft(title.rectTransform, 20, 12, 300, 38);
        balance = MenuStyle.Label(panel, "Balance", font, "", 20, ItemUi.Ink, TextAlignmentOptions.MidlineRight);
        ItemUi.TopLeft(balance.rectTransform, 324, 12, 100, 38);
        Coin(panel, 432, 17, 28);
        Rule(56);
        list = new JournalScroll(panel, art, "Offers");
        ItemUi.TopLeft(list.Root, 20, 68, 440, Step * 8);
        Rule(524);
        buy = ActionButton("Buy", 120, MenuStyle.Translate("Buy", "Купить"), () =>
        {
            if (CanTrade() && gui.m_buyButton.IsInteractable()) gui.m_buyButton.onClick.Invoke();
        }, out _);
        buyTip = gui.m_buyButton.GetComponent<UITooltip>();
        sellingAll = false;
        sell = ActionButton("Sell", 360, MenuStyle.Translate("Sell", "Продать"), Sell, out sellLabel);
        hint = MenuStyle.Label(panel, "ShiftHint", font, MenuStyle.Translate("Shift + click to sell all", "Shift + клик — продать всё"),
            14, ItemUi.Muted, TextAlignmentOptions.Center);
        ItemUi.TopLeft(hint.rectTransform, 250, 570, 220, 22);
    }

    private void Coin(Transform parent, float x, float y, float size)
    {
        var icon = JournalUi.Icon(parent, "Coins");
        icon.sprite = gui.m_coinPrefab.m_itemData.GetIcon();
        ItemUi.TopLeft(icon.rectTransform, x, y, size, size);
    }

    private void Rule(float y)
    {
        var line = ItemUi.Image(panel, "Rule", art["meter-fill"]);
        line.color = MenuStyle.Edge;
        ItemUi.TopLeft(line.rectTransform, 20, y, Width - 40, 2);
    }

    private Button ActionButton(string name, float x, string text, Action action, out TMP_Text label)
    {
        var rect = ItemUi.Rect(panel, name);
        HudStyle.Center(rect, x - Width / 2, Height / 2 - 552, 160, 36);
        var button = rect.gameObject.AddComponent<Button>();
        label = MenuStyle.Label(rect, "Label", HudStyle.BrandFont(font), text, 19, ItemUi.Ink, TextAlignmentOptions.Center);
        label.gameObject.AddComponent<LayoutElement>().minWidth = 116;
        UIKitButton.Long(button, art, label);
        button.onClick.AddListener(() => action());
        return button;
    }

    private bool CanTrade() => gui && gui.m_rootPanel.activeInHierarchy && Merchant(gui) && Player.m_localPlayer;

    private void Populate(List<GameObject> stock)
    {
        var offers = Merchant(gui).GetAvailableItems();
        first = stock.Count > 0 ? stock[0] : null;
        JournalUi.Clear(list.Content);
        rows.Clear();
        selection = null;
        int coins = Player.m_localPlayer.GetInventory().CountItems(gui.m_coinPrefab.m_itemData.m_shared.m_name, -1, true);
        for (int i = 0; i < stock.Count; i++)
        {
            var native = stock[i].GetComponent<Button>();
            var offer = i < offers.Count ? offers[i] : null;
            var face = ItemUi.Image(list.Content, "Offer", art["slot"]);
            ItemUi.TopLeft(face.rectTransform, 0, i * Step, 426, 52);
            face.raycastTarget = true;
            var button = face.gameObject.AddComponent<Button>();
            button.targetGraphic = face;
            button.colors = MenuStyle.Palette;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() =>
            {
                if (CanTrade() && native && native.IsInteractable()) native.onClick.Invoke();
            });
            var row = new Row
            {
                Rect = face.rectTransform, Offer = offer, Selection = GoldFrame.Create(face.transform, false),
                Title = native.transform.Find("name").GetComponent<TMP_Text>().text,
                Description = native.GetComponent<UITooltip>().m_text
            };
            row.Selection.enabled = false;
            if (offer?.m_prefab && string.IsNullOrEmpty(offer.m_tooltip))
            {
                row.Item = offer.m_prefab.m_itemData.Clone();
                row.Item.m_stack = Mathf.Clamp(offer.m_stack, 1, row.Item.m_shared.m_maxStackSize);
            }
            rows.Add(row);
            var icon = JournalUi.Icon(face.transform, "Icon");
            JournalUi.Show(icon, native.transform.Find("icon").GetComponent<Image>().sprite);
            ItemUi.TopLeft(icon.rectTransform, 8, 5, 42, 42);
            bool affordable = offer != null && coins >= offer.m_price;
            var name = JournalUi.Label(face.transform, "Name", font, row.Title, 17, affordable ? ItemUi.Ink : ItemUi.Muted);
            ItemUi.TopLeft(name.rectTransform, 60, 0, 254, 52);
            var price = MenuStyle.Label(face.transform, "Price", font, offer?.m_price.ToString() ?? "", 17,
                affordable ? ItemUi.Accent : ItemUi.Warning, TextAlignmentOptions.MidlineRight);
            ItemUi.TopLeft(price.rectTransform, 316, 0, 60, 52);
            Coin(face.transform, 382, 14, 24);
        }
        list.SetHeight(rows.Count * Step);
    }

    private void RefreshHover()
    {
        Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        Vector2 pointer = ZInput.pointerPosition;
        bool gamepad = ZInput.IsExclusiveGamepadActive();
        bool Over(RectTransform rect) => RectTransformUtility.RectangleContainsScreenPoint(rect, pointer, camera);
        bool overList = !gamepad && Over(list.Scroll.viewport);
        Row hover = null;
        var selected = Selected(gui);
        foreach (var row in rows)
        {
            bool active = selected != null && row.Offer == selected;
            if (selection != selected)
            {
                row.Selection.enabled = active;
                if (active) list.EnsureVisible(row.Rect);
            }
            if (gamepad ? active : overList && Over(row.Rect)) hover = row;
        }
        selection = selected;
        if (hover != null)
        {
            // Dock beside the list when there is room, keeping the price and actions visible.
            if (gamepad || ((RectTransform)canvas.transform).rect.width >= Width + 2 * (ItemTooltip.MaxWidth + 30))
                pointer = RectTransformUtility.WorldToScreenPoint(camera, panel.TransformPoint(panel.rect.max));
            if (hover.Item != null)
                tooltip.RefreshItem(hover.Item, "", pointer);
            else
                tooltip.RefreshInfo(hover.Offer?.m_icon, hover.Title, hover.Description, "", pointer);
        }
        else if (Over((RectTransform)buy.transform) && buyTip && !string.IsNullOrEmpty(buyTip.m_text))
            tooltip.RefreshInfo(null, MenuStyle.Translate("Buy", "Купить"), buyTip.m_text, "", pointer);
        else if (sell.interactable && Over((RectTransform)sell.transform))
        {
            if (sellingAll)
                tooltip.RefreshInfo(gui.m_coinPrefab.m_itemData.GetIcon(), sellLabel.text, MenuStyle.Translate(
                    "Sell all valuables in unlocked slots. Equipped and quest items are kept.",
                    "Продать все ценности из незаблокированных ячеек. Экипировка и квестовые предметы останутся."), "", pointer);
            else tooltip.RefreshItem(Sellable(gui), hint.text, pointer);
        }
        else tooltip.Clear();
    }

    private void Sell()
    {
        if (!CanTrade() || !gui.m_sellButton.IsInteractable()) return;
        if (!CraftingRepair.ShiftHeld)
        {
            gui.m_sellButton.onClick.Invoke();
            return;
        }

        // As with Shift-repair, refresh the list and play effects once for the batch.
        var player = Player.m_localPlayer;
        var inventory = player.GetInventory();
        var coin = gui.m_coinPrefab.m_itemData;
        valuables.Clear();
        inventory.GetValuableItems(valuables);
        long earned = 0;
        foreach (var item in valuables)
        {
            if (item.m_shared.m_name == coin.m_shared.m_name || item.m_equipped || item.m_shared.m_questItem ||
                InventorySlotLocks.Current?.IsLocked(inventory, item.m_gridPos) == true) continue;
            // Removing a backpack stack frees exactly one slot for the payout.
            long amount = (long)item.m_shared.m_value * item.m_stack;
            int space = item.m_gridPos.y == EquipmentInventory.QuickRow(inventory) ? 0 : coin.m_shared.m_maxStackSize;
            if (amount <= 0 || amount > int.MaxValue || amount > space && !inventory.CanAddItem(coin, (int)amount - space))
                continue;
            bool cheated = inventory.ItemCheated(item.m_shared.m_name, -1, true);
            if (!inventory.RemoveItem(item)) continue;
            if (inventory.AddItem(gui.m_coinPrefab.name, (int)amount, coin.m_quality, coin.m_variant, 0, "", cheated, false) == null)
            {
                inventory.AddItem(item);
                break;
            }
            earned += amount;
        }
        valuables.Clear();
        if (earned == 0)
        {
            player.Message(MessageHud.MessageType.Center, MenuStyle.Translate("Nothing to sell", "Нечего продать"));
            return;
        }
        gui.m_sellEffects.Create(gui.transform.position, Quaternion.identity);
        Merchant(gui).OnSold();
        player.Message(MessageHud.MessageType.TopLeft, MenuStyle.Translate($"Valuables sold for {earned} coins", $"Выручено монет: {earned}"),
            0, coin.GetIcon());
        FillList(gui);
    }

    public void Dispose()
    {
        original?.Restore();
        original = null;
        tooltip?.Dispose();
        tooltip = null;
        ItemUi.Destroy(panel);
        panel = null;
        gui = null;
        rows.Clear();
        first = null;
        selection = null;
    }
}
