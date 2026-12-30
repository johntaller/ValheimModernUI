using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class NotificationHud : IDisposable
{
    private const int MaxMessages = 5;
    internal enum Kind { General, Skill, Pickup, Drop, Item, Building, Biome, Death }
    private static readonly System.Reflection.FieldInfo Unlocks = AccessTools.Field(typeof(MessageHud), "m_unlockMessages");
    private static readonly System.Reflection.FieldInfo Biome = AccessTools.Field(typeof(MessageHud), "m_biomeMsgInstance");
    private readonly RectTransform root;
    private readonly DiscoveryLight glow;
    private readonly SkillLevelUpCard skill;
    private readonly ScreenAnnouncement announcement;
    private readonly Toast[] messages, pickups;
    private readonly DiscoveryStack discoveries;
    private readonly List<Notice> active = new(), gained = new();
    private readonly List<HiddenGraphics> stock = new();
    private readonly Dictionary<GameObject, HiddenGraphics> popups = new();
    private readonly List<GameObject> expiredPopups = new();
    private MessageHud owner;
    private Notice skillNotice, biomeNotice, deathNotice;

    internal NotificationHud(RectTransform parent, Artwork art, TMP_FontAsset font)
    {
        root = ItemUi.Rect(parent, "Notifications");
        ItemUi.Stretch(root, Vector2.zero, Vector2.zero);
        glow = DiscoveryLight.Create(root, false);
        announcement = new ScreenAnnouncement(root, art, font);
        skill = new SkillLevelUpCard(root, art, font);
        messages = CreateToasts(Kind.General, MaxMessages, art, font);
        pickups = CreateToasts(Kind.Pickup, 3, art, font);
        discoveries = new DiscoveryStack(CreateToasts(Kind.Item, DiscoveryStack.Capacity, art, font));
    }

    private Toast[] CreateToasts(Kind kind, int count, Artwork art, TMP_FontAsset font)
    {
        var toasts = new Toast[count];
        for (int i = 0; i < count; i++) toasts[i] = new Toast(root, art, font, kind);
        return toasts;
    }

    internal void Refresh(bool covered, RectTransform centerPanel)
    {
        if (owner != MessageHud.instance)
        {
            Restore();
            active.Clear();
            gained.Clear();
            discoveries.Clear();
            skillNotice = biomeNotice = deathNotice = null;
            owner = MessageHud.instance;
            if (owner)
            {
                HideStock(owner.m_messageText);
                HideStock(owner.m_messageCenterText);
                HideStock(owner.m_messageIcon);
            }
        }
        if (owner)
        {
            foreach (var notice in NativeMessagePatch.Drain(owner)) Add(notice);
            if (Unlocks?.GetValue(owner) is List<GameObject> list)
                foreach (var popup in list) CapturePopup(popup, true);
            CapturePopup(Biome?.GetValue(owner) as GameObject, false);
            foreach (var popup in popups.Keys)
                if (!popup) expiredPopups.Add(popup);
            foreach (var popup in expiredPopups) popups.Remove(popup);
            expiredPopups.Clear();
        }

        float now = Time.unscaledTime;
        bool hidden = Hud.IsUserHidden();
        float width = root.rect.width;
        float column = Mathf.Clamp((width - 60) / 2, 110, 254);
        float bottom = 211;
        if (centerPanel && centerPanel.gameObject.activeInHierarchy)
        {
            // Trade confirmations and building errors should clear the active card.
            var top = centerPanel.TransformPoint(new Vector2(0, centerPanel.rect.yMax));
            bottom = Mathf.Max(bottom, root.InverseTransformPoint(top).y - root.rect.yMin + 10);
        }
        skill.Show(!covered && !hidden ? skillNotice : null, now, width);
        // Messages rise from the bottom; pickups hang below the action name under the
        // crosshair and stop above the highest message, so the two never cover each other.
        float messagesTop = Stack(messages, active, now, 0, bottom, 470, covered, hidden);
        Stack(pickups, gained, now, 0, -104, width, covered, hidden, -1, messagesTop - root.rect.height * 0.5f + 6);
        bool hideDiscoveries = covered || hidden || InventoryGui.IsVisible();
        bool showGlow = discoveries.Show(now, column, hideDiscoveries);
        glow.RefreshGlow(showGlow, hideDiscoveries, now);
        bool death = deathNotice != null && now < deathNotice.Expires;
        announcement.Show(death ? deathNotice : !covered && !hidden ? biomeNotice : null, now);
    }

    // Returns where the next toast would go. A downward stack stops before crossing the limit.
    private static float Stack(Toast[] views, List<Notice> notices, float now, float x, float y, float width,
        bool covered, bool hidden, int direction = 1, float limit = float.NegativeInfinity)
    {
        notices.RemoveAll(notice => notice.Expires <= now);
        int shown = 0;
        if (!covered)
        {
            foreach (var notice in notices)
            {
                if (hidden && !notice.Force) continue;
                float height = views[shown++].Show(notice, now, x, y, width);
                if (direction < 0 && y - height < limit)
                {
                    views[--shown].Show(null, now, 0, 0, width);
                    break;
                }
                y += direction * (height + 5);
                if (shown == views.Length) break;
            }
        }
        while (shown < views.Length) views[shown++].Show(null, now, 0, 0, width);
        return y;
    }

    private void Add(Notice notice)
    {
        if (notice.IsDiscovery)
        {
            discoveries.Enqueue(notice);
            return;
        }
        if (notice.Type == Kind.Skill)
        {
            skillNotice = notice;
            return;
        }
        if (notice.Type == Kind.Biome)
        {
            biomeNotice = notice;
            return;
        }
        if (notice.Type == Kind.Death)
        {
            deathNotice = notice;
            return;
        }
        var list = notice.Type is Kind.Pickup or Kind.Drop ? gained : active;
        int repeated = list.FindIndex(notice.Matches);
        if (repeated >= 0)
        {
            var previous = list[repeated];
            if (notice.Amount > 0 && previous.Expires > notice.Created) notice.Amount += previous.Amount;
            list.RemoveAt(repeated);
        }
        list.Insert(0, notice);
        if (list.Count > MaxMessages) list.RemoveAt(list.Count - 1);
    }

    private void HideStock(Graphic graphic)
    {
        if (!graphic) return;
        var hidden = new HiddenGraphics(graphic.gameObject);
        hidden.SetRaycasts(false);
        stock.Add(hidden);
    }

    private void CapturePopup(GameObject popup, bool unlock)
    {
        if (!popup || popups.ContainsKey(popup)) return;
        var title = (unlock ? popup.transform.Find("UnlockMessage/UnlockTitle") : Utils.FindChild(popup.transform, "Title"))
            ?.GetComponent<TMP_Text>();
        if (!title) return;
        var details = unlock ? popup.transform.Find("UnlockMessage/UnlockDescription")?.GetComponent<TMP_Text>() : null;
        var icon = unlock ? popup.transform.Find("UnlockMessage/icon_bkg/UnlockIcon")?.GetComponent<Image>() : null;
        Kind kind = unlock ? ClassifyDiscovery(title.text) : Kind.Biome;
        // The native popup can arrive several waves after QueueUnlockMsg. Only hide it then.
        if (!NativeMessagePatch.Enabled || kind is not (Kind.Item or Kind.Building))
            Add(new Notice(title.text, details ? details.text : "", icon ? icon.sprite : null, 0, kind, false, unlock ? 6 : 9));
        var hidden = new HiddenGraphics(popup);
        hidden.SetRaycasts(false);
        popups.Add(popup, hidden);
    }

    // Valheim only instantiates four unlock popups at a time. Read the original burst
    // before it is split into slots, leaving the game's queue and log intact.
    [HarmonyPatch(typeof(MessageHud), nameof(MessageHud.QueueUnlockMsg))]
    private static class DiscoveryPatch
    {
        private static void Postfix(MessageHud __instance, Sprite __0, string __1, string __2)
        {
            if (!NativeMessagePatch.Enabled) return;
            var locale = Localization.instance;
            string title = locale.Localize(__1);
            var kind = ClassifyDiscovery(title);
            if (kind is Kind.Item or Kind.Building)
                NativeMessagePatch.Enqueue(__instance, new Notice(title, locale.Localize(__2), __0, 0, kind, false, 0));
        }
    }

    private static Kind ClassifyDiscovery(string title)
    {
        var locale = Localization.instance;
        if (title == locale.Localize("$msg_newpiece") || title == locale.Localize("$msg_newstation")
            || title == locale.Localize("$msg_newstation_level")) return Kind.Building;
        if (title == locale.Localize("$msg_newitem") || title == locale.Localize("$msg_newrecipe")
            || title == locale.Localize("$msg_newmaterial") || title == locale.Localize("$msg_newtrophy")
            || title == locale.Localize("$msg_newdish")) return Kind.Item;
        return Kind.General;
    }

    private void Restore()
    {
        foreach (var hidden in stock) hidden.Restore();
        stock.Clear();
        foreach (var hidden in popups.Values) hidden.Restore();
        popups.Clear();
    }

    public void Dispose()
    {
        Restore();
        announcement.Dispose();
        ItemUi.Destroy(root);
    }

    internal sealed class Notice
    {
        internal readonly string Title, Subtitle;
        internal readonly int SkillLevel;
        internal readonly Sprite Icon;
        internal readonly Kind Type;
        internal readonly bool Force;
        internal readonly float Created, Expires;
        internal int Amount;
        internal bool IsDiscovery => Type is Kind.Item or Kind.Building;

        internal bool Matches(Notice other) => Type == other.Type && Title == other.Title &&
            Subtitle == other.Subtitle && Icon == other.Icon;

        internal Notice(string title, string subtitle, Sprite icon, int amount, Kind kind, bool force, float duration,
            int skillLevel = 0)
        {
            Title = title;
            Subtitle = subtitle;
            SkillLevel = skillLevel;
            Icon = icon;
            Amount = amount;
            Type = kind;
            Force = force;
            Created = Time.unscaledTime;
            Expires = Created + duration;
        }
    }

    private sealed class DiscoveryStack
    {
        internal const int Capacity = 6;
        private const float Stagger = 0.1f, Bounce = 0.38f, Hold = 4f, Gap = 0.5f;
        private readonly Toast[] views;
        private readonly List<Notice> pending = new(), items = new(Capacity), buildings = new(Capacity);
        private float elapsed, lastTime, nextStart;

        internal DiscoveryStack(Toast[] views) => this.views = views;

        internal void Clear()
        {
            pending.Clear();
            items.Clear();
            buildings.Clear();
            nextStart = 0;
        }

        internal void Enqueue(Notice notice)
        {
            if (!pending.Exists(notice.Matches) && !items.Exists(notice.Matches) && !buildings.Exists(notice.Matches))
                pending.Add(notice);
        }

        internal bool Show(float now, float width, bool covered)
        {
            // Canvas callbacks can run more than once per frame. Count only visible time.
            if (!covered) elapsed += now - lastTime;
            lastTime = now;
            int count = items.Count + buildings.Count;
            if (!covered && count == 0 && now >= nextStart && pending.Count > 0)
            {
                // Freeze both columns together. Later arrivals cannot move a visible card.
                count = Math.Min(Capacity, pending.Count);
                for (int i = 0; i < count; i++)
                {
                    var notice = pending[i];
                    (notice.Type == Kind.Building ? buildings : items).Add(notice);
                }
                pending.RemoveRange(0, count);
                elapsed = 0;
            }

            float wave = Bounce + (count - 1) * Stagger;
            if (count > 0 && elapsed >= 2 * wave + Hold)
            {
                items.Clear();
                buildings.Clear();
                // Start the gap on the first fully blank frame, even after a frame hitch.
                nextStart = now + Gap;
                count = 0;
            }

            int slot = 0;
            if (!covered)
            {
                float itemX = -24 - (buildings.Count > 0 ? width + 12 : 0);
                float itemY = 24, buildingY = 24;
                for (int row = 0; slot < count; row++)
                {
                    if (row < buildings.Count) buildingY += Draw(buildings[row], -24, buildingY);
                    if (row < items.Count) itemY += Draw(items[row], itemX, itemY);
                }
            }
            while (slot < views.Length) views[slot++].Hide();
            return !covered && count > 0;

            float Draw(Notice notice, float x, float y)
            {
                float age = elapsed - slot * Stagger;
                float progress = Mathf.Clamp01(Mathf.Min(age, wave + Hold + Bounce - age) / Bounce);
                return views[slot++].Show(notice, now, x, y, width, progress) + 5;
            }
        }
    }

    private sealed class Toast
    {
        private readonly RectTransform rect;
        private readonly CanvasGroup group;
        private readonly TextMeshProUGUI title, subtitle, plus;
        private readonly Image icon;
        private readonly bool pickup;
        private Notice current;
        private float width, height;

        private readonly bool discovery;

        internal Toast(RectTransform parent, Artwork art, TMP_FontAsset font, Kind kind)
        {
            pickup = kind == Kind.Pickup;
            var card = pickup ? HudStyle.Shadow(parent, art, 0.92f) : ItemUi.Image(parent, kind.ToString(), art["item-card"]);
            rect = card.rectTransform;
            discovery = kind is Kind.Item or Kind.Building;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(discovery ? 1 : 0.5f, pickup ? 0.5f : 0);
            group = card.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            icon = ItemUi.Image(rect, "Icon");
            icon.preserveAspect = true;
            title = ItemUi.Text(rect, "Title", font, pickup ? 14 : 16, ItemUi.Ink);
            title.fontStyle = FontStyles.Bold;
            title.overflowMode = pickup ? TextOverflowModes.Overflow : HudStyle.ClippedText(title);
            subtitle = ItemUi.Text(rect, "Subtitle", font, 14, ItemUi.Muted);
            subtitle.overflowMode = HudStyle.ClippedText(subtitle);
            if (pickup)
            {
                title.textWrappingMode = TextWrappingModes.Normal;
                plus = ItemUi.Text(rect, "Plus", font, 20, ItemUi.Accent);
                plus.alignment = TextAlignmentOptions.Center;
                plus.text = "+";
            }
            rect.gameObject.SetActive(false);
        }

        internal void Hide()
        {
            if (rect.gameObject.activeSelf) rect.gameObject.SetActive(false);
        }

        internal float Show(Notice notice, float now, float x, float y, float maxWidth, float progress = 1)
        {
            if (notice == null || !discovery && now >= notice.Expires)
            {
                Hide();
                return 0;
            }
            float available = Mathf.Max(100, Mathf.Min(maxWidth, ((RectTransform)rect.parent).rect.width - 32));
            if (current != notice || width != available)
            {
                current = notice;
                width = available;
                if (discovery) rect.name = notice.Type.ToString();
                title.text = notice.Amount > 1 ? $"{notice.Title} ×{notice.Amount}" : notice.Title;
                subtitle.text = notice.Subtitle;
                bool hasIcon = notice.Icon;
                bool hasSubtitle = notice.Subtitle.Length > 0;
                icon.enabled = hasIcon;
                icon.sprite = notice.Icon;
                subtitle.enabled = hasSubtitle;
                int left = pickup ? (hasIcon ? 56 : 31) : hasIcon ? 45 : 14;
                float textWidth = width - left - 14;
                float main = Mathf.Ceil(title.GetPreferredValues(title.text, textWidth, Mathf.Infinity).y);
                if (!pickup) main = Mathf.Min(42, main);
                float secondary = hasSubtitle ? Mathf.Min(36, Mathf.Ceil(subtitle.GetPreferredValues(notice.Subtitle, textWidth, Mathf.Infinity).y)) : 0;
                float measured = Mathf.Max(title.GetPreferredValues(title.text).x, subtitle.GetPreferredValues(notice.Subtitle).x);
                float cardWidth = discovery ? width : Mathf.Clamp(Mathf.Ceil(measured + left + 14), Mathf.Min(142, width), width);
                height = Mathf.Max(pickup ? 27 : 35, main + secondary + (hasSubtitle ? 16 : 8));
                float margin = pickup ? 16 : 0;
                rect.sizeDelta = new Vector2(cardWidth + margin * 2, height + margin * 2);
                int iconSize = pickup ? 22 : 25;
                ItemUi.TopLeft(icon.rectTransform, margin + (pickup ? 28 : 10), margin + (height - iconSize) / 2, iconSize, iconSize);
                float top = margin + (height - main - secondary) / 2;
                title.alignment = hasIcon || pickup ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center;
                subtitle.alignment = title.alignment;
                ItemUi.TopLeft(title.rectTransform, margin + left, top, cardWidth - left - 14, main);
                ItemUi.TopLeft(subtitle.rectTransform, margin + left, top + main, cardWidth - left - 14, secondary);
                if (pickup)
                {
                    bool dropped = notice.Type == Kind.Drop;
                    plus.text = dropped ? "−" : "+";
                    plus.color = dropped ? (Color)ItemUi.Warning : ItemUi.Accent;
                    ItemUi.TopLeft(plus.rectTransform, margin + 7, margin, 18, height);
                }
            }
            if (discovery)
            {
                // Play the same overshoot backwards on exit. Scale around the centre
                // while keeping the full layout height reserved throughout both waves.
                float u = progress - 1;
                float offset = u * u * (2.7f * u + 1.7f);
                float scale = 1 + 0.34f * offset;
                rect.localScale = new Vector3(scale, scale, 1);
                x += width * (scale - 1) * 0.5f;
                y += height * (1 - scale) * 0.5f + 9 * offset;
                group.alpha = Mathf.SmoothStep(0, 1, progress * 2);
            }
            else group.alpha = Mathf.Clamp01((notice.Expires - now) / 0.55f);
            if (pickup)
            {
                // Stack uses the top edge, while the shadow pivots at the centre.
                y -= height * 0.5f;
                float t = Mathf.Clamp01((now - notice.Created) / 0.38f);
                float remaining = t - 1;
                x += (notice.Type == Kind.Drop ? -55 : 55) * remaining * remaining * (2.3f * remaining + 1.3f);
                group.alpha *= Mathf.Clamp01(t * 4);
            }
            rect.anchoredPosition = new Vector2(x, y);
            // Never enable a recycled card with the previous wave's opacity or position.
            if (rect.gameObject.activeSelf != (progress > 0)) rect.gameObject.SetActive(progress > 0);
            return height;
        }
    }
}

