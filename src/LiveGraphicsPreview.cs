using System;
using System.Collections.Generic;
using GUIFramework;
using HarmonyLib;
using UnityEngine;
using Valheim.SettingsGui;

namespace ValheimNewUI;

internal sealed class LiveGraphicsPreview : IDisposable
{
    private static readonly AccessTools.FieldRef<GraphicsSettings, GraphicsSettingsState> Draft =
        AccessTools.FieldRefAccess<GraphicsSettings, GraphicsSettingsState>("m_currentSettingsRaw");
    private static readonly AccessTools.FieldRef<GraphicsSettings, int> SelectedPreset =
        AccessTools.FieldRefAccess<GraphicsSettings, int>("m_currentPresetID");
    private static readonly AccessTools.FieldRef<GraphicsSettings, bool> PresetModified =
        AccessTools.FieldRefAccess<GraphicsSettings, bool>("m_currentPresetModified");
    private static readonly AccessTools.FieldRef<GraphicsSettingsManager, GraphicsSettingsState> PlayerSettings =
        AccessTools.FieldRefAccess<GraphicsSettingsManager, GraphicsSettingsState>("m_currentPlayerSettings");
    private static readonly AccessTools.FieldRef<GraphicsSettingsManager, int> PlayerPreset =
        AccessTools.FieldRefAccess<GraphicsSettingsManager, int>("m_currentPresetID");
    private static readonly Action<GraphicsSettingsManager> ApplySession =
        AccessTools.MethodDelegate<Action<GraphicsSettingsManager>>(
            AccessTools.Method(typeof(GraphicsSettingsManager), "ApplyGraphicsSettingsToCurrentSession"));

    private static readonly AccessTools.FieldRef<GraphicsSettings, bool> ResolutionModified =
        AccessTools.FieldRefAccess<GraphicsSettings, bool>("m_resolutionOptionModified");
    private static readonly AccessTools.FieldRef<Settings, bool> NavigationBlocked =
        AccessTools.FieldRefAccess<Settings, bool>("m_navigationBlocked");
    private static readonly Action<GraphicsSettings> UpdateTestButton =
        AccessTools.MethodDelegate<Action<GraphicsSettings>>(AccessTools.Method(typeof(GraphicsSettings), "UpdateTestResolutionButton"));

    private static readonly GraphicsSettingInt[] Levels = (GraphicsSettingInt[])Enum.GetValues(typeof(GraphicsSettingInt));
    private static readonly GraphicsSettingBool[] Switches = (GraphicsSettingBool[])Enum.GetValues(typeof(GraphicsSettingBool));

    private readonly GraphicsSettings page;
    private readonly GraphicsSettingsManager manager;
    private readonly Action reloadPage;
    private readonly GraphicsSettingsState original;
    private readonly int originalPreset;
    private readonly GuiDropdown resolution;
    private readonly GuiButton testButton;
    private readonly GameObject resolutionDialog;
    private readonly Resolution originalResolution;
    private readonly FullScreenMode originalMode;
    private GraphicsSettingsState last;
    private int lastPreset, acceptedResolutionIndex;
    private bool previewing, testing, displayChanged, finished;

    internal bool TestingResolution => testing || resolutionDialog && resolutionDialog.activeSelf;
    private int DraftPreset => PresetModified(page) ? GraphicsSettingsManager.c_customPresetId : SelectedPreset(page);
    internal bool Changed => displayChanged || DraftPreset != originalPreset || !SameSettings(Draft(page), original);

    internal LiveGraphicsPreview(GraphicsSettings page)
    {
        this.page = page;
        manager = GraphicsSettingsManager.Instance;
        original = last = PlayerSettings(manager);
        originalPreset = lastPreset = PlayerPreset(manager);
        reloadPage = (Action)AccessTools.Method(typeof(GraphicsSettings), "UpdateUI").CreateDelegate(typeof(Action), page);
        resolution = AccessTools.FieldRefAccess<GraphicsSettings, GuiDropdown>(page, "m_resolutionDropdown");
        testButton = AccessTools.FieldRefAccess<GraphicsSettings, GuiButton>(page, "m_testResolutionButton");
        resolutionDialog = AccessTools.FieldRefAccess<GraphicsSettings, GameObject>(page, "m_resolutionSwitchDialog");
        originalResolution = PresentManager.GetCurrentPresentResolution();
        originalMode = Screen.fullScreenMode;
        // A manually sized window need not be a monitor mode. Valheim otherwise displays
        // the first (often largest) mode and also uses it when toggling fullscreen.
        var options = AccessTools.FieldRefAccess<GraphicsSettings, List<Resolution>>(page, "m_resolutionOptions");
        if (originalMode == FullScreenMode.Windowed && options.Count > 0 &&
            !options.Exists(r => r.width == originalResolution.width && r.height == originalResolution.height))
        {
            options.Add(originalResolution);
            resolution.options.Add(new TMPro.TMP_Dropdown.OptionData($"{originalResolution.width}x{originalResolution.height}"));
            resolution.SetValueWithoutNotify(options.Count - 1);
        }
        acceptedResolutionIndex = resolution.value;

        // The game's change event reloads this page, overwriting the selected preset and
        // rebuilding dropdowns even during a resolution test. Leave all renderers subscribed.
        GraphicsSettingsManager.GraphicsSettingsChanged -= reloadPage;
    }

