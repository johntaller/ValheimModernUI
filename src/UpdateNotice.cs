using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace ValheimNewUI;

// Once per launch the mod asks GitHub for its newest release. When one is newer than the installed
// build, the main menu shows a notice with the way to download it, to be reminded later, or to skip
// that version for good. The skipped version lives in the BepInEx config, so updating the mod keeps it.
internal sealed class UpdateNotice : IDisposable
{
    private const string Releases = "https://api.github.com/repos/johntaller/valheim-modern-ui/releases";
    private const int CheckTimeout = 15;
    private static UpdateNotice visibleNotice;
    private static int closedFrame = -1;

    private readonly Artwork art;
    private readonly ManualLogSource log;
    private readonly ConfigEntry<bool> enabled;
    private readonly ConfigEntry<string> skipped;
    private UpdateRelease release;
    private UnityWebRequest request;
    private bool dismissed;
    private RectTransform root;
    private GameObject attachedMenu, previousSelection;
    private Button laterButton;
    private JournalScroll notes;
    private TextMeshProUGUI notesLabel;
    private RectTransform panelRect, actions;
    private int scrollFrame = -1;

    internal static string Installed { get; } = ReadInstalled();

    internal UpdateNotice(ConfigFile config, Artwork art, ManualLogSource log)
    {
        this.art = art;
        this.log = log;
        enabled = config.Bind("Updates", "CheckForUpdates", true,
            "Look for a newer release of the mod on GitHub when the game starts.");
        skipped = config.Bind("Updates", "SkippedVersion", "",
            "A release the update notice stays quiet about. Cleared by setting it to an empty value.");
    }

    internal IEnumerator Check()
    {
        if (!enabled.Value) yield break;
        var releases = new UpdateRelease.Search(Installed);
        float deadline = Time.realtimeSinceStartup + CheckTimeout;
        for (int page = 1; ; page++)
        {
            if (!enabled.Value) yield break;
            float remaining = deadline - Time.realtimeSinceStartup;
            if (remaining <= 0)
            {
                log.LogInfo("Update check skipped: release lookup timed out.");
                yield break;
            }
            var operation = BeginPage(page, Mathf.CeilToInt(remaining));
            if (operation == null) yield break;
            yield return operation;
            try
            {
                if (!enabled.Value) yield break;
                if (request.result != UnityWebRequest.Result.Success)
                {
                    log.LogInfo($"Update check skipped: {request.error}");
                    yield break;
                }
                releases.AddPage(JArray.Parse(request.downloadHandler.text));
                if (!UpdateRelease.HasNextPage(request.GetResponseHeader("Link"))) break;
            }
            catch (Exception ex)
            {
                log.LogInfo($"Update check skipped: {ex.Message}");
                yield break;
            }
            finally
            {
                ReleaseRequest();
            }
        }
        release = releases.Result(skipped.Value);
        if (release != null) log.LogInfo($"Update available: {release.Version} (installed {Installed}).");
        else log.LogInfo($"No update to show (installed {Installed}).");
    }

    private UnityWebRequestAsyncOperation BeginPage(int page, int timeout)
    {
        try
        {
            request = UnityWebRequest.Get($"{Releases}?per_page=100&page={page}");
            request.timeout = timeout;
            request.SetRequestHeader("User-Agent", "ValheimNewUI-UpdateCheck");
            request.SetRequestHeader("Accept", "application/vnd.github+json");
            return request.SendWebRequest();
        }
        catch (Exception ex)
        {
            ReleaseRequest();
            log.LogInfo($"Update check skipped: {ex.Message}");
            return null;
        }
    }

    private void ReleaseRequest()
    {
        request?.Dispose();
        request = null;
    }