[HarmonyPatch(typeof(MessageHud), nameof(MessageHud.ShowMessage))]
internal static class NativeMessagePatch
{
    private static readonly List<NotificationHud.Notice> Queue = new();
    private static readonly List<NotificationHud.Notice> Discoveries = new();
    private static MessageHud owner;
    internal static bool Enabled { get; private set; }

    internal static void SetEnabled(bool enabled)
    {
        Enabled = enabled;
        if (enabled) return;
        HotSwap.Reset();
        DeathRespawn.Reset();
        PortalTransition.Reset();
        Queue.Clear();
        Discoveries.Clear();
        owner = null;
    }

    // Valheim overwrites the text argument with its translation inside ShowMessage.
    private static void Prefix(MessageHud __instance, MessageHud.MessageType type, string text, int amount,
        Sprite icon, bool showDespiteHiddenHUD)
    {
        if (!Enabled || string.IsNullOrEmpty(text) || Hud.IsUserHidden() && !showDespiteHiddenHUD) return;
        if (type != MessageHud.MessageType.TopLeft && type != MessageHud.MessageType.Center || RestHud.IsStatusMessage(text)) return;
        // QueueUnlockMsg already wrote each discovery to the log. Skip only the summary toast.
        if (text.EndsWith(" $inventory_logs_new", StringComparison.Ordinal)) return;
        if (text == "$msg_youdied" || text == "$msg_softdeath") return;
        const string skillPrefix = "$msg_skillup ";
        if (text.StartsWith(skillPrefix, StringComparison.Ordinal))
        {
            Enqueue(__instance, SkillLevelUpCard.CreateNotice(text, text.Substring(skillPrefix.Length), icon, showDespiteHiddenHUD));
            return;
        }
        bool pickup = text.StartsWith("$msg_added ", StringComparison.Ordinal);
        bool dropped = text.StartsWith("$msg_dropped ", StringComparison.Ordinal);
        var kind = pickup ? NotificationHud.Kind.Pickup
            : dropped ? NotificationHud.Kind.Drop : NotificationHud.Kind.General;
        if (pickup || dropped) text = text.Substring((pickup ? "$msg_added " : "$msg_dropped ").Length);
        Enqueue(__instance, new NotificationHud.Notice(Localization.instance.Localize(text), "", icon, amount, kind,
            showDespiteHiddenHUD, pickup || dropped ? 2.6f : 4.5f));
    }

    internal static void Enqueue(MessageHud instance, NotificationHud.Notice notice)
    {
        if (!Enabled || !instance) return;
        if (owner != instance)
        {
            owner = instance;
            Queue.Clear();
            Discoveries.Clear();
        }
        if (notice.IsDiscovery)
        {
            Discoveries.Add(notice);
            return;
        }
        Queue.Add(notice);
        if (Queue.Count > 32) Queue.RemoveAt(0);
    }

    internal static IEnumerable<NotificationHud.Notice> Drain(MessageHud instance)
    {
        if (instance != owner) yield break;
        foreach (var notice in Queue) yield return notice;
        Queue.Clear();
        foreach (var notice in Discoveries) yield return notice;
        Discoveries.Clear();
    }
}
