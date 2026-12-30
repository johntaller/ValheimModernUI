using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class UIKitButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    internal const float DefaultIconSize = 0.48f;
    private const float HoverDuration = 0.14f;
    private static readonly Color RestingFace = new(0.78f, 0.82f, 0.82f);
    private Button control;
    private UIKitImage face, icon;
    private HorizontalLayoutGroup row;
    private LayoutElement iconLayout;
    private bool longButton, fixedWidth;
    private float iconHeightRatio, iconOffsetX, hoverAmount;
    private bool hovered;
    private bool interactable = true;
    private TMP_Text label;
    private bool reflowParent;

    internal RectTransform Content => face.rectTransform;
    internal Image IconSlot => icon;

    internal static UIKitButton Simple(Button button, Artwork art, Sprite sprite = null, float iconSize = DefaultIconSize,
        float iconOffsetX = 0) => Attach(button, art.UiKit("button-simple"), false, iconSize, sprite, iconOffsetX: iconOffsetX);

    internal static UIKitButton Long(Button button, Artwork art, TMP_Text label, Sprite sprite = null,
        bool fixedWidth = false, float iconSize = 0.45f) =>
        Attach(button, art.UiKit("button-long"), true, iconSize, sprite, label, fixedWidth: fixedWidth);

    // Settings rows already allocate a fixed width and own the label layout.
    internal static UIKitButton Long(Button button, Artwork art) =>
        Attach(button, art.UiKit("button-long"), true, 0, null, fixedWidth: true);

    private static UIKitButton Attach(Button button, Sprite background, bool fit, float iconSize, Sprite sprite,
        TMP_Text label = null, float iconOffsetX = 0, bool fixedWidth = false)
    {
        var node = ItemUi.Rect(button.transform, "UIKitButton");
        node.gameObject.SetActive(false);
        var skin = node.gameObject.AddComponent<UIKitButton>();
        skin.control = button;
        skin.longButton = fit;
        skin.fixedWidth = fixedWidth;
        skin.iconHeightRatio = iconSize;
        skin.iconOffsetX = iconOffsetX;
        skin.label = label;
        skin.face = node.gameObject.AddComponent<UIKitImage>();
        skin.face.sprite = background;
        skin.face.type = fit ? Image.Type.Tiled : Image.Type.Simple;
        skin.face.raycastTarget = true;
        skin.face.color = RestingFace;

        if (fixedWidth) node.SetAsFirstSibling();
        if (fit && !fixedWidth)
        {
            node.anchorMin = new Vector2(0.5f, 0);
            node.anchorMax = new Vector2(0.5f, 1);
            node.anchoredPosition = node.sizeDelta = Vector2.zero;
            var fitter = node.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        }
        else ItemUi.Stretch(node, Vector2.zero, Vector2.zero);

        var slot = ItemUi.Rect(node, "IconSlot");
        skin.icon = slot.gameObject.AddComponent<UIKitImage>();
        skin.icon.preserveAspect = true;
        skin.icon.raycastTarget = false;
        if (label)
        {
            var row = skin.row = node.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.childAlignment = TextAnchor.MiddleCenter;
            row.childControlWidth = true;
            row.childControlHeight = false;
            row.childForceExpandWidth = row.childForceExpandHeight = false;
            row.spacing = 7;
            skin.iconLayout = slot.gameObject.AddComponent<LayoutElement>();

            label.rectTransform.SetParent(node, false);
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = Vector2.up;
            label.rectTransform.localScale = Vector3.one;
            label.rectTransform.localRotation = Quaternion.identity;
        }
        skin.SetIcon(sprite);
        node.gameObject.SetActive(true);
        // Change the transition before assigning the face so a disabled stock SpriteSwap cannot overwrite it.
        button.transition = Selectable.Transition.ColorTint;
        button.targetGraphic = skin.face;
        if (!fixedWidth) button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
        button.colors = new ColorBlock
        {
            normalColor = Color.white,
            highlightedColor = Color.white,
            selectedColor = new Color(1, 0.94f, 0.76f),
            pressedColor = new Color(0.74f, 0.66f, 0.53f),
            disabledColor = new Color(0.70f, 0.72f, 0.70f, 0.60f),
            colorMultiplier = 1,
            fadeDuration = HoverDuration
        };
        skin.UpdateGeometry();
        return skin;
    }

    internal void SetIcon(Sprite sprite, bool mirror = false)
    {
        icon.sprite = sprite;
        icon.rectTransform.localScale = new Vector3(mirror ? -1 : 1, 1, 1);
        icon.gameObject.SetActive(sprite);
    }

    private void OnRectTransformDimensionsChange()
    {
        if (face && icon) UpdateGeometry();
    }

    private void UpdateGeometry()
    {
        var rect = face.rectTransform.rect;
        if (rect.height <= 0) return;
        float slotSize = rect.height * iconHeightRatio;
        if (longButton)
        {
            // The sprite's full height is one tile, so the two sloped ends keep their proportions.
            float tileScale = face.sprite.rect.height / (rect.height * face.pixelsPerUnit);
            if (!Mathf.Approximately(face.pixelsPerUnitMultiplier, tileScale)) face.pixelsPerUnitMultiplier = tileScale;
            if (!row) return;
            int padding = Mathf.CeilToInt(face.sprite.border.x / face.sprite.rect.height * rect.height);
            if (!fixedWidth) padding += 7;
            if (row.padding.left != padding || row.padding.right != padding)
                row.padding = new RectOffset(padding, padding, 0, 0);
            if (!Mathf.Approximately(iconLayout.preferredWidth, slotSize)) iconLayout.preferredWidth = slotSize;
            SetHeight(icon.rectTransform, slotSize);
            if (label) SetHeight(label.rectTransform, rect.height);
            if (fixedWidth) return;

            var buttonRect = (RectTransform)control.transform;
            // Keep the native button's navigation bounds in sync with its content-driven face.
            if (rect.width >= 2 * padding && !Mathf.Approximately(buttonRect.rect.width, rect.width))
            {
                buttonRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, rect.width);
                reflowParent = true;
            }
        }
        else HudStyle.Center(icon.rectTransform, rect.height * iconOffsetX, 0, slotSize, slotSize);
    }

    private static void SetHeight(RectTransform rect, float height)
    {
        if (!Mathf.Approximately(rect.rect.height, height))
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
    }

    public void OnPointerEnter(PointerEventData eventData) => hovered = true;
    public void OnPointerExit(PointerEventData eventData) => hovered = false;

    private void OnDisable()
    {
        hovered = false;
        hoverAmount = 0;
        if (face) face.color = RestingFace;
    }

    private void LateUpdate()
    {
        if (reflowParent)
        {
            reflowParent = false;
            LayoutRebuilder.MarkLayoutForRebuild((RectTransform)control.transform.parent);
        }

        bool enabled = control.IsActive() && control.IsInteractable();
        // Keep hover visible even while the native Button owns keyboard/gamepad focus.
        float next = Mathf.MoveTowards(hoverAmount, enabled && hovered ? 1 : 0, Time.unscaledDeltaTime / HoverDuration);
        if (next != hoverAmount)
        {
            hoverAmount = next;
            face.color = Color.Lerp(RestingFace, Color.white, Mathf.SmoothStep(0, 1, hoverAmount));
        }
        if (interactable == enabled) return;
        interactable = enabled;
        icon.canvasRenderer.SetAlpha(enabled ? 1 : 0.50f);
        if (label) label.canvasRenderer.SetAlpha(enabled ? 1 : 0.65f);
    }
}

