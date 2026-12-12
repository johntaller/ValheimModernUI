using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class PlayersPage
{
    private const float RowGap = 8;
    private readonly OnlinePlayers players;
    private readonly RectTransform list, viewport;
    private readonly Canvas canvas;
    private readonly Artwork art;
    private readonly TMP_FontAsset font;
    private readonly GameObject tooltipPrefab;
    private readonly TextMeshProUGUI empty;
    private readonly List<Row> rows = new();
    private readonly List<RaycastResult> hits = new();
    private PointerEventData pointer;
    private float nextRefresh;

    internal RectTransform Root { get; }

    internal PlayersPage(Transform parent, InventoryGui gui, OnlinePlayers players, Artwork art, TMP_FontAsset font)
    {
        this.players = players;
        this.art = art;
        this.font = font;
        if (gui.m_repairButton && gui.m_repairButton.TryGetComponent<UITooltip>(out var tip))
            tooltipPrefab = tip.m_tooltipPrefab;
        Root = ItemUi.Rect(parent, "Players");
        canvas = Root.GetComponentInParent<Canvas>();
        ItemUi.Stretch(Root, Vector2.zero, Vector2.zero);
        var scroll = Root.gameObject.AddComponent<WheelScrollRect>();
        viewport = ItemUi.Rect(Root, "Viewport");
        ItemUi.Stretch(viewport, Vector2.zero, new Vector2(-14, 0));
        viewport.gameObject.AddComponent<RectMask2D>();
        var input = ItemUi.Image(viewport, "ScrollInput");
        input.color = Color.clear;
        input.raycastTarget = true;
        ItemUi.Stretch(input.rectTransform, Vector2.zero, Vector2.zero);
        list = ItemUi.Rect(viewport, "Rows");
        list.anchorMin = Vector2.up;
        list.anchorMax = Vector2.one;
        list.pivot = Vector2.up;
        scroll.viewport = viewport;
        scroll.content = list;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 34;
        var rail = HudStyle.Scrollbar(Root, art, "Scrollbar");
        var railRect = (RectTransform)rail.transform;
        railRect.anchorMin = Vector2.right;
        railRect.anchorMax = Vector2.one;
        railRect.offsetMin = new Vector2(-8, 0);
        railRect.offsetMax = Vector2.zero;
        scroll.verticalScrollbar = rail;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        empty = MenuStyle.Label(list, "Empty", font, MenuStyle.Translate("No other players online. This list shows players with Valheim Modern UI only.", "Других игроков онлайн нет. Здесь отображаются только игроки с Valheim Modern UI."),
            16, ItemUi.Muted, TextAlignmentOptions.Center);
        empty.textWrappingMode = TextWrappingModes.Normal;
        CraftingMenu.Put(empty.rectTransform, 4, 0, 4, 60);
        Root.gameObject.SetActive(false);
    }

    internal bool ShowTip(VitalsTips tips, Vector2 screen)
    {
        var eventSystem = EventSystem.current;
        if (!Root.gameObject.activeInHierarchy || !canvas || !eventSystem) return false;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (!RectTransformUtility.RectangleContainsScreenPoint(viewport, screen, camera)) return false;
        pointer ??= new PointerEventData(eventSystem);
        pointer.position = screen;
        eventSystem.RaycastAll(pointer, hits);
        // The first hit respects the viewport mask and any UI covering the card.
        bool shown = hits.Count > 0 && hits[0].gameObject.TryGetComponent<PlayerEffectHover>(out var hover)
            && hover.Show(tips, canvas.rootCanvas, screen);
        hits.Clear();
        return shown;
    }

    internal void Refresh()
    {
        if (!Root.gameObject.activeInHierarchy || Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + 0.3f;
        var peers = players.Peers;
        int count = 0;
        float top = 0;
        // The player's own card comes first.
        if (players.Self != null) top = Fill(count++, players.Self, top);
        float afterSelf = top;
        foreach (var peer in peers) top = Fill(count++, peer, top);
        for (int i = count; i < rows.Count; i++) rows[i].Rect.gameObject.SetActive(false);
        empty.enabled = peers.Count == 0;
        if (empty.enabled) CraftingMenu.Put(empty.rectTransform, 4, afterSelf + 8, 4, 60);
        list.sizeDelta = new Vector2(0, top + (empty.enabled ? 70 : 0));
    }

    // Cards grow with the effect grid.
    private float Fill(int index, OnlinePlayers.Peer peer, float top)
    {
        if (index == rows.Count) rows.Add(new Row(list, art, font, players, tooltipPrefab));
        float height = rows[index].Refresh(peer, list.rect.width);
        CraftingMenu.Put(rows[index].Rect, 0, top, 0, height);
        return top + height + RowGap;
    }

    private static UITooltip Tooltip(GameObject target, GameObject prefab)
    {
        if (!prefab) return null;
        var tip = target.AddComponent<UITooltip>();
        tip.m_tooltipPrefab = prefab;
        tip.m_topic = tip.m_text = "";
        return tip;
    }

    private sealed class Row
    {
        private const float Padding = 10, PortraitSize = 100, ContentLeft = 122;
        private const float PortraitTop = 34, PowerTop = PortraitTop + PortraitSize + 4;
        private const float HeaderHeight = 30, ButtonSize = 30, ButtonStep = 34;
        private static readonly Color32 HealthColor = new(150, 48, 46, 255);
        private static readonly Color32 EitrColor = new(101, 58, 151, 255);
        private static readonly Color32 StaminaColor = new(111, 82, 25, 255);
        private readonly TextMeshProUGUI name, self, level, location, armor, skill, retakeLabel;
        private readonly Button map, pin;
        private readonly Image pinIcon;
        private readonly PortraitRetakeButton retake;
        private readonly RawImage portrait;
        private readonly Image silhouette, well;
        private readonly UITooltip nameTip, mapTip, pinTip;
        private readonly Meter health, eitr, stamina;
        private readonly EffectCell powerCell;
        private readonly List<EffectCell> cells = new();
        private readonly List<PlayerCardSync.Effect> effects = new();
        private readonly OnlinePlayers players;
        private readonly Artwork art;
        private readonly TMP_FontAsset font;
        private readonly GameObject tooltipPrefab;
        private OnlinePlayers.Peer peer;
        private float nameWidth;
        internal readonly RectTransform Rect;

        internal Row(RectTransform parent, Artwork art, TMP_FontAsset font, OnlinePlayers players, GameObject tooltipPrefab)
        {
            this.players = players;
            this.art = art;
            this.font = font;
            this.tooltipPrefab = tooltipPrefab;
            Rect = ItemUi.Image(parent, "PlayerCard", art["slot"]).rectTransform;

            var badge = ItemUi.Image(Rect, "LevelBadge", art["button"]);
            ItemUi.TopLeft(badge.rectTransform, Padding, Padding, PortraitSize, 22);
            level = MenuStyle.Label(badge.transform, "Level", HudStyle.BrandFont(font), "", 16, ItemUi.Accent,
                TextAlignmentOptions.Center);
            ItemUi.Stretch(level.rectTransform, Vector2.zero, Vector2.zero);
            well = ItemUi.Image(Rect, "PortraitWell", art["slot"]);
            ItemUi.TopLeft(well.rectTransform, Padding, PortraitTop, PortraitSize, PortraitSize);
            silhouette = ItemUi.Image(well.transform, "PortraitPlaceholder", art["player-portrait"]);
            silhouette.color = ItemUi.Muted;
            ItemUi.Stretch(silhouette.rectTransform, Vector2.one * 12, -Vector2.one * 12);
            portrait = ItemUi.Rect(well.transform, "Portrait").gameObject.AddComponent<RawImage>();
            portrait.raycastTarget = false;
            ItemUi.Stretch(portrait.rectTransform, Vector2.one * 2, -Vector2.one * 2);

            var overlay = ItemUi.Image(well.transform, "RetakePhoto", art["button"]);
            overlay.rectTransform.anchorMin = Vector2.zero;
            overlay.rectTransform.anchorMax = Vector2.right;
            overlay.rectTransform.offsetMin = new Vector2(2, 2);
            overlay.rectTransform.offsetMax = new Vector2(-2, 28);
            retakeLabel = MenuStyle.Label(overlay.transform, "Label", font, "", 12, ItemUi.Ink, TextAlignmentOptions.Center);
            ItemUi.Stretch(retakeLabel.rectTransform, Vector2.one * 2, -Vector2.one * 2);
            retake = well.gameObject.AddComponent<PortraitRetakeButton>();
            retake.targetGraphic = well;
            retake.colors = MenuStyle.Palette;
            retake.onClick.AddListener(players.Cards.Retake);
            retake.Overlay = overlay.gameObject;
            retake.Overlay.SetActive(false);
            powerCell = new EffectCell(Rect, art, font);
            powerCell.Entry.Rect.name = "GuardianPower";

            name = MenuStyle.Label(Rect, "Name", HudStyle.DisplayFont(font), "", 22, ItemUi.Ink);
            name.richText = name.parseCtrlCharacters = false;
            name.textWrappingMode = TextWrappingModes.NoWrap;
            nameTip = Tooltip(name.gameObject, tooltipPrefab);
            self = MenuStyle.Label(Rect, "Self", font, "", 13, ItemUi.Accent);
            location = MenuStyle.Label(Rect, "Location", font, "", 14, ItemUi.Accent, TextAlignmentOptions.MidlineRight);
            location.textWrappingMode = TextWrappingModes.NoWrap;
            map = IconButton("ShowOnMap", art["locate-player"], () => MapHud.OpenAtPlayer(peer), out _);
            mapTip = Tooltip(map.gameObject, tooltipPrefab);
            pin = IconButton("PinPlayer", art["pin-player"], () => players.TogglePin(peer.Key), out pinIcon);
            pinTip = Tooltip(pin.gameObject, tooltipPrefab);

            armor = MenuStyle.Label(Rect, "Armor", font, "", 14, ItemUi.Ink);
            skill = MenuStyle.Label(Rect, "BestSkill", font, "", 14, ItemUi.Muted);
            skill.textWrappingMode = TextWrappingModes.NoWrap;
            health = new Meter(Rect, art, font, "Health", "Здоровье", HealthColor, tooltipPrefab);
            eitr = new Meter(Rect, art, font, "Eitr", "Эйтр", EitrColor, tooltipPrefab);
            stamina = new Meter(Rect, art, font, "Stamina", "Выносливость", StaminaColor, tooltipPrefab);
        }

        private Button IconButton(string id, Sprite sprite, Action click, out Image glyph)
        {
            var plate = ItemUi.Image(Rect, id, art["button"]);
            plate.raycastTarget = true;
            var button = plate.gameObject.AddComponent<Button>();
            button.targetGraphic = plate;
            button.colors = MenuStyle.Palette;
            button.onClick.AddListener(() => click());
            glyph = ItemUi.Image(plate.transform, "Icon", sprite);
            ItemUi.Stretch(glyph.rectTransform, Vector2.one * 5, -Vector2.one * 5);
            return button;
        }

        internal float Refresh(OnlinePlayers.Peer player, float width)
        {
            peer = player;
            Rect.gameObject.SetActive(true);
            float contentWidth = width - ContentLeft - Padding;
            DrawHeader(player, contentWidth);
            level.text = MenuStyle.Translate("LVL ", "УР. ") + PlayerCardSync.CharacterLevel(player.TotalLevel);
            portrait.texture = player.Portrait;
            portrait.enabled = player.Portrait;
            portrait.color = player.Dead ? new Color32(115, 110, 110, 255) : Color.white;
            silhouette.enabled = !portrait.enabled;

            retake.enabled = well.raycastTarget = player.IsSelf;
            retake.interactable = !players.Cards.Capturing;
            retakeLabel.text = retake.interactable
                ? MenuStyle.Translate("Retake photo", "Переснять фото")
                : MenuStyle.Translate("Taking photo…", "Снимаю фото…");

            armor.text = MenuStyle.Translate("Armor ", "Броня ") + player.Armor.ToString("0.#");
            float armorWidth = Mathf.Ceil(armor.GetPreferredValues(armor.text).x) + 4;
            ItemUi.TopLeft(armor.rectTransform, ContentLeft, 42, armorWidth, 20);
            skill.text = player.Skill == Skills.SkillType.None ? ""
                : MenuStyle.Translate("Best skill  ", "Лучший навык  ")
                    + Localization.instance.Localize("$skill_" + player.Skill.ToString().ToLowerInvariant()) + $" {player.SkillLevel:0.#}";
            CraftingMenu.Put(skill.rectTransform, ContentLeft + armorWidth + 12, 42, Padding, 20);

            int effectRows = DrawEffects(player, contentWidth);
            bool hasEitr = player.Eitr.y > 0;
            float meterHeight = hasEitr ? 56 : 37;
            float portraitBottom = powerCell.Entry.Rect.gameObject.activeSelf
                ? PowerTop + powerCell.Entry.Rect.rect.height : PortraitTop + PortraitSize;
            float bars = Mathf.Max(portraitBottom - meterHeight, 64 + effectRows * StatusEffectHud.RowStep);
            health.Draw(bars, 18, player.Health, player.MaxHealth, player.Dead ? MenuStyle.Translate("Dead", "Погиб") : null);
            eitr.Visible = hasEitr;
            if (hasEitr) eitr.Draw(bars + 21, 16, player.Eitr.x, player.Eitr.y);
            stamina.Draw(bars + (hasEitr ? 40 : 21), 16, player.Stamina.x, player.Stamina.y,
                player.IsSelf || player.Stamina.y > 0 ? null : "—");
            return bars + meterHeight + Padding;
        }

        private void DrawHeader(OnlinePlayers.Peer player, float width)
        {
            pin.gameObject.SetActive(!player.IsSelf);
            var pinPlate = (Image)pin.targetGraphic;
            pinPlate.sprite = art[player.Pinned ? "selected" : "button"];
            pinIcon.color = player.Pinned ? ItemUi.Accent : ItemUi.Ink;
            pinIcon.rectTransform.localRotation = Quaternion.Euler(0, 0, player.Pinned ? 0 : -36);
            pinTip?.Set("", player.Pinned
                ? MenuStyle.Translate("Unpin from HUD", "Открепить с экрана")
                : MenuStyle.Translate("Pin to HUD", "Закрепить на экране"), null, Vector2.zero);

            bool mapAvailable = MapHud.CanOpen;
            map.interactable = mapAvailable && player.PublicPosition;
            mapTip?.Set("", !mapAvailable ? MenuStyle.Translate("Map unavailable", "Карта недоступна")
                : !player.PublicPosition ? MenuStyle.Translate("Player is not sharing their position", "Игрок не делится местоположением")
                : MenuStyle.Translate("Show on map", "Показать на карте"), null, Vector2.zero);
            PlaceAction(pin, Padding);
            PlaceAction(map, Padding + (player.IsSelf ? 0 : ButtonStep));

            string distance = player.Distance is float meters ? OnlinePlayers.Meters(meters) : "";
            string biome = OnlinePlayers.BiomeName(player.Biome) ?? "";
            location.text = distance.Length > 0 && biome.Length > 0 ? distance + " · " + biome : distance + biome;
            float actions = player.IsSelf ? ButtonStep : ButtonStep * 2;
            float locationWidth = Mathf.Min(Mathf.Ceil(location.GetPreferredValues(location.text).x) + 2,
                Mathf.Max(0, (width - actions) * 0.45f));
            CraftingMenu.Put(location.rectTransform, ContentLeft + width - actions - locationWidth, Padding,
                Padding + actions, HeaderHeight);

            bool nameChanged = name.text != player.Name;
            if (nameChanged)
            {
                name.text = player.Name;
                nameWidth = name.GetPreferredValues(name.text).x;
            }
            self.enabled = player.IsSelf;
            self.text = MenuStyle.Translate("(YOU)", "(ВЫ)");
            float selfWidth = player.IsSelf ? Mathf.Ceil(self.GetPreferredValues(self.text).x) + 7 : 0;
            float gap = location.text.Length > 0 ? 9 : 0;
            float nameSpace = Mathf.Max(0, width - actions - locationWidth - gap - selfWidth);
            float visibleNameWidth = Mathf.Min(Mathf.Ceil(nameWidth) + 2, nameSpace);
            ItemUi.TopLeft(name.rectTransform, ContentLeft, Padding, visibleNameWidth, HeaderHeight);
            ItemUi.TopLeft(self.rectTransform, ContentLeft + visibleNameWidth + 5, Padding, selfWidth, HeaderHeight);
            bool clipped = nameWidth > nameSpace;
            name.overflowMode = clipped ? HudStyle.ClippedText(name) : TextOverflowModes.Overflow;
            if (nameTip)
            {
                if (clipped && (nameChanged || !nameTip.enabled))
                {
                    // Nicknames are literal text, including any TMP markup or localization tokens.
                    string literal = player.Name.Replace("<", "<noparse><</noparse>").Replace("$", "$\u200B");
                    nameTip.Set("", literal, null, Vector2.zero);
                }
                nameTip.enabled = name.raycastTarget = clipped;
            }
        }

        private static void PlaceAction(Button button, float right)
        {
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
            rect.sizeDelta = new Vector2(ButtonSize, ButtonSize);
            rect.anchoredPosition = new Vector2(-right, -Padding);
        }

        private int DrawEffects(OnlinePlayers.Peer player, float width)
        {
            effects.Clear();
            var power = player.Power;
            foreach (var effect in player.Effects)
                if (effect.Definition && effect.Icon) effects.Add(effect);
            float now = Time.time;
            if (power != null && power.Icon && power.Definition)
                powerCell.Draw(power, true, Padding, PowerTop, now, PortraitSize, player.IsSelf);
            else powerCell.Entry.Hide();

            effects.Sort(CompareEffects);
            int columns = Mathf.Max(1, Mathf.FloorToInt(width / StatusEffectHud.CellStep));
            while (cells.Count < effects.Count) cells.Add(new EffectCell(Rect, art, font));
            for (int i = 0; i < cells.Count; i++)
            {
                if (i >= effects.Count) cells[i].Entry.Hide();
                else cells[i].Draw(effects[i], false, ContentLeft + i % columns * StatusEffectHud.CellStep,
                    64 + i / columns * StatusEffectHud.RowStep, now);
            }
            return (effects.Count + columns - 1) / columns;
        }

        private static int CompareEffects(PlayerCardSync.Effect a, PlayerCardSync.Effect b)
        {
            int harm = StatusEffectHud.IsHarmful(b.Definition).CompareTo(StatusEffectHud.IsHarmful(a.Definition));
            if (harm != 0) return harm;
            float left = a.Remaining < 0 ? float.MaxValue : a.Remaining;
            return left.CompareTo(b.Remaining < 0 ? float.MaxValue : b.Remaining);
        }

        private sealed class EffectCell
        {
            internal readonly StatusEffectHud.Entry Entry;
            private readonly PlayerEffectHover hover;

            internal EffectCell(RectTransform parent, Artwork art, TMP_FontAsset font)
            {
                Entry = new StatusEffectHud.Entry(parent, art, font);
                var hit = Entry.Rect.gameObject.AddComponent<Image>();
                hit.color = Color.clear;
                hit.raycastTarget = true;
                hover = Entry.Rect.gameObject.AddComponent<PlayerEffectHover>();
            }

            internal void Draw(PlayerCardSync.Effect effect, bool cooldown, float x, float y, float now,
                float sideWidth = 0, bool self = false)
            {
                var status = effect.Definition;
                float left = effect.Live && status.m_ttl > 0 ? Mathf.Max(0, status.GetRemaningTime()) : effect.Left;
                bool harmful = !cooldown && StatusEffectHud.IsHarmful(status);
                float duration = cooldown ? status.m_cooldown : status.m_ttl;
                string time = cooldown && left <= 0 ? MenuStyle.Translate("Ready", "Готова")
                    : effect.Live ? status.GetIconText() ?? ""
                    : left >= 0 ? StatusEffect.GetTimeString(Mathf.Ceil(left), false, true) : "";
                float share = duration > 0 && left >= 0 && (!cooldown || left > 0) ? Mathf.Clamp01(left / duration) : -1;
                Entry.Cell(effect.Icon, time, harmful, !cooldown && StatusEffectHud.IsExpiring(left, duration), share, x, y, now, sideWidth);
                hover.Effect = effect;
                hover.IsPower = cooldown;
                hover.IsSelf = self;
            }
        }

        private sealed class Meter
        {
            private readonly RectTransform track;
            private readonly Image fill;
            private readonly TextMeshProUGUI label;

            internal bool Visible { set => track.gameObject.SetActive(value); }

            internal Meter(Transform parent, Artwork art, TMP_FontAsset font, string title, string russian, Color color,
                GameObject tooltipPrefab)
            {
                var frame = ItemUi.Image(parent, title, art["meter-fill"]);
                frame.color = MenuStyle.Edge;
                track = frame.rectTransform;
                var well = ItemUi.Image(track, "Track", art["meter-fill"]);
                well.color = MenuStyle.Dark;
                ItemUi.Stretch(well.rectTransform, Vector2.one, -Vector2.one);
                fill = ItemUi.Image(well.transform, "Fill", art["meter-fill"]);
                fill.color = color;
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Horizontal;
                ItemUi.Stretch(fill.rectTransform, Vector2.zero, Vector2.zero);
                label = MenuStyle.Label(track, "Value", font, "", title == "Health" ? 14 : 12, ItemUi.Ink,
                    TextAlignmentOptions.Center);
                label.fontStyle = FontStyles.Bold;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.overflowMode = TextOverflowModes.Overflow;
                ItemUi.Stretch(label.rectTransform, Vector2.zero, Vector2.zero);
                var tip = Tooltip(frame.gameObject, tooltipPrefab);
                if (!tip) return;
                frame.raycastTarget = true;
                tip.m_text = MenuStyle.Translate(title, russian);
            }

            internal void Draw(float y, float height, float value, float max, string state = null)
            {
                CraftingMenu.Put(track, ContentLeft, y, Padding, height);
                value = Mathf.Clamp(value, 0, max);
                fill.fillAmount = max > 0 && state == null ? value / max : 0;
                label.text = state ?? $"{Mathf.CeilToInt(value)} / {Mathf.CeilToInt(max)}";
            }
        }
    }
}

internal sealed class PlayerEffectHover : MonoBehaviour
{
    internal PlayerCardSync.Effect Effect;
    internal bool IsPower, IsSelf;

    internal bool Show(VitalsTips tips, Canvas canvas, Vector2 screen)
    {
        var status = Effect?.Definition;
        if (!status) return false;
        tips.UseCanvas(canvas);
        if (IsPower)
        {
            if (IsSelf && Player.m_localPlayer) tips.Power(Player.m_localPlayer, screen);
            else tips.Power(status, Effect.Left, false, screen);
        }
        else if (!Effect.Live) tips.Effect(status, Effect.Left, screen);
        else if (Effect.Hash == SEMan.s_statusEffectRested && Player.m_localPlayer)
            tips.Rested(Player.m_localPlayer, screen);
        else tips.Effect(status, screen);
        return true;
    }
}

internal sealed class PortraitRetakeButton : Button
{
    internal GameObject Overlay;
    private bool hovered, focused;

    public override void OnPointerEnter(PointerEventData eventData)
    {
        base.OnPointerEnter(eventData);
        hovered = true;
        UpdateOverlay();
    }

    public override void OnPointerExit(PointerEventData eventData)
    {
        base.OnPointerExit(eventData);
        hovered = false;
        UpdateOverlay();
    }

    public override void OnSelect(BaseEventData eventData)
    {
        base.OnSelect(eventData);
        focused = ZInput.IsExclusiveGamepadActive();
        UpdateOverlay();
    }

    public override void OnDeselect(BaseEventData eventData)
    {
        base.OnDeselect(eventData);
        focused = false;
        UpdateOverlay();
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        hovered = focused = false;
        UpdateOverlay();
    }

    private void UpdateOverlay()
    {
        if (Overlay) Overlay.SetActive(hovered || focused);
    }
}
