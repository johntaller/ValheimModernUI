using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class InventoryTab
{
    internal readonly Button Button;
    private readonly string title;
    private readonly TMP_Text caption;
    private readonly TabGlow glow;
    private int unread;
    private bool selected;

    internal InventoryTab(Transform parent, Artwork art, TMP_FontAsset font, MenuStyle style, string title,
        UnityAction open, Sprite icon = null)
    {
        this.title = title;
        var tab = ItemUi.Rect(parent, title);
        Button = tab.gameObject.AddComponent<Button>();
        Button.onClick.AddListener(open);
        caption = MenuStyle.Label(tab, "Label", HudStyle.BrandFont(font), title, 15, ItemUi.Ink, TextAlignmentOptions.Center);
        caption.textWrappingMode = TextWrappingModes.NoWrap;
        caption.enableAutoSizing = true;
        caption.fontSizeMin = 11;
        caption.fontSizeMax = 15;
        caption.richText = true;
        var skin = UIKitButton.Long(Button, art, caption, icon, fixedWidth: true, iconSize: 19f / 34);
        skin.IconSlot.color = ItemUi.Accent;
        style.Claim(Button.targetGraphic);

        // Keep both the glow and its sparks behind the icon and the counter.
        var layer = ItemUi.Rect(skin.Content, "TabGlow");
        layer.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        layer.SetAsFirstSibling();
        ItemUi.Stretch(layer, Vector2.zero, Vector2.zero);
        glow = layer.gameObject.AddComponent<TabGlow>();
        glow.raycastTarget = false;
        layer.gameObject.SetActive(false);
    }

    internal void SetSelected(bool value)
    {
        if (selected == value) return;
        selected = value;
        glow.Show(selected, unread > 0);
    }

    internal void SetUnread(int count)
    {
        if (unread == count) return;
        unread = count;
        caption.text = count > 0 ? $"{title}<space=5><color=#FFCC62>{count}</color>" : title;
        glow.Show(selected, unread > 0);
    }
}

internal sealed class TabGlow : MaskableGraphic
{
    private HudSparks sparks;
    private bool selected, pulse;

    internal void Show(bool active, bool unread)
    {
        if (selected == active && pulse == unread) return;
        selected = active;
        pulse = unread;
        gameObject.SetActive(active || unread);
        if (unread && !sparks)
        {
            sparks = HudSparks.Create(transform, "KnowledgeSparks", 0, 0, 24);
            ItemUi.Stretch(sparks.rectTransform, Vector2.zero, Vector2.zero);
        }
        if (sparks) sparks.gameObject.SetActive(unread);
        canvasRenderer.SetAlpha(1);
        SetVerticesDirty();
    }

    private void Update()
    {
        if (!pulse) return;
        float time = Time.unscaledTime;
        float wave = 0.5f + 0.5f * Mathf.Sin(time * 4);
        // Even at the peak of the pulse, keep the current section distinct.
        canvasRenderer.SetAlpha(selected ? Mathf.Lerp(0.7f, 1, wave) : Mathf.Lerp(0.25f, 0.7f, wave));
        sparks.Animate(time, ItemUi.Accent, rectTransform.rect.width * 0.4f, 12);
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var rect = rectTransform.rect;
        if (rect.height < 6 || rect.width < rect.height) return;

        // Shared vertices join all six edges, including the two tips of button-long.
        Ring(-0.5f, new Color32(255, 207, 100, 0));
        Ring(0.5f, new Color32(255, 220, 130, 245));
        Ring(1.5f, new Color32(255, 193, 65, 220));
        Ring(2.5f, new Color32(255, 177, 33, pulse ? (byte)110 : (byte)76));
        Ring(rect.height * 0.26f, new Color32(255, 183, 41, selected ? (byte)32 : (byte)6));
        int inner = mesh.currentVertCount - 6;
        for (int i = 1; i < 5; i++) mesh.AddTriangle(inner, inner + i, inner + i + 1);

        void Ring(float inset, Color32 tint)
        {
            // A 45-degree edge moves sqrt(2) times as far at its horizontal tip.
            float left = rect.xMin + inset * Mathf.Sqrt(2);
            float right = rect.xMax - inset * Mathf.Sqrt(2);
            float half = rect.height * 0.5f - inset;
            float y = rect.center.y;
            int start = mesh.currentVertCount;
            mesh.AddVert(new Vector2(left, y), tint, Vector2.zero);
            mesh.AddVert(new Vector2(left + half, y + half), tint, Vector2.zero);
            mesh.AddVert(new Vector2(right - half, y + half), tint, Vector2.zero);
            mesh.AddVert(new Vector2(right, y), tint, Vector2.zero);
            mesh.AddVert(new Vector2(right - half, y - half), tint, Vector2.zero);
            mesh.AddVert(new Vector2(left + half, y - half), tint, Vector2.zero);
            if (start == 0) return;
            for (int i = 0; i < 6; i++)
            {
                int a = start + i, b = start + (i + 1) % 6;
                mesh.AddTriangle(a - 6, b - 6, b);
                mesh.AddTriangle(a - 6, b, a);
            }
        }
    }
}