internal sealed class UIKitImage : Image
{
    private void LateUpdate()
    {
        if (!rectTransform.hasChanged) return;
        rectTransform.hasChanged = false;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        base.OnPopulateMesh(mesh);
        var grid = new UiPixelGrid(rectTransform, canvas);
        var vertex = default(UIVertex);
        for (int i = 0; i < mesh.currentVertCount; i++)
        {
            mesh.PopulateUIVertex(ref vertex, i);
            vertex.position = grid.Snap(vertex.position);
            mesh.SetUIVertex(vertex, i);
        }
    }

    internal static Image In(Transform parent, string name, Sprite sprite)
    {
        var image = ItemUi.Rect(parent, name).gameObject.AddComponent<UIKitImage>();
        image.sprite = sprite;
        image.raycastTarget = false;
        return image;
    }
}

// Use projected buffer coordinates so a fractional CanvasScaler factor cannot blur the UI geometry.
internal readonly struct UiPixelGrid
{
    private readonly Rect local;
    private readonly Vector2 screenMin, scale;
    private readonly RectInt bounds;

    internal UiPixelGrid(RectTransform rect, Canvas canvas)
    {
        local = rect.rect;
        var camera = canvas && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? canvas.rootCanvas.worldCamera : null;
        screenMin = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(local.min));
        var screenMax = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(local.max));
        scale = new Vector2((screenMax.x - screenMin.x) / Mathf.Max(0.01f, local.width),
            (screenMax.y - screenMin.y) / Mathf.Max(0.01f, local.height));
        var min = Vector2Int.RoundToInt(screenMin);
        var max = Vector2Int.RoundToInt(screenMax);
        bounds = new RectInt(min, max - min);
    }

    private bool Valid => !Mathf.Approximately(scale.x, 0) && !Mathf.Approximately(scale.y, 0);

    private Vector2 ToLocal(int x, int y) =>
        local.min + new Vector2((x - screenMin.x) / scale.x, (y - screenMin.y) / scale.y);

    internal Vector2 Snap(Vector2 point)
    {
        if (!Valid) return point;
        var screen = screenMin + Vector2.Scale(point - local.min, scale);
        return ToLocal(Mathf.RoundToInt(screen.x), Mathf.RoundToInt(screen.y));
    }

    internal static void Align(RectTransform rect, Canvas canvas)
    {
        var grid = new UiPixelGrid(rect, canvas);
        if (grid.scale.x <= 0 || grid.scale.y <= 0) return;
        var min = grid.ToLocal(grid.bounds.xMin, grid.bounds.yMin);
        var max = grid.ToLocal(grid.bounds.xMax, grid.bounds.yMax);
        var offset = new Vector2(Mathf.Lerp(min.x, max.x, rect.pivot.x), Mathf.Lerp(min.y, max.y, rect.pivot.y));
        rect.sizeDelta += max - min - rect.rect.size;
        rect.position += rect.TransformVector(offset);
    }
}
