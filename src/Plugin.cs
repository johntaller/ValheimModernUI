using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace ValheimNewUI;

[BepInPlugin("local.valheimnewui.vitals", "Valheim Modern UI", "0.3.4")]
public sealed class Plugin : BaseUnityPlugin
{
    private static Plugin instance;
    private string lastContent, lastReadError;
    private ThemeConfig themeConfig;
    private ConfigEntry<bool> magicBarrier;
    private Theme theme;
    private volatile bool themeChanged;
    private float nextRead;
    private Hud owner, failedHud;
    private Artwork artwork;
    private PlayerCardSync playerCards;
    private InterfaceSkin skin;
    private SettingsMenu settingsMenu;
    private SelectionMenus selectionMenus;
    private UpdateNotice updateNotice;
    private Coroutine updateCheck;
    private Settings failedSettings;
    private FejdStartup failedStartup;
    private Harmony harmony;
    private bool quitting;

    private void Awake()
    {
        string dataPath = Path.Combine(Paths.ConfigPath, "ValheimNewUI");
        artwork = new Artwork(Path.Combine(dataPath, "artwork"), Logger);
        Configure(Path.Combine(dataPath, "theme.json"));
        instance = this;
        harmony = new Harmony("local.valheimnewui.patches");
        try
        {
            harmony.PatchAll(typeof(Plugin).Assembly);
        }
        catch (Exception ex)
        {
            harmony.UnpatchSelf();
            harmony = null;
            Logger.LogError($"Could not install UI hooks: {ex}");
        }
        ApplyTheme();
        playerCards = new PlayerCardSync(transform);
    }

