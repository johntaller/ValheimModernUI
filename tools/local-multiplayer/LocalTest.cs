using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace ValheimNewUI.LocalTest;

[BepInPlugin("local.valheimnewui.multiplayerqa", "Valheim New UI Local Multiplayer", "0.1.0")]
public sealed class LocalTest : BaseUnityPlugin
{
    private const int Port = 24679;
    private const string TestWorld = "DEVWORLD";
    private const string HostName = "DEVBLACKT";
    private static string saveDir;
    private bool solo, ready, verified, started;
    private int inventoryStep;
    private float checkAt;
    private float bothSince;
    private const string ClientName = "DEVBLACKT2";
    private static bool host;
    private static bool client;
    private bool joinStarted;
    private Harmony harmony;
    private FejdStartup lastStartup;
    private float readyAt;
    private bool selectRequested;

    private void Awake()
    {
        string[] args = Environment.GetCommandLineArgs();
        solo = Array.IndexOf(args, "-newui-local-solo") >= 0;
        host = solo || Array.IndexOf(args, "-newui-local-host") >= 0;
        client = Array.IndexOf(args, "-newui-local-client") >= 0;
        if (host == client)
        {
            if (host) Logger.LogWarning("Choose either -newui-local-host or -newui-local-client.");
            host = client = false;
            return;
        }
        harmony = new Harmony("local.valheimnewui.multiplayerqa");
        // Use the launcher's working directory on both Windows and macOS (.app).
        var root = Path.GetFullPath(Path.Combine(Paths.BepInExRootPath, ".."));
        saveDir = Path.Combine(root, "qa-saves");
        var index = Array.IndexOf(args, "-savedir");
        if (index < 0 || index + 1 >= args.Length || Path.GetFullPath(args[index + 1]) != saveDir ||
            !Directory.Exists(saveDir) || !File.Exists(Path.Combine(root, ".qa")) ||
            File.ReadAllText(Path.Combine(root, ".qa")) != (host ? "host" : "client"))
        {
            host = client = false;
            Logger.LogError("Refusing to run outside a marked QA copy.");
            Application.Quit();
            return;
        }
        Utils.SetSaveDataPath(saveDir);
        foreach (var property in new[] { "CloudStorageSupported", "CloudStorageSupportedAndEnabled", "CloudAndLocalStorageSupported" })
            harmony.Patch(AccessTools.PropertyGetter(typeof(FileHelpers), property),
                prefix: new HarmonyMethod(typeof(LocalTest), nameof(NoCloud)));
        Application.runInBackground = true;
        Application.targetFrameRate = 30;
        Logger.LogInfo($"QA isolated at {saveDir}");
        if (host && !solo)
            harmony.Patch(AccessTools.Method(typeof(ZNet), "Start"), postfix: new HarmonyMethod(typeof(LocalTest), nameof(OpenLoopback)));
        if (client)
            harmony.Patch(AccessTools.Method(typeof(ZNet), "ClientConnect"), prefix: new HarmonyMethod(typeof(LocalTest), nameof(ConnectLoopback)));
    }

    private static bool NoCloud(ref bool __result)
    {
        __result = false;
        return false;
    }

    private void Update()
    {
        if (!host && !client) return;
        if (File.Exists(Path.Combine(saveDir, "quit")))
        {
            Application.Quit();
            return;
        }
        try { Advance(); }
        catch (Exception error)
        {
            Logger.LogError($"QA failed: {error}");
            enabled = false;
            Application.Quit();
        }
    }

