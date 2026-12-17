using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace ValheimNewUI;

internal sealed class JournalScroll
{
    internal readonly RectTransform Root, Content;
    internal readonly WheelScrollRect Scroll;

    internal JournalScroll(Transform parent, Artwork art, string name)
    {
        Root = ItemUi.Rect(parent, name);
        ItemUi.Stretch(Root, Vector2.zero, Vector2.zero);
        Scroll = Root.gameObject.AddComponent<WheelScrollRect>();
        var viewport = ItemUi.Rect(Root, "Viewport");
        ItemUi.Stretch(viewport, Vector2.zero, new Vector2(-14, 0));
        viewport.gameObject.AddComponent<RectMask2D>();
        var input = ItemUi.Image(viewport, "ScrollInput");
        input.color = Color.clear;
        input.raycastTarget = true;
        ItemUi.Stretch(input.rectTransform, Vector2.zero, Vector2.zero);
        Content = ItemUi.Rect(viewport, "Content");
        Content.anchorMin = Vector2.up;
        Content.anchorMax = Vector2.one;
        Content.pivot = Vector2.up;
        Scroll.viewport = viewport;
        Scroll.content = Content;
        Scroll.horizontal = false;
        Scroll.movementType = ScrollRect.MovementType.Clamped;
        Scroll.scrollSensitivity = 34;
        Scroll.verticalScrollbar = HudStyle.Scrollbar(Root, art, "Scrollbar");
        Scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        var rail = (RectTransform)Scroll.verticalScrollbar.transform;
        rail.anchorMin = Vector2.right;
        rail.anchorMax = Vector2.one;
        rail.offsetMin = new Vector2(-8, 0);
        rail.offsetMax = Vector2.zero;
    }

    internal void Track(Selectable row)
    {
        row.gameObject.AddComponent<JournalScrollFocus>().Owner = this;
    }

    internal void EnsureVisible(RectTransform row)
    {
        if (row.parent != Content) return;
        float offset = Content.anchoredPosition.y;
        float start = -row.anchoredPosition.y;
        float end = start + row.rect.height;
        float visible = Scroll.viewport.rect.height;
        float next = start < offset ? start : end > offset + visible ? end - visible : offset;
        if (Mathf.Approximately(offset, next)) return;
        Scroll.StopMovement();
        Content.anchoredPosition = new Vector2(0, Mathf.Clamp(next, 0, Mathf.Max(0, Content.rect.height - visible)));
    }

    internal void SetHeight(float height, bool reset = false)
    {
        Content.sizeDelta = new Vector2(0, height);
        if (!reset) return;
        Scroll.StopMovement();
        Content.anchoredPosition = Vector2.zero;
        Scroll.verticalNormalizedPosition = 1;
    }
}

internal sealed class JournalScrollFocus : MonoBehaviour, ISelectHandler
{
    internal JournalScroll Owner;

    public void OnSelect(BaseEventData eventData) => Owner?.EnsureVisible((RectTransform)transform);
}

internal static class JournalUi
{
    internal static TextMeshProUGUI Label(Transform parent, string name, TMP_FontAsset font, string value,
        int size, Color tint, bool wrap = false)
    {
        var label = MenuStyle.Label(parent, name, font, value, size, tint);
        label.richText = false;
        label.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
        if (wrap) label.overflowMode = TextOverflowModes.Overflow;
        return label;
    }

    internal static TMP_InputField Search(Transform parent, string name, Artwork art, TMP_FontAsset font, string placeholder)
    {
        var image = ItemUi.Image(parent, name, art["slot"]);
        image.raycastTarget = true;

        var input = image.gameObject.AddComponent<TMP_InputField>();
        input.targetGraphic = image;
        input.colors = MenuStyle.Palette;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.characterLimit = 80;
        var textArea = ItemUi.Rect(image.transform, "TextArea");
        ItemUi.Stretch(textArea, new Vector2(10, 1), new Vector2(-10, -1));
        textArea.gameObject.AddComponent<RectMask2D>();
        var text = MenuStyle.Label(textArea, "Text", font, "", 15, ItemUi.Ink);
        text.richText = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Overflow;
        var hint = MenuStyle.Label(textArea, "Placeholder", font, placeholder, 14, ItemUi.Muted);
        ItemUi.Stretch(text.rectTransform, Vector2.zero, Vector2.zero);
        ItemUi.Stretch(hint.rectTransform, Vector2.zero, Vector2.zero);
        input.textViewport = textArea;
        input.textComponent = text;
        input.placeholder = hint;
        return input;
    }

    internal static Image Icon(Transform parent, string name)
    {
        var icon = ItemUi.Image(parent, name);
        icon.preserveAspect = true;
        return icon;
    }

    internal static void Clear(RectTransform parent)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
            ItemUi.Destroy(parent.GetChild(i));
    }

    internal static RectTransform Split(Transform parent, string name, float left, float right, float top, float inset = 0)
    {
        var root = ItemUi.Rect(parent, name);
        root.anchorMin = new Vector2(left, 0);
        root.anchorMax = new Vector2(right, 1);
        root.offsetMin = new Vector2(inset, 0);
        root.offsetMax = new Vector2(-inset, -top);
        return root;
    }

    internal static void Show(Image icon, Sprite sprite)
    {
        icon.sprite = sprite;
        icon.enabled = sprite;
    }

    internal static string Local(string text) => Localization.instance.Localize(text ?? "");
}
