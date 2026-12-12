using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

internal static class HudStyle
{
    // Some built-in fonts lack U+2026. TMP would log a warning for every
    // label and change that label to Truncate on its first layout.
    internal static TextOverflowModes ClippedText(TMP_Text label) =>
        label.font && label.font.HasCharacter('\u2026', true, false)
            ? TextOverflowModes.Ellipsis : TextOverflowModes.Truncate;

    internal static TMP_FontAsset DisplayFont(TMP_FontAsset fallback)
    {
        var button = Menu.instance ? Menu.instance.m_continueButton : null;
        var label = button ? button.GetComponentInChildren<TMP_Text>(true) : null;
        return label && label.font ? label.font : fallback;
    }

    private static TMP_FontAsset brand, brandLight;

    // Valheim's own carved display face (Norse), used for titles, tabs and buttons.
    internal static TMP_FontAsset BrandFont(TMP_FontAsset fallback)
    {
        if (!brand) FindBrand();
        return brand ? brand : DisplayFont(fallback);
    }

    // The same face in its regular weight, for small headings and tab labels, where the bold cut
    // clogs up.
    internal static TMP_FontAsset BrandLight(TMP_FontAsset fallback)
    {
        if (!brandLight) FindBrand();
        return brandLight ? brandLight : BrandFont(fallback);
    }

    private static void FindBrand()
    {
        // Destroyed Unity assets still hold a managed reference and block ??=.
        if (!brand) brand = null;
        if (!brandLight) brandLight = null;
        foreach (var font in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
        {
            if (!font) continue;
            string name = font.name.ToLowerInvariant();
            if (!name.Contains("norse")) continue;
            if (name.Contains("bold")) brand ??= font;
            else brandLight ??= font;
        }
        brand ??= brandLight;
    }

    internal static Image Shadow(Transform parent, Artwork art, float opacity)
    {
        var shadow = ItemUi.Image(parent, "Shadow", art["radial-shadow"]);
        shadow.color = new Color(1, 1, 1, opacity);
        return shadow;
    }

    internal static Image NumberShadow(Transform parent, Artwork art)
    {
        var shadow = Shadow(parent, art, 0.9f);
        var rect = shadow.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        return shadow;
    }

    internal static void FitNumberShadow(Image shadow, TMP_Text number)
    {
        float width = number.GetPreferredValues().x;
        shadow.rectTransform.anchoredPosition = new Vector2(width * 0.5f, 0);
        shadow.rectTransform.sizeDelta = new Vector2(width + 32, number.fontSize + 12);
    }

    internal static Scrollbar Scrollbar(Transform parent, Artwork art, string name)
    {
        var rail = ItemUi.Image(parent, name, art["slot"]);
        rail.raycastTarget = true;
        var slider = ItemUi.Rect(rail.transform, "SlidingArea");
        ItemUi.Stretch(slider, Vector2.zero, Vector2.zero);
        var handle = ItemUi.Image(slider, "Handle", art["meter-fill"]);
        handle.color = ItemUi.Accent;
        handle.raycastTarget = true;
        ItemUi.Stretch(handle.rectTransform, Vector2.zero, Vector2.zero);
        var scroll = rail.gameObject.AddComponent<Scrollbar>();
        scroll.handleRect = handle.rectTransform;
        scroll.targetGraphic = handle;
        scroll.direction = UnityEngine.UI.Scrollbar.Direction.BottomToTop;
        scroll.navigation = new Navigation { mode = Navigation.Mode.None };
        return scroll;
    }

    internal static void Center(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * 0.5f;
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
    }
}
