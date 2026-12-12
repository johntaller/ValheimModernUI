using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class InteractionCard
{
    private const float Scale = 0.75f;
    private readonly RectTransform root;
    private readonly TextMeshProUGUI hint, status;
    private readonly Image track, fill;
    private GameObject target;
    private float nextRead;
    private InteractionProgress state;
    private float lastWidth;

    internal InteractionCard(RectTransform parent, Artwork art, TMP_Text native)
    {
        root = ItemUi.Image(parent, "InteractionCard", art["item-card"]).rectTransform;
        root.pivot = Vector2.up;
        root.localScale = Vector3.one * Scale;
        hint = ItemUi.Text(root, "Hint", HudStyle.BrandFont(native.font), 22, ItemUi.Ink);
        hint.spriteAsset = native.spriteAsset;
        hint.alignment = TextAlignmentOptions.MidlineLeft;
        hint.textWrappingMode = TextWrappingModes.Normal;
        status = ItemUi.Text(root, "Progress", HudStyle.BrandLight(native.font), 19, ItemUi.Accent);
        status.alignment = TextAlignmentOptions.MidlineLeft;
        track = ItemUi.Image(root, "Track");
        track.color = new Color(1, 1, 1, 0.18f);
        fill = ItemUi.Image(track.transform, "Fill");
        fill.color = ItemUi.Accent;
        Hide();
    }

    internal RectTransform Visible => root.gameObject.activeSelf ? root : null;

    internal void Hide()
    {
        target = null;
        if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
    }

    internal void Show(GameObject hovered, string text, RectTransform reticle)
    {
        var parent = (RectTransform)root.parent;
        float width = Mathf.Max(1, Mathf.Min(420, (parent.rect.width - 24) / Scale));
        var center = parent.InverseTransformPoint(reticle.TransformPoint(reticle.rect.center));
        UpdateContent(hovered, text, width);
        root.localPosition = ItemTooltip.Position(parent.rect, center, root.rect.size * Scale);
    }

    private void UpdateContent(GameObject hovered, string text, float width)
    {
        if (target == hovered && hint.text == text && Time.unscaledTime < nextRead && width == lastWidth) return;
        nextRead = Time.unscaledTime + 0.2f;
        var progress = InteractionProgress.Read(hovered);
        if (target == hovered && hint.text == text && progress.Text == state.Text &&
            Mathf.Approximately(progress.Fraction, state.Fraction) && width == lastWidth) return;
        target = hovered;
        lastWidth = width;
        state = progress;
        root.gameObject.SetActive(true);
        hint.text = text;
        bool timed = progress.Text != null && progress.Fraction > 0 && progress.Fraction < 1;
        bool caption = timed && !string.IsNullOrEmpty(progress.Text);
        status.enabled = caption;
        track.enabled = fill.enabled = timed;
        float inner = Mathf.Min(width - 32, Mathf.Max(timed ? 250 : 160, hint.GetPreferredValues(text).x + 4));
        float height = Mathf.Ceil(hint.GetPreferredValues(text, inner, 0).y) + 4;
        ItemUi.TopLeft(hint.rectTransform, 16, 9, inner, height);
        root.sizeDelta = new Vector2(inner + 32, height + (caption ? 58 : timed ? 31 : 20));
        if (!timed) return;
        status.text = progress.Text;
        ItemUi.TopLeft(status.rectTransform, 16, height + 12, inner, 24);
        ItemUi.TopLeft(track.rectTransform, 16, height + (caption ? 39 : 13), inner, 4);
        ItemUi.TopLeft(fill.rectTransform, 0, 0, inner * progress.Fraction, 4);
    }
}
