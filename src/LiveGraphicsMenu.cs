using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using Valheim.SettingsGui;

namespace ValheimNewUI;

// One preview belongs to the whole Settings instance. Leaving Graphics restores the layout,
// but Apply and Cancel on another tab still have to resolve any pending graphics edits.
internal sealed class LiveGraphicsMenu : IDisposable
{
    private readonly Settings owner;
    private readonly GraphicsSettings page;
    private readonly LiveGraphicsPreview preview;
    private readonly Artwork art;
    private readonly UnityEngine.UI.Graphic backdrop;
    private readonly Color tint;
    private readonly RectTransform frame, canvas;
    private readonly MenuRect centered;
    private readonly List<HiddenGraphics> hidden = new();
    private float openedAt;
    private Vector2 lastMin, lastMax;
    private bool positioned;
    private bool accepting, closed;
    private int promptFrame = -1;
    private GameObject focus;
    private Stack<PopupBase> popups;
    private YesNoPopup question;
    private MenuStyle dialogStyle;

    internal bool Visible { get; private set; }

    internal LiveGraphicsMenu(Settings owner, GraphicsSettings page, RectTransform frame, Artwork art)
    {
        this.owner = owner;
        this.page = page;
        this.frame = frame;
        this.art = art;
        canvas = (RectTransform)frame.GetComponentInParent<Canvas>().rootCanvas.transform;
        centered = new MenuRect(frame);
        backdrop = owner.GetComponent<UnityEngine.UI.Graphic>();
        if (backdrop) tint = backdrop.color;
        preview = new LiveGraphicsPreview(page);
    }

    internal void Layout()
    {
        if (closed || !page || !page.isActiveAndEnabled)
        {
            if (Visible) RestoreLayout();
            return;
        }
        if (!Visible)
        {
            Visible = true;
            positioned = false;
            openedAt = Time.unscaledTime;
            // Menu.Hide would unpause the game. Leave the native hierarchy and pause state intact.
            if (Menu.instance && Menu.instance.m_root) Hide(Menu.instance.m_root.gameObject);
            if (Hud.instance) Hide(Hud.instance.gameObject);
            if (EnemyHud.instance) Hide(EnemyHud.instance.m_hudRoot);
            if (JoinCode.m_instance) Hide(JoinCode.m_instance.m_root);
            if (MessageHud.instance) Hide(MessageHud.instance.gameObject);
            if (DamageText.instance) Hide(DamageText.instance.gameObject);
            if (backdrop) backdrop.color = Color.clear;
        }

        // The native panel is centered and narrower than the canvas. Work in its local units
        // so that UI scale and a resolution test can both change while the page is open.
        var parent = (RectTransform)frame.parent;
        Vector2 min = parent.InverseTransformPoint(canvas.TransformPoint(canvas.rect.min));
        Vector2 max = parent.InverseTransformPoint(canvas.TransformPoint(canvas.rect.max));
        if (positioned && lastMin == min && lastMax == max) return;
        const float width = 676, margin = 20;
        float scale = Mathf.Min(1, Mathf.Min((max.x - min.x) * 0.41f / width, (max.y - min.y) / 720));
        if (scale <= 0) return;
        float slide = Mathf.SmoothStep(0, 1, (Time.unscaledTime - openedAt) / 0.16f);
        var position = (min + max) * 0.5f;
        position.x = Mathf.Lerp(position.x, min.x + (margin + width / 2) * scale, slide);
        frame.anchorMin = frame.anchorMax = parent.pivot;
        frame.sizeDelta = new Vector2(width, (max.y - min.y) / scale - 2 * margin);
        frame.localScale = new Vector3(scale, scale, 1);
        frame.anchoredPosition = position;
        lastMin = min;
        lastMax = max;
        positioned = slide >= 1;
    }

    private void Hide(GameObject root)
    {
        if (!root || frame.IsChildOf(root.transform)) return;
        var layer = new HiddenGraphics(root);
        layer.SetRaycasts(false);
        hidden.Add(layer);
    }

    private void RestoreLayout()
    {
        foreach (var layer in hidden) layer.Restore();
        hidden.Clear();
        if (backdrop) backdrop.color = tint;
        if (frame) centered.ApplyTo(frame);
        Visible = false;
    }