    // Sample the native draft once after input, including changes made by presets without UI notifications.
    internal void Refresh()
    {
        if (finished || !page || !manager) return;
        // OnTestResolution reparents the countdown outside the tab. Complete any pending
        // test even if another tab becomes active before the dialog closes.
        if (!page.isActiveAndEnabled && !TestingResolution) return;
        RefreshResolution();
        if (!page.isActiveAndEnabled) return;
        int preset = DraftPreset;
        var draft = Draft(page);
        if (preset == lastPreset && SameSettings(draft, last)) return;
        last = draft;
        lastPreset = preset;

        // PresentManager reapplies this state on display/FPS changes. Keep it until the menu
        // closes, but leave all PlatformPrefs writes to the native OnOkAsync path.
        previewing = true;
        PlayerSettings(manager) = draft;
        PlayerPreset(manager) = preset;
        if (ZNet.instance && !ZNet.IsSinglePlayer)
        {
            // Simulation distance triggers a server handshake. Only commit it on Apply.
            var effective = manager.GetCurrentSettingsWithCurrentPresetApplied(true, false);
            effective.m_simulationDistance = manager.ActiveSettings.m_simulationDistance;
            PlayerSettings(manager) = effective;
            PlayerPreset(manager) = GraphicsSettingsManager.c_customPresetId;
        }
        ApplySession(manager);
    }

    private static bool SameSettings(GraphicsSettingsState left, GraphicsSettingsState right)
    {
        // ValueType.Equals boxes these structs on Mono.
        foreach (var key in Levels)
            if (key != GraphicsSettingInt.None && left.GetValue(key) != right.GetValue(key)) return false;
        foreach (var key in Switches)
            if (key != GraphicsSettingBool.None && left.GetValue(key) != right.GetValue(key)) return false;
        return true;
    }

    private void RefreshResolution()
    {
        if (resolutionDialog.activeSelf)
        {
            testing = true;
            return;
        }
        if (testing)
        {
            testing = false;
            if (ResolutionModified(page))
            {
                // Native RevertMode restores the display and fullscreen toggle, but leaves
                // the rejected option selected. Do not retry it on the next frame or Apply.
                resolution.SetValueWithoutNotify(acceptedResolutionIndex);
                ResolutionModified(page) = false;
                UpdateTestButton(page);
            }
            else
            {
                acceptedResolutionIndex = resolution.value;
                displayChanged = originalMode != Screen.fullScreenMode ||
                    !originalResolution.Equals(PresentManager.GetCurrentPresentResolution());
            }
            return;
        }

        if (!ResolutionModified(page) || !testButton.interactable || !Settings.instance ||
            NavigationBlocked(Settings.instance) || !GraphicsSettingsManager.CanChangePresentSettings()) return;
        // Keep the native five-second, unscaled safety timeout even when the game is paused.
        testing = true;
        page.OnTestResolution();
    }

    internal void Commit() => Finish(true);
    public void Dispose() => Finish(false);

    private void Finish(bool commit)
    {
        if (finished) return;
        finished = true;
        if (!commit && (displayChanged || testing))
            Screen.SetResolution(originalResolution.width, originalResolution.height, originalMode, originalResolution.refreshRateRatio);
        if (previewing && manager)
        {
            PlayerSettings(manager) = original;
            PlayerPreset(manager) = originalPreset;
            if (!commit) ApplySession(manager);
        }
        // Only a still-open menu (e.g. disabling the theme) needs its listener back.
        if (!commit && page && Settings.instance) GraphicsSettingsManager.GraphicsSettingsChanged += reloadPage;
    }
}