    private void Advance()
    {
        if (Utils.GetSaveDataPath(FileHelpers.FileSource.Local) != saveDir || FileHelpers.CloudStorageSupportedAndEnabled)
            throw new InvalidOperationException("Save isolation failed");
        string name = host ? HostName : ClientName;
        string id = name.ToLowerInvariant();
        if (joinStarted)
        {
            if (verified || !Player.m_localPlayer || !ZNet.instance || !Game.instance) return;
            var local = Game.instance.GetPlayerProfile();
            if (local.GetName() != name || local.m_fileSource != FileHelpers.FileSource.Local ||
                ZNet.instance.GetWorldName() != TestWorld) throw new InvalidOperationException("Unexpected world or profile");
            if (!ready)
            {
                ready = true;
                checkAt = Time.unscaledTime + 5;
                Logger.LogInfo($"QA spawned {name} in {TestWorld}");
            }
            var players = ZNet.instance.GetPlayerList();
            if (solo)
            {
                if (players.Count != 1) throw new InvalidOperationException("Expected a single local player");
                CheckInventory();
                return;
            }
            // The server lists peers during world loading, before they can publish a card.
            if (players.Count == 2 && players.Exists(p => p.m_name == HostName && !p.m_characterID.IsNone()) &&
                players.Exists(p => p.m_name == ClientName && !p.m_characterID.IsNone()))
            {
                // Allow the initial zone loads to settle before shutting down.
                if (bothSince == 0) bothSince = Time.unscaledTime;
                if (Time.unscaledTime - bothSince < 15) return;
                var peer = players.Find(p => p.m_name == (host ? ClientName : HostName));
                var plugin = CheckHud();
                CheckPlayerHealth(peer.m_name);
                var cards = AccessTools.Field(plugin.GetType(), "playerCards").GetValue(plugin);
                var card = AccessTools.Method(cards.GetType(), "Get").Invoke(cards, new object[] { peer.m_characterID });
                if (card == null) throw new InvalidOperationException("No remote Modern UI player card");
                var portrait = AccessTools.Field(card.GetType(), "Portrait").GetValue(card) as UnityEngine.Object;
                Logger.LogInfo($"QA received remote card for {peer.m_name}, portrait={portrait != null}");
                verified = true;
                Logger.LogInfo($"QA verified {name} in {TestWorld} with both players");
            }
            else bothSince = 0;
            return;
        }
        if (!FejdStartup.instance) return;
        var startup = FejdStartup.instance;
        if (startup != lastStartup)
        {
            lastStartup = startup;
            readyAt = Time.unscaledTime + 3;
        }
        if (Time.unscaledTime < readyAt) return;
        if (!startup.m_characterSelectScreen.activeInHierarchy)
        {
            if (!started && startup.m_mainMenu.activeInHierarchy)
            {
                started = true;
                startup.OnStartGame();
            }
            return;
        }
        var profile = new PlayerProfile(id, FileHelpers.FileSource.Local);
        string path = Path.Combine(SaveSystem.GetCharacterFolderPath(FileHelpers.FileSource.Local), id + ".fch");
        if (!File.Exists(path))
        {
            if (PlayerProfile.HaveProfile(id)) return;
            var preview = startup.GetPreviewPlayer();
            if (!startup.m_newCharacterPanel.activeInHierarchy || !preview) return;
            preview.GiveDefaultItems();
            profile.SetName(name);
            profile.SavePlayerData(preview);
            if (!profile.Save()) return;
            startup.OnNewCharacterCancel();
        }
        else if (!profile.Load()) return;
        if (!string.Equals(profile.GetName(), id, StringComparison.OrdinalIgnoreCase)
            || !startup.m_selectCharacterPanel.activeInHierarchy) return;

        if (!selectRequested)
        {
            selectRequested = true;
            AccessTools.Field(typeof(FejdStartup), "m_profiles").SetValue(startup, null);
            AccessTools.Method(typeof(FejdStartup), "SetSelectedProfile").Invoke(startup, new object[] { id });
            readyAt = Time.unscaledTime + 2;
            return;
        }

        joinStarted = true;
        Game.SetProfile(id, FileHelpers.FileSource.Local);
        if (host)
        {
            var world = World.GetCreateWorld(TestWorld, FileHelpers.FileSource.Local);
            if (world.m_name != TestWorld || world.m_fileSource != FileHelpers.FileSource.Local)
                throw new InvalidOperationException("Unexpected test world");
            ZNet.SetServer(true, false, false, TestWorld, "", world);
            ZNet.ResetServerHost();
        }
        else
        {
            ZNet.SetServer(false, false, false, "", "", null);
            ZNet.SetServerHost(IPAddress.Loopback.ToString(), Port, OnlineBackendType.CustomSocket);
        }
        AccessTools.Method(typeof(FejdStartup), "LoadMainScene").Invoke(startup, null);
        Logger.LogInfo($"Loading DEVWORLD as {profile.GetName()}");
    }

    private static BaseUnityPlugin CheckHud()
    {
        var plugin = BepInEx.Bootstrap.Chainloader.PluginInfos["local.valheimnewui.vitals"].Instance;
        if (!plugin || AccessTools.Field(plugin.GetType(), "skin").GetValue(plugin) == null ||
            !GameObject.Find("NewUI_WorldHud")) throw new InvalidOperationException("Modern UI HUD missing");
        return plugin;
    }