    private void Configure(string legacyPath)
    {
        bool saveOnSet = Config.SaveOnConfigSet;
        Config.SaveOnConfigSet = false;
        try
        {
            themeConfig = new ThemeConfig(Config, legacyPath, Logger);
            DeathRespawn.Configure(Config, artwork);
            PortalTransition.Configure(Config, artwork);
            magicBarrier = Config.Bind("Gameplay", "MagicBarrier", true,
                "Show the custom Staff of Protection barrier and durability effects for all players on this client.");
            try
            {
                updateNotice = new UpdateNotice(Config, artwork, Logger);
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"Could not initialize update notices: {ex.Message}");
            }
        }
        finally
        {
            Config.SaveOnConfigSet = saveOnSet;
        }
        try
        {
            Config.Save();
            themeConfig.DeleteMigratedLegacy(legacyPath, Logger);
        }
        catch (Exception ex)
        {
            Logger.LogWarning($"Cannot save configuration. {ex.Message}");
        }
        Config.SettingChanged += OnSettingChanged;
        Logger.LogInfo($"Mod settings file: {Config.ConfigFilePath}");
    }

    private void Start()
    {
        if (updateNotice != null) updateCheck = StartCoroutine(updateNotice.Check());
    }

    private bool ReloadConfig()
    {
        bool saveOnSet = Config.SaveOnConfigSet;
        try
        {
            string content = File.ReadAllText(Config.ConfigFilePath);
            if (content != lastContent)
            {
                Config.SaveOnConfigSet = false;
                Config.Reload();
                lastContent = content;
            }
            lastReadError = null;
        }
        catch (Exception ex)
        {
            if (lastReadError != ex.Message) Logger.LogWarning($"Cannot reload configuration. {ex.Message}");
            lastReadError = ex.Message;
        }
        finally
        {
            Config.SaveOnConfigSet = saveOnSet;
        }
        return lastReadError == null;
    }

    [HarmonyPatch]
    private static class SettingsPatch
    {
        // Menu.OnSettings always instantiates a new window. A second one would take
        // over Settings.instance and leave the first window visible without its skin.
        [HarmonyPatch(typeof(Menu), nameof(Menu.OnSettings)), HarmonyPrefix]
        private static bool OpenSettings(GameObject ___m_settingsInstance) =>
            !instance || !instance.theme.Enabled || !___m_settingsInstance;

        [HarmonyPatch(typeof(Settings), "SetAvailableTabs"), HarmonyPrefix]
        private static void AddModernTab(Settings __instance)
        {
            var plugin = instance;
            if (plugin)
                ModernSettingsPage.AddTab(SettingsMenu.NativeTabs(__instance), plugin.Config, plugin.artwork,
                    plugin.Logger, plugin.ReloadConfig);
        }

        private static LiveGraphicsMenu LiveMenu(Settings settings)
        {
            var menu = instance ? instance.settingsMenu : null;
            return menu != null && menu.Owner == settings ? menu.Live : null;
        }

        [HarmonyPatch(typeof(Settings), nameof(Settings.OnBack)), HarmonyPrefix]
        private static bool Cancel(Settings __instance) => LiveMenu(__instance)?.Confirm(save: false) ?? true;

        [HarmonyPatch(typeof(Settings), nameof(Settings.OnOk)), HarmonyPrefix]
        private static bool Apply(Settings __instance)
        {
            var live = LiveMenu(__instance);
            if (live != null && !live.Confirm(save: true)) return false;
            var modern = ModernSettingsPage.Find(SettingsMenu.NativeTabs(__instance));
            if (modern && !modern.TrySave()) return false;
            live?.Commit();
            return true;
        }
    }

    private void OnSettingChanged(object sender, SettingChangedEventArgs args)
    {
        if (args.ChangedSetting.Definition.Section == ThemeConfig.Section) themeChanged = true;
    }

    private void ApplyTheme()
    {
        themeChanged = false;
        try
        {
            theme = themeConfig.Read();
        }
        catch (FormatException ex)
        {
            Logger.LogWarning($"Invalid theme configuration. {ex.Message}");
            if (theme != null) return;
            theme = themeConfig.Read(defaults: true);
        }
        NativeMessagePatch.SetEnabled(theme.Enabled && harmony != null);
        if (theme.Enabled) skin?.Apply(theme);
        else
        {
            ReleaseMenus();
            Release();
        }
        failedHud = null;
        failedSettings = null;
        failedStartup = null;
        Logger.LogInfo($"Theme applied (enabled={theme.Enabled}).");
    }

    private void Update()
    {
        if (Time.unscaledTime >= nextRead)
        {
            nextRead = Time.unscaledTime + 0.75f;
            ReloadConfig();
        }
        if (themeChanged) ApplyTheme();
        playerCards?.Refresh(theme.Enabled && harmony != null);
        LivePlayerMap.Refresh(theme.Enabled && harmony != null);
        if (harmony != null) EquipmentInventory.Refresh(theme.Enabled && !failedHud);
        if (harmony != null) QuickSlotKeys.EnsureDefaults();
    }

    // Let the game finish updating its controls before previewing them, ahead of camera rendering.
    private void LateUpdate()
    {
        MagicBarrier.Refresh(theme.Enabled && magicBarrier.Value);
        if (settingsMenu?.Live == null || !settingsMenu.Owner) return;
        try
        {
            settingsMenu.Live.Update();
        }
        catch (Exception ex)
        {
            FailSettings(settingsMenu.Owner, ex);
        }
    }

    private void BeforeCanvasRender()
    {
        if (theme.Enabled) PrepareMenus();
        updateNotice?.Refresh();
        var hud = Hud.instance;
        if (skin != null && (!hud || owner != hud)) Release();
        if (!theme.Enabled || !hud || !hud.m_rootObject || failedHud == hud) return;
        try
        {
            if (skin == null)
            {
                skin = InterfaceSkin.TryCreate(hud, artwork, playerCards);
                if (skin == null) return;
                owner = hud;
                NativeMessagePatch.SetEnabled(harmony != null);
                Logger.LogInfo("HUD attached.");
            }
            skin.PrepareForRender(theme);
        }
        catch (Exception ex)
        {
            Release();
            NativeMessagePatch.SetEnabled(false);
            failedHud = hud;
            Logger.LogError($"Could not prepare interface; restored original graphics. {ex}");
        }
    }

    private void FailSettings(Settings settings, Exception ex)
    {
        settingsMenu?.Dispose();
        settingsMenu = null;
        failedSettings = settings;
        Logger.LogError($"Could not prepare settings: {ex}");
    }

    private void PrepareMenus()
    {
        var settings = Settings.instance;
        // A destroyed Unity object compares equal to null. Release its hidden HUD even
        // when there isn't another Settings instance to replace it yet.
        if (settingsMenu != null && (!settingsMenu.Owner || settingsMenu.Owner != settings))
        {
            settingsMenu.Dispose();
            settingsMenu = null;
        }
        if (settings && settings != failedSettings)
        {
            try
            {
                settingsMenu ??= new SettingsMenu(settings, artwork);
                settingsMenu.Refresh();
            }
            catch (Exception ex)
            {
                FailSettings(settings, ex);
            }
        }

        var startup = FejdStartup.instance;
        if (selectionMenus != null && selectionMenus.Owner != startup)
        {
            selectionMenus.Dispose();
            selectionMenus = null;
        }
        if (startup && startup != failedStartup)
        {
            try
            {
                selectionMenus ??= new SelectionMenus(startup, artwork);
                selectionMenus.Refresh();
            }
            catch (Exception ex)
            {
                selectionMenus?.Dispose();
                selectionMenus = null;
                failedStartup = startup;
                Logger.LogError($"Could not prepare character and world selection: {ex}");
            }
        }
    }

    private void ReleaseMenus()
    {
        settingsMenu?.Dispose();
        settingsMenu = null;
        selectionMenus?.Dispose();
        selectionMenus = null;
    }

    private void Release()
    {
        // The scene may already have destroyed the native HUD objects.
        InventoryTooltipPopup.Restore();
        var previousSkin = skin;
        skin = null;
        owner = null;
        try
        {
            previousSkin?.Dispose();
        }
        catch (Exception ex)
        {
            Logger.LogError($"Could not release interface: {ex}");
        }
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        Config.SettingChanged -= OnSettingChanged;
        NativeMessagePatch.SetEnabled(false);
        harmony?.UnpatchSelf();
        CombatFonts.Release();
        EquipmentImpactSync.Dispose();
        EquipmentImpactEffects.Dispose();
        EquipmentQualityEffects.Dispose();
        playerCards?.Dispose();
        artwork?.Dispose();
    }

    private void OnEnable() => Canvas.preWillRenderCanvases += BeforeCanvasRender;
    private void OnApplicationQuit() => quitting = true;

    private void OnDisable()
    {
        MagicBarrier.ReleaseAll();
        NativeMessagePatch.SetEnabled(false);
        Canvas.preWillRenderCanvases -= BeforeCanvasRender;
        if (updateCheck != null) StopCoroutine(updateCheck);
        updateCheck = null;
        playerCards?.Refresh(false);
        LivePlayerMap.Refresh(false);
        updateNotice?.Dispose();
        ReleaseMenus();
        Release();
        if (!quitting && harmony != null) EquipmentInventory.Refresh(false);
    }
}