    // Called before rendering: the request may finish before the main menu exists.
    internal void Refresh()
    {
        if (release == null || dismissed) return;
        var startup = FejdStartup.instance;
        var menu = startup ? startup.m_mainMenu : null;
        if (!enabled.Value || !menu || !menu.activeInHierarchy ||
            (startup.m_eulaWindow && startup.m_eulaWindow.IsWindowActive()))
        {
            Hide();
            return;
        }
        if (root && attachedMenu != menu) Dispose();
        if (!root)
        {
            var parentCanvas = menu.GetComponentInParent<Canvas>();
            if (!parentCanvas) return;
            try
            {
                Build(menu, parentCanvas.rootCanvas);
            }
            catch (Exception ex)
            {
                dismissed = true;
                Dispose();
                log.LogWarning($"Could not show update notice: {ex.Message}");
                return;
            }
        }
        var events = EventSystem.current;
        if (!root.gameObject.activeSelf)
        {
            previousSelection = events ? events.currentSelectedGameObject : null;
            root.gameObject.SetActive(true);
            LayoutNotes();
            visibleNotice = this;
        }
        var selected = events ? events.currentSelectedGameObject : null;
        if (events && (!selected || !selected.transform.IsChildOf(root))) laterButton.Select();
        if (notes != null && scrollFrame != Time.frameCount)
        {
            scrollFrame = Time.frameCount;
            float overflow = notes.Content.rect.height - notes.Scroll.viewport.rect.height;
            if (overflow > 0)
            {
                float stick = ZInput.GetJoyRightStickY();
                float delta = Mathf.Abs(stick) > 0.2f ? stick * 320 * Time.unscaledDeltaTime : 0;
                if (ZInput.GetKeyDown(KeyCode.PageDown, false)) delta -= notes.Scroll.viewport.rect.height * 0.9f;
                if (ZInput.GetKeyDown(KeyCode.PageUp, false)) delta += notes.Scroll.viewport.rect.height * 0.9f;
                if (delta != 0)
                {
                    notes.Scroll.StopMovement();
                    notes.Scroll.verticalNormalizedPosition = Mathf.Clamp01(notes.Scroll.verticalNormalizedPosition + delta / overflow);
                }
            }
        }
        if (root.GetSiblingIndex() != root.parent.childCount - 1) root.SetAsLastSibling();
    }

    private void Build(GameObject menu, Canvas canvas)
    {
        var font = menu.GetComponentInChildren<TMP_Text>(true)?.font ?? TMP_Settings.defaultFontAsset;

        // A dim layer over the menu keeps the notice modal.
        var shade = ItemUi.Image(canvas.transform, "NewUI_UpdateNotice");
        shade.color = new Color(0, 0, 0, 0.55f);
        shade.raycastTarget = true;
        root = shade.rectTransform;
        attachedMenu = menu;
        root.gameObject.SetActive(false);
        ItemUi.Stretch(root, Vector2.zero, Vector2.zero);

        var panel = ItemUi.Image(root, "Panel", art["panel"]);
        panel.raycastTarget = true;
        var bodyFont = SettingsMenu.FindSans(menu.transform) ?? font;
        panelRect = panel.rectTransform;
        HudStyle.Center(panelRect, 0, 0, 560, 506);
        BuildNotes(panel.transform, bodyFont);

        var title = MenuStyle.Label(panel.transform, "Title", HudStyle.BrandFont(font),
            MenuStyle.Translate("Heimdallr update available", "Доступно обновление Heimdallr"), 26, ItemUi.Accent);
        title.fontStyle = FontStyles.Normal;
        CraftingMenu.Put(title.rectTransform, 26, 18, 26, 36);
        var rule = ItemUi.Image(panel.transform, "Rule", art["meter-fill"]);
        rule.color = MenuStyle.Edge;
        CraftingMenu.Put(rule.rectTransform, 24, 60, 24, 2);

        var text = MenuStyle.Label(panel.transform, "Version", bodyFont, MenuStyle.Translate(
                $"Installed  {Installed}     Available  <color=#E8BC77>{release.Version}</color>",
                $"Установлена  {Installed}     Доступна  <color=#E8BC77>{release.Version}</color>"),
            16, ItemUi.Ink);
        text.enableAutoSizing = true;
        text.fontSizeMin = 12;
        text.fontSizeMax = 16;
        CraftingMenu.Put(text.rectTransform, 26, 66, 26, 30);

        var buttons = ItemUi.Rect(panel.transform, "Buttons");
        actions = buttons;
        var download = MenuStyle.Button(buttons, art, font, MenuStyle.Translate("Download", "Скачать"), Download, out _, 17);
        laterButton = MenuStyle.Button(buttons, art, font, MenuStyle.Translate("Later", "Позже"), Close, out _, 17);
        var skip = MenuStyle.Button(buttons, art, font, MenuStyle.Translate("Skip version", "Пропустить версию"), Skip, out _, 17);
        skip.name = "SkipVersion";
        laterButton.name = "Later";
        download.name = "Download";
        Place(skip, 0, 186);
        Place(laterButton, 196, 110);
        Place(download, 318, 194);
        MenuStyle.StyleButton(skip, art);
        MenuStyle.StyleButton(laterButton, art);
        MenuStyle.StyleButton(download, art);
        Link(skip, download, laterButton);
        Link(laterButton, skip, download);
        Link(download, laterButton, skip);
        download.GetComponentInChildren<TMP_Text>().color = ItemUi.Accent;
    }

