using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

// Keep Toggle as the input and state owner, including silent resets from Settings.
internal sealed class UIKitToggleButton : MonoBehaviour
{
    internal const float Width = 52, Height = 28;
    private Toggle control;
    private Image face;
    private Sprite on, off;

    internal static void Attach(Toggle toggle, Artwork art, MenuStyle style = null)
    {
        var target = toggle.targetGraphic;
        var transition = toggle.transition;
        var colors = toggle.colors;
        var face = UIKitImage.In(toggle.transform, "toogle-button", art.UiKit("toogle-button-off"));
        ItemUi.Stretch(face.rectTransform, Vector2.zero, Vector2.zero);
        face.raycastTarget = true;
        var skin = face.gameObject.AddComponent<UIKitToggleButton>();
        skin.face = face;
        skin.control = toggle;
        skin.off = face.sprite;
        skin.on = art.UiKit("toogle-button-on");
        toggle.transition = Selectable.Transition.ColorTint;
        toggle.colors = MenuStyle.Palette;
        toggle.targetGraphic = face;
        skin.Refresh();
        style?.Claim(face);
        style?.Remember(() =>
        {
            if (toggle)
            {
                toggle.targetGraphic = target;
                toggle.transition = transition;
                toggle.colors = colors;
            }
            if (face) ItemUi.Destroy(face);
        });
    }

    private void LateUpdate() => Refresh();

    private void Refresh()
    {
        var sprite = control.isOn ? on : off;
        if (face.sprite != sprite) face.sprite = sprite;
    }
}