    internal void Update()
    {
        if (closed) return;
        if (question == null)
        {
            preview.Refresh();
            return;
        }
        if (popups.Count == 0 || popups.Peek() != question)
        {
            RestoreDialog();
            if (!popups.Contains(question)) Answer(false, false);
            return;
        }
        if (Time.frameCount != promptFrame && ZInput.GetKeyDown(KeyCode.Escape, true)) Answer(false, false);
    }

    internal bool Confirm(bool save)
    {
        if (accepting) return true;
        if (closed || question != null || preview.TestingResolution || UnifiedPopup.WasVisibleThisFrame()) return false;
        if (!Visible && !preview.Changed) return true;

        // A system popup may temporarily cover our question. Never dismiss another owner's popup.
        var popup = AccessTools.StaticFieldRefAccess<UnifiedPopup>(typeof(UnifiedPopup), "instance");
        popups = AccessTools.FieldRefAccess<UnifiedPopup, Stack<PopupBase>>(popup, "popupStack");
        focus = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
        promptFrame = Time.frameCount;
        owner.BlockNavigation(true);
        string text = save
            ? MenuStyle.Translate("Apply and save your changes?", "Применить и сохранить изменения?")
            : MenuStyle.Translate("Discard all unsaved changes?", "Отменить все несохранённые изменения?");
        question = new YesNoPopup(Localization.instance.Localize("$menu_settings"), text,
            () => Answer(true, save), () => Answer(false, save), false, false);
        UnifiedPopup.Push(question);
        if (popup.transform.Find("PopupBlockingBackground/Popup") is RectTransform dialog)
            StyleDialog(dialog);
        return false;
    }

    private void StyleDialog(RectTransform dialog)
    {
        dialogStyle = new MenuStyle(art);
        dialogStyle.Remember(new MenuRect(dialog).Restore);
        dialog.sizeDelta = new Vector2(446, 222);
        if (dialog.Find("bkg") is RectTransform panel)
            dialogStyle.Sprite(panel.GetComponent<UnityEngine.UI.Image>(), "slot", Color.white);
        if (dialog.Find("HeaderText") is RectTransform header && header.TryGetComponent<TMP_Text>(out var title))
        {
            dialogStyle.Font(title, HudStyle.BrandFont(title.font));
            dialogStyle.Text(title, ItemUi.Accent, 28);
        }
        if (dialog.Find("BodyText") is RectTransform body && body.TryGetComponent<TMP_Text>(out var text))
        {
            dialogStyle.Font(text, SettingsMenu.FindSans(frame));
            dialogStyle.Text(text, ItemUi.Ink, 20);
        }
        foreach (var button in dialog.GetComponentsInChildren<UnityEngine.UI.Button>())
        {
            MenuStyle.StyleButton(button, art, dialogStyle);
            var label = button.GetComponentInChildren<TMP_Text>();
            if (!label) continue;
            dialogStyle.Font(label, HudStyle.BrandFont(label.font));
            dialogStyle.Text(label, button.name == "ButtonYes" ? ItemUi.Accent : ItemUi.Ink, 18);
        }
    }

    private void RestoreDialog()
    {
        dialogStyle?.Dispose();
        dialogStyle = null;
    }

    private void Answer(bool yes, bool save)
    {
        if (question == null) return;
        RestoreDialog();
        if (popups.Count > 0 && popups.Peek() == question && UnifiedPopup.IsAvailable()) UnifiedPopup.Pop();
        else if (popups.Contains(question)) return;
        question = null;
        if (!owner || closed) return;
        owner.BlockNavigation(false);
        if (focus && EventSystem.current) EventSystem.current.SetSelectedGameObject(focus);
        if (!yes) return;

        // Re-enter the normal path once, including validation on the Modern UI tab.
        accepting = true;
        try
        {
            if (save) owner.OnOk();
            else
            {
                closed = true;
                preview.Dispose();
                owner.OnBack();
            }
        }
        finally { accepting = false; }
    }

    internal void Commit()
    {
        preview.Commit();
        closed = true;
    }

    public void Dispose()
    {
        if (question != null) Answer(false, false);
        closed = true;
        RestoreLayout();
        preview.Dispose();
    }
}
