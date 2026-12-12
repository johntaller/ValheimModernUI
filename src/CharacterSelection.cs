using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed partial class SelectionMenus
{
    private static readonly Color32 Brass = new(222, 186, 128, 255);
    private static readonly Color32 SaveInk = new(144, 227, 208, 255);
    private RectTransform characterPanel;
    private Canvas characterCanvas;
    private CharacterSelectionShade characterShade;
    private CanvasGroup characterControls;
    private CharacterSelectionDetails characterDetails;
    private TMP_Text characterStorage, characterLevel, characterEmpty, characterNote, characterHint;
    private Button characterBack, characterSaves, characterInventory, characterStats;
    private readonly List<CharacterControlLayout> characterLayout = new();
    private readonly Dictionary<Button, string> characterHints = new();
    private Button characterHovered, characterReturn;
    private PlayerProfile shownProfile;
    private Player shownPreview;
    private bool characterFocused, characterArrowsBlocked;
    private Vector2 characterPanelSize;
    private Rect characterPixelRect;
    private float characterCanvasScale;
    private float characterScale = 1;
    private Camera characterCamera;
    private Transform characterCameraMarker;
    private Vector3 characterCameraPosition;
    private Quaternion characterCameraRotation;
    private float characterCameraAspect;

    private void BuildCharacters()
    {
        characterPanel = (RectTransform)Owner.m_selectCharacterPanel.transform;
        characterCanvas = characterPanel.GetComponentInParent<Canvas>(true);
        var nativeTitle = characterPanel.Find("Topic")?.GetComponent<TMP_Text>();
        var font = nativeTitle ? nativeTitle.font : Owner.m_csName.font;
        var display = HudStyle.BrandFont(font);
        var displayMaterial = CreateCharacterDisplayMaterial(display);
        if (Owner.m_mainCamera) characterCamera = Owner.m_mainCamera.GetComponent<Camera>();
        characterBack = FindButton(characterPanel, nameof(FejdStartup.OnSelelectCharacterBack));
        characterSaves = FindButton(characterPanel, nameof(FejdStartup.OnManageSaves));
        var shortcuts = characterPanel.GetComponentsInChildren<UIGamePad>(true);
        if (nativeTitle) style.Hide(nativeTitle);
        style.Hide(characterPanel.Find("BottomWindow")?.GetComponent<Image>());
        style.Hide(Owner.m_csFileSource.gameObject);

        var shade = ItemUi.Rect(characterPanel, "NewUI_CharacterShade");
        shade.SetAsFirstSibling();
        ItemUi.Stretch(shade, Vector2.zero, Vector2.zero);
        characterShade = shade.gameObject.AddComponent<CharacterSelectionShade>();
        characterShade.raycastTarget = false;

        var controls = ItemUi.Rect(characterPanel, "NewUI_CharacterSelection");
        ItemUi.Stretch(controls, Vector2.zero, Vector2.zero);
        if (Owner.m_removeCharacterDialog && Owner.m_removeCharacterDialog.transform.parent == characterPanel)
            controls.SetSiblingIndex(Owner.m_removeCharacterDialog.transform.GetSiblingIndex());
        characterControls = controls.gameObject.AddComponent<CanvasGroup>();

        var toolbar = ItemUi.Rect(controls, "Toolbar");
        var toolbarLayout = toolbar.gameObject.AddComponent<HorizontalLayoutGroup>();
        toolbarLayout.childAlignment = TextAnchor.MiddleLeft;
        toolbarLayout.childControlWidth = toolbarLayout.childControlHeight = false;
        toolbarLayout.childForceExpandWidth = toolbarLayout.childForceExpandHeight = false;
        toolbarLayout.spacing = 48;
        AddCharacterLayout(toolbar, 0.017f, 0.937f, 584, 52, leftAligned: true);

        var arrowIcon = art.UiKit("icon-arrow");
        StyleCharacterButton(characterBack, toolbar, 52, arrowIcon, Translate("Back", "Назад"));
        StyleCharacterButton(characterSaves, toolbar, 52, labelFont: display, labelSize: 24);
        StyleCharacterButton(Owner.m_csNewButton, toolbar, 52, labelFont: display, labelSize: 24);

        StyleCharacterButton(Owner.m_csLeftButton, controls, 48, arrowIcon,
            Translate("Previous character", "Предыдущий персонаж"), 0.156f, 0.50f, -116);
        StyleCharacterButton(Owner.m_csRightButton, controls, 48, arrowIcon,
            Translate("Next character", "Следующий персонаж"), 0.156f, 0.50f, 116, mirror: true);
        StyleCharacterButton(Owner.m_csRemoveButton, controls, 50, art.UiKit("icon-bin"),
            Translate("Delete character", "Удалить персонажа"), 0.156f, 0.401f, 57);
        StyleCharacterButton(Owner.m_csStartButton, controls, 80, art.UiKit("icon-play"),
            Translate("Continue", "Продолжить"), 0.156f, 0.251f, iconSize: 0.34f, iconOffsetX: 0.05f);
        StyleCharacterButton(Owner.m_csNewBigButton, controls, 52, x: 0.156f, y: 0.50f,
            labelFont: display, labelSize: 24);

        characterInventory = NewCharacterButton("NewUI_CharacterInventory", "icon-backpack",
            Translate("Inventory", "Инвентарь"), -57, () => OpenCharacterDetails(true));
        characterStats = NewCharacterButton("NewUI_CharacterStatistics", "icon-info",
            Translate("Statistics", "Статистика"), 0, () => OpenCharacterDetails(false));

        Add(CharacterLabel("Title", display, nativeTitle ? nativeTitle.text : Local("$menu_selectcharacter"),
            28, ItemUi.Ink), 0.156f, 0.646f, 380, 44);
        characterStorage = CharacterLabel("Storage", display, "", 19, SaveInk);
        Add(characterStorage, 0.156f, 0.541f, 268, 28);
        characterLevel = CharacterLabel("Level", display, "", 22, ItemUi.Ink);
        Add(characterLevel, 0.156f, 0.465f, 176, 32);
        characterEmpty = CharacterLabel("EmptyCharacters", font, Translate("No characters yet", "Персонажей пока нет"),
            22, ItemUi.Ink);
        Add(characterEmpty, 0.156f, 0.555f, 380, 34);
        characterHint = CharacterLabel("ActionHint", font, "", 16, ItemUi.Ink);
        Add(characterHint, 0.156f, 0.353f, 365, 25);

        var name = Owner.m_csName;
        AddCharacterLayout(Move(name.rectTransform, controls), 0.156f, 0.50f, 168, 56);
        Format(name, Gold, 42, TextAlignmentOptions.Center);
        name.fontSizeMin = 18;
        name.overflowMode = TextOverflowModes.Ellipsis;
        style.Font(name, display);
        if (displayMaterial)
        {
            var previousMaterial = name.fontSharedMaterial;
            style.Remember(() => { if (name) name.fontSharedMaterial = previousMaterial; });
            name.fontSharedMaterial = displayMaterial;
        }
        bool nameRichText = name.richText;
        name.richText = false;
        style.Remember(() => { if (name) name.richText = nameRichText; });

        characterNote = Owner.m_csSourceInfo;
        if (characterNote)
        {
            AddCharacterLayout(Move(characterNote.rectTransform, controls), 0.16f, 0.093f, 360, 98);
            WrapNote(characterNote, 14);
            characterNote.alignment = TextAlignmentOptions.Center;
        }

        foreach (var arrow in new[] { Owner.m_csLeftButton, Owner.m_csRightButton })
        {
            bool active = arrow.gameObject.activeSelf;
            style.Remember(() => SetCharacterActive(arrow, active));
        }

        characterDetails = new CharacterSelectionDetails(characterPanel, art, font, display, displayMaterial,
            CloseCharacterDetails);
        foreach (var shortcut in shortcuts)
        {
            if (shortcut.m_blockingElements == null) continue;
            var blocker = characterDetails.Root.gameObject;
            shortcut.m_blockingElements.Add(blocker);
            style.Remember(() => { if (shortcut) shortcut.m_blockingElements.Remove(blocker); });
        }

        TextMeshProUGUI CharacterLabel(string objectName, TMP_FontAsset typeface, string text, float size, Color tint)
        {
            var label = MenuStyle.Label(controls, objectName, typeface, text, size, tint, TextAlignmentOptions.Center);
            if (displayMaterial && typeface == display) label.fontSharedMaterial = displayMaterial;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.enableAutoSizing = true;
            label.fontSizeMin = size * 0.72f;
            label.fontSizeMax = size;
            return label;
        }

        void Add(TMP_Text label, float x, float y, float width, float height) =>
            AddCharacterLayout(label.rectTransform, x, y, width, height);

        Button NewCharacterButton(string name, string icon, string hint, float x, Action open)
        {
            var button = ItemUi.Rect(controls, name).gameObject.AddComponent<Button>();
            button.onClick.AddListener(() => open());
            StyleCharacterButton(button, controls, 50, art.UiKit(icon), hint, 0.156f, 0.401f, x);
            return button;
        }
    }

    private Material CreateCharacterDisplayMaterial(TMP_FontAsset font)
    {
        const string faceDilate = "_FaceDilate";
        if (!font || !font.name.Contains("Norse", StringComparison.OrdinalIgnoreCase) ||
            !font.material || !font.material.HasProperty(faceDilate)) return null;

        var material = new Material(font.material) { name = "NewUI Character Display" };
        material.SetFloat(faceDilate, material.GetFloat(faceDilate) + 0.08f);
        style.Remember(() => UnityEngine.Object.Destroy(material));
        return material;
    }

    private void StyleCharacterButton(Button button, RectTransform parent, float height, Sprite icon = null,
        string hint = null, float x = 0, float y = 0, float offset = 0, bool mirror = false,
        TMP_FontAsset labelFont = null, float labelSize = 0, float iconSize = UIKitButton.DefaultIconSize,
        float iconOffsetX = 0)
    {
        if (!button) return;
        var rect = (RectTransform)button.transform;
        var label = labelFont ? button.GetComponentInChildren<TMP_Text>(true) : null;
        if (rect.parent != parent)
        {
            foreach (var graphic in rect.GetComponentsInChildren<Graphic>(true))
                if (graphic != label) style.Hide(graphic);
            Move(rect, parent);
            QuietNativeTint(button, style);
        }
        rect.sizeDelta = new Vector2(height, height);
        if (parent == characterControls.transform)
            AddCharacterLayout(rect, x, y, label ? 0 : height, height, offset);

        if (label)
        {
            style.Remember(new MenuRect(label.rectTransform).Restore);
            Format(label, Brass, labelSize, TextAlignmentOptions.Center);
            label.enableAutoSizing = false;
            style.Font(label, labelFont);
        }

        var target = button.targetGraphic;
        var transition = button.transition;
        var colors = button.colors;
        var navigation = button.navigation;
        var skin = label ? UIKitButton.Long(button, art, label, icon) :
            UIKitButton.Simple(button, art, icon, iconSize, iconOffsetX);
        if (mirror) skin.SetIcon(icon, true);
        style.Remember(() =>
        {
            if (!button) return;
            button.targetGraphic = target;
            button.transition = transition;
            button.colors = colors;
            button.navigation = navigation;
            ItemUi.Destroy(skin);
        });
        if (hint == null) return;
        characterHints.Add(button, hint);
        var hover = button.gameObject.AddComponent<CharacterSelectionHover>();
        hover.Changed = entered => characterHovered = entered ? button : characterHovered == button ? null : characterHovered;
        style.Remember(() =>
        {
            if (!hover) return;
            hover.enabled = false;
            UnityEngine.Object.Destroy(hover);
        });
    }

    private void AddCharacterLayout(RectTransform rect, float x, float y, float width, float height, float offset = 0,
        bool leftAligned = false) => characterLayout.Add(new CharacterControlLayout(rect, x, y, width, height, offset, leftAligned));

    private void RefreshCharacters(bool nativeModal)
    {
        var size = characterPanel.rect.size;
        var pixels = characterCanvas ? characterCanvas.rootCanvas.pixelRect : new Rect(0, 0, Screen.width, Screen.height);
        float canvasScale = characterCanvas ? characterCanvas.scaleFactor : 1;
        if (characterPanelSize != size || characterPixelRect != pixels || characterCanvasScale != canvasScale)
        {
            characterPanelSize = size;
            characterPixelRect = pixels;
            characterCanvasScale = canvasScale;
            characterScale = Mathf.Min(size.x / 1600, size.y / 900);
            foreach (var control in characterLayout) control.Place(characterScale, characterCanvas);
            if (characterDetails.IsOpen) characterDetails.Layout(characterScale);
        }
        FrameCharacterPreview();
        var current = profiles(Owner);
        int index = profileIndex(Owner), count = current?.Count ?? 0;
        var profile = index >= 0 && index < count ? current[index] : null;
        var preview = profile != null ? Owner.GetPreviewPlayer() : null;
        bool sceneChanged = !ReferenceEquals(profile, shownProfile) || shownPreview != preview;
        if (sceneChanged)
        {
            if (characterDetails.IsOpen) CloseCharacterDetails();
            shownProfile = profile;
            shownPreview = preview;
        }
        bool hasProfile = profile != null;
        bool multiple = count > 1;
        bool blocked = nativeModal || characterDetails.IsOpen;
        if (blocked || characterArrowsBlocked) SetCharacterArrowState(blocked, index, count);
        SetCharacterActive(Owner.m_csLeftButton, multiple);
        SetCharacterActive(Owner.m_csRightButton, multiple);
        SetCharacterActive(characterInventory, hasProfile);
        SetCharacterActive(characterStats, hasProfile);
        SetCharacterActive(characterEmpty, !hasProfile);
        SetCharacterActive(characterStorage, hasProfile);
        SetCharacterActive(characterLevel, preview);
        if (sceneChanged && hasProfile)
        {
            characterStorage.text = Local(FileHelpers.GetSourceString(profile.m_fileSource));
            if (preview && preview.GetSkills() is { } skills)
                characterLevel.text = string.Format(Translate("{0:0} LVL", "{0:0} УР."), PlayerCardSync.CharacterLevel(skills.GetTotalSkill()));
            else characterLevel.text = "";
        }
        if (characterInventory) characterInventory.interactable = preview;
        Block(characterControls, blocked);

        if (blocked) characterFocused = false;
        else
        {
            var focus = SelectedCharacterButton();
            if (!characterFocused || focus && focus.transform.IsChildOf(characterControls.transform)
                && (!focus.gameObject.activeInHierarchy || !focus.IsInteractable()))
            {
                characterFocused = true;
                var target = hasProfile ? Owner.m_csStartButton : Owner.m_csNewBigButton;
                if (focus && focus.transform.IsChildOf(characterControls.transform) && !focus.IsInteractable()) target.Select();
                else FocusOnOpen(target, characterControls.transform);
            }
        }
        var hovered = characterHovered;
        if (!hovered && !blocked && ZInput.IsExclusiveGamepadActive())
            hovered = SelectedCharacterButton();
        characterHint.text = !blocked && hovered && hovered.gameObject.activeInHierarchy && hovered.IsInteractable() &&
            characterHints.TryGetValue(hovered, out string hint) ? hint : "";
    }

    private static Button SelectedCharacterButton()
    {
        var events = EventSystem.current;
        var selected = events ? events.currentSelectedGameObject : null;
        return selected ? selected.GetComponent<Button>() : null;
    }

    private void OpenCharacterDetails(bool inventory)
    {
        if (shownProfile == null || inventory && !shownPreview || characterDetails.IsOpen) return;
        characterReturn = inventory ? characterInventory : characterStats;
        characterHovered = null;
        characterDetails.Show(inventory, shownProfile, shownPreview, characterScale);
        Block(characterControls, true);
        SetCharacterArrowState(true, 0, 0);
    }

    private void CloseCharacterDetails()
    {
        if (characterDetails?.IsOpen != true) return;
        characterDetails.Hide();
        if (characterControls) Block(characterControls, false);
        if (characterReturn && characterReturn.gameObject.activeInHierarchy) characterReturn.Select();
        characterReturn = null;
    }

    private void HideCharacters()
    {
        CloseCharacterDetails();
        characterFocused = false;
        characterHovered = null;
        if (Owner && characterArrowsBlocked)
            SetCharacterArrowState(false, profileIndex(Owner), profiles(Owner)?.Count ?? 0);
        if (!characterCameraMarker) return;
        characterCameraMarker.localPosition = characterCameraPosition;
        characterCameraMarker.localRotation = characterCameraRotation;
        characterCameraMarker = null;
    }

    private void FrameCharacterPreview()
    {
        var marker = Owner.m_cameraMarkerCharacter;
        if (!marker || !Owner.m_characterPreviewPoint || !characterCamera ||
            characterCameraMarker && Mathf.Approximately(characterCameraAspect, characterCamera.aspect)) return;
        if (!characterCameraMarker)
        {
            characterCameraMarker = marker;
            characterCameraPosition = marker.localPosition;
            characterCameraRotation = marker.localRotation;
        }
        characterCameraAspect = characterCamera.aspect;
        var baseRotation = marker.parent ? marker.parent.rotation * characterCameraRotation : characterCameraRotation;
        var forward = Vector3.ProjectOnPlane(baseRotation * Vector3.forward, Vector3.up).normalized;
        var rotation = Quaternion.LookRotation(forward + Vector3.down * 0.11f);
        const float visibleHeight = 3.8f;
        float distance = visibleHeight * 0.5f / Mathf.Tan(characterCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
        var lookAt = Owner.m_characterPreviewPoint.position + Vector3.up * 0.96f;
        float horizontal = Mathf.Lerp(0.19f, 0.124f, Mathf.InverseLerp(1.48f, 2.03f, characterCameraAspect));
        var offset = new Vector3(horizontal * visibleHeight * characterCameraAspect, 0.063f * visibleHeight, distance);
        marker.SetPositionAndRotation(lookAt - rotation * offset, rotation);
    }

    private void SetCharacterArrowState(bool blocked, int index, int count)
    {
        if (Owner.m_csLeftButton) Owner.m_csLeftButton.interactable = !blocked && index > 0;
        if (Owner.m_csRightButton) Owner.m_csRightButton.interactable = !blocked && index >= 0 && index < count - 1;
        characterArrowsBlocked = blocked;
    }

    private static void SetCharacterActive(Component target, bool active)
    {
        if (target && target.gameObject.activeSelf != active) target.gameObject.SetActive(active);
    }

    private static string Translate(string english, string russian) => MenuStyle.Translate(english, russian);

    private readonly struct CharacterControlLayout
    {
        private readonly RectTransform rect;
        private readonly Vector2 anchor, size;
        private readonly float offset;
        private readonly bool leftAligned;

        internal CharacterControlLayout(RectTransform rect, float x, float y, float width, float height, float offset, bool leftAligned)
        {
            this.rect = rect;
            anchor = new Vector2(x, y);
            size = new Vector2(width, height);
            this.offset = offset;
            this.leftAligned = leftAligned;
        }

        internal void Place(float scale, Canvas canvas)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(leftAligned ? 0 : 0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(offset * scale, 0);
            rect.sizeDelta = new Vector2(size.x > 0 ? size.x : rect.sizeDelta.x, size.y);
            rect.localScale = Vector3.one * scale;
            UiPixelGrid.Align(rect, canvas);
        }
    }
}

internal sealed class CharacterSelectionHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler
{
    internal Action<bool> Changed;
    internal Action Selected;
    public void OnPointerEnter(PointerEventData data) => Changed?.Invoke(true);
    public void OnPointerExit(PointerEventData data) => Changed?.Invoke(false);
    public void OnSelect(BaseEventData data) => Selected?.Invoke();
}