    private void CheckPlayerHealth(string peerName)
    {
        var remote = Player.GetAllPlayers().Find(p => p && p != Player.m_localPlayer && p.GetPlayerName() == peerName);
        if (!remote || !EnemyHud.instance) throw new InvalidOperationException("Remote character missing");
        // Even when the peer is behind the camera, exercise the native player prefab.
        AccessTools.Method(typeof(EnemyHud), "ShowHud").Invoke(EnemyHud.instance, new object[] { remote, false });
        var huds = (System.Collections.IDictionary)AccessTools.Field(typeof(EnemyHud), "m_huds").GetValue(EnemyHud.instance);
        var data = huds[remote];
        var gui = (GameObject)AccessTools.Field(data.GetType(), "m_gui").GetValue(data);
        var bar = gui.transform.Find("Health/MobHealth");
        var gauge = bar ? bar.GetComponent("HealthGauge") : null;
        if (!gauge) throw new InvalidOperationException("Missing Modern UI health gauge for " + peerName);
        bool friendly = (bool)AccessTools.Field(gauge.GetType(), "friendly").GetValue(gauge);
        if (friendly == BaseAI.IsEnemy(Player.m_localPlayer, remote))
            throw new InvalidOperationException("Wrong health gauge palette for " + peerName);
        Logger.LogInfo($"QA verified player gauge for {peerName}, friendly={friendly}");
    }

    private void CheckInventory()
    {
        if (Time.unscaledTime < checkAt || Player.m_localPlayer.InIntro()) return;
        CheckHud();
        var gui = InventoryGui.instance;
        if (inventoryStep == 0) gui.Show(null, 1);
        else if (inventoryStep == 1)
        {
            if (!InventoryGui.IsVisible() || !GameObject.Find("NewUI_Backpack") ||
                !GameObject.Find("NewUI_SideSlot3")) throw new InvalidOperationException("Modern inventory missing");
            gui.Hide();
        }
        else
        {
            if (InventoryGui.IsVisible()) throw new InvalidOperationException("Inventory stayed open");
            verified = true;
            Logger.LogInfo($"QA verified {HostName} in {TestWorld} solo with HUD and inventory");
        }
        inventoryStep++;
        checkAt = Time.unscaledTime + 2;
    }

    private static bool ConnectLoopback(ZNet __instance)
    {
        if (!client || ZNet.m_onlineBackend != OnlineBackendType.CustomSocket ||
            !string.Equals(Game.instance?.GetPlayerProfile()?.GetName(), ClientName, StringComparison.OrdinalIgnoreCase))
            return true;

        var tcp = ZSocket2.CreateSocket();
        try
        {
            tcp.Connect(IPAddress.Loopback, Port);
            // Current retail ZNet never advances its legacy asynchronous connector.
            var socket = new ZSocket2(tcp, IPAddress.Loopback.ToString());
            AccessTools.Method(typeof(ZNet), "Connect", new[] { typeof(ISocket) }).Invoke(__instance, new object[] { socket });
        }
        catch (SocketException exception)
        {
            tcp.Dispose();
            AccessTools.Field(typeof(ZNet), "m_connectionStatus").SetValue(null, ZNet.ConnectionStatus.ErrorConnectFailed);
            Debug.LogWarning($"Valheim New UI could not connect to loopback: {exception.Message}");
        }
        return false;
    }

    private static void OpenLoopback(ref ISocket ___m_hostSocket)
    {
        if (!host || ___m_hostSocket != null || ZNet.GetWorldIfIsHost()?.m_name != TestWorld) return;
        var profile = Game.instance?.GetPlayerProfile();
        if (profile == null || !string.Equals(profile.GetName(), HostName, StringComparison.OrdinalIgnoreCase)) return;

        var listener = new TcpListener(IPAddress.Loopback, Port);
        try
        {
            listener.Start();
        }
        catch (SocketException exception)
        {
            listener.Stop();
            Debug.LogWarning($"Valheim New UI could not listen on loopback: {exception.Message}");
            return;
        }
        var socket = new ZSocket2();
        AccessTools.Field(typeof(ZSocket2), "m_listner").SetValue(socket, listener);
        AccessTools.Field(typeof(ZSocket2), "m_listenPort").SetValue(socket, Port);
        ZNet.m_onlineBackend = OnlineBackendType.CustomSocket;
        ___m_hostSocket = socket;
        Debug.Log($"Valheim New UI loopback listening at {listener.LocalEndpoint}");
    }

    private void OnDestroy() => harmony?.UnpatchSelf();
}