    private void BuildNotes(Transform parent, TMP_FontAsset font)
    {
        var heading = MenuStyle.Label(parent, "Changes", HudStyle.BrandFont(font),
            MenuStyle.Translate("What's new", "Что изменилось"), 20, ItemUi.Accent);
        CraftingMenu.Put(heading.rectTransform, 26, 98, 26, 28);
        notes = new JournalScroll(parent, art, "ReleaseNotes");
        string body = release.Notes.Length > 0 ? release.Notes :
            MenuStyle.Translate("No release notes were provided.", "У этого выпуска нет описания изменений.");
        var label = MenuStyle.Label(notes.Content, "Notes", font, body, 16, ItemUi.Ink, TextAlignmentOptions.TopLeft);
        label.richText = false;
        label.parseCtrlCharacters = false;
        label.textWrappingMode = TextWrappingModes.Normal;
        label.overflowMode = TextOverflowModes.Overflow;
        ItemUi.Stretch(label.rectTransform, Vector2.zero, Vector2.zero);
        notesLabel = label;
        CraftingMenu.Put(notes.Root, 26, 130, 26, 300);
    }

    private void LayoutNotes()
    {
        // TMP initializes the menu font when the modal first becomes active.
        float width = notes.Scroll.viewport.rect.width;
        float contentHeight = Mathf.Ceil(notesLabel.GetPreferredValues(notesLabel.text, width, Mathf.Infinity).y) + 6;
        notes.SetHeight(contentHeight);
        float visible = Mathf.Clamp(contentHeight, 34, 300);
        float height = 206 + visible;
        panelRect.sizeDelta = new Vector2(560, height);
        panelRect.localScale = Vector3.one * Mathf.Min(1, (root.rect.height - 28) / height, (root.rect.width - 28) / 560);
        CraftingMenu.Put(notes.Root, 26, 130, 26, visible);
        CraftingMenu.Put(actions, 24, height - 64, 24, 44);
    }

    private static void Link(Button button, Button left, Button right) => button.navigation = new Navigation
    {
        mode = Navigation.Mode.Explicit, selectOnLeft = left, selectOnRight = right
    };

    private static void Place(Button button, float x, float width)
    {
        var rect = (RectTransform)button.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 0.5f);
        rect.anchoredPosition = new Vector2(x, 0);
        rect.sizeDelta = new Vector2(width, 40);
    }

    private void Download()
    {
        Application.OpenURL(release.Page);
        Close();
    }

    private void Skip()
    {
        try
        {
            skipped.Value = release.Version;
            log.LogInfo($"Skipping version {release.Version}.");
        }
        catch (Exception ex)
        {
            log.LogWarning($"Could not save skipped version: {ex.Message}");
        }
        Close();
    }

    private void Close()
    {
        dismissed = true;
        Hide();
    }

    private void Hide()
    {
        if (visibleNotice == this)
        {
            visibleNotice = null;
            closedFrame = Time.frameCount;
        }
        if (!root || !root.gameObject.activeSelf) return;
        var events = EventSystem.current;
        var selected = events ? events.currentSelectedGameObject : null;
        bool restore = events && selected && selected.transform.IsChildOf(root);
        root.gameObject.SetActive(false);
        if (restore) events.SetSelectedGameObject(previousSelection && previousSelection.activeInHierarchy ? previousSelection : null);
        previousSelection = null;
    }

    public void Dispose()
    {
        if (request != null)
        {
            request.Abort();
            ReleaseRequest();
        }
        Hide();
        if (root) ItemUi.Destroy(root);
        root = null;
        laterButton = null;
        notes = null;
        panelRect = actions = null;
        notesLabel = null;
        attachedMenu = null;
    }

    private static string ReadInstalled()
    {
        var attribute = typeof(UpdateNotice).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        return UpdateRelease.Normalize(attribute?.InformationalVersion) ?? typeof(UpdateNotice).Assembly.GetName().Version.ToString(3);
    }

    // FejdStartup polls keys independently of the EventSystem. Let the modal's
    // own navigation handle input, including the frame on which it closes.
    [HarmonyPatch]
    private static class StartupInputPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(FejdStartup), "UpdateKeyboard");
            yield return AccessTools.Method(typeof(FejdStartup), "UpdateGamepad");
        }

        private static bool Prefix() => visibleNotice == null && closedFrame != Time.frameCount;
    }
}
