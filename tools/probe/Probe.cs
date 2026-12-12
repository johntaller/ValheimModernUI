using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

[BepInPlugin("local.valheimnewui.probe", "Valheim New UI Probe", "0.1.0")]
public sealed class Probe : BaseUnityPlugin
{
    private string commandPath;
    private string outputDirectory;
    private float next;
    private Key held = Key.None;
    private int releaseFrame;
    private readonly System.Collections.Generic.Queue<string> queue = new();
    private float resumeAt;

    internal static bool ShiftHeld;
    private GameObject spawned;

    private void Awake()
    {
        string[] args = Environment.GetCommandLineArgs();
        int directoryOption = Array.IndexOf(args, "-newui-probe-dir");
        if (directoryOption < 0 || directoryOption + 1 >= args.Length)
        {
            Logger.LogInfo("Set -newui-probe-dir to enable the probe for this session.");
            enabled = false;
            return;
        }

        outputDirectory = Path.GetFullPath(args[directoryOption + 1]);
        Directory.CreateDirectory(outputDirectory);
        bool isClient = args.Contains("-newui-local-client") || Application.dataPath.Contains("dev-client");
        commandPath = Path.Combine(outputDirectory, isClient ? "probe-client-command" : "probe-command");
        new Harmony("probe.mapwatch").Patch(AccessTools.Method(typeof(Minimap), "SetMapMode"),
            prefix: new HarmonyMethod(typeof(Probe), nameof(MapModePrefix)));
        Logger.LogInfo("[Probe] commands from " + commandPath + " data " + Application.dataPath);
    }

    private static void MapModePrefix(Minimap __instance, Minimap.MapMode mode)
    {
        if (__instance.m_mode == Minimap.MapMode.Large && mode != Minimap.MapMode.Large)
        {
            var frames = new System.Diagnostics.StackTrace(1, false).GetFrames() ?? new System.Diagnostics.StackFrame[0];
            var chain = string.Join(" <- ", frames.Select(f => f.GetMethod() is var m && m != null ? m.DeclaringType?.Name + "." + m.Name : "?"));
            BepInEx.Logging.Logger.CreateLogSource("ProbeMap").LogInfo("[Probe] map closed to " + mode + " map=" + ZInput.GetButtonDown("Map")
                + " esc=" + ZInput.GetKeyDown(KeyCode.Escape, false) + " joyB=" + ZInput.GetButtonDown("JoyButtonB") + " joyBheld=" + ZInput.GetButton("JoyButtonB")
                + " touch=" + ZInput.IsTouchActive() + " frame=" + Time.frameCount + " chain: " + chain);
        }
    }

    private void Update()
    {
        if (held != Key.None && Time.frameCount >= releaseFrame)
        {
            InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            held = Key.None;
        }
        while (queue.Count > 0 && Time.unscaledTime >= resumeAt)
        {
            string line = queue.Dequeue();
            var a = line.Split(' ');
            if (a[0] == "delay") { resumeAt = Time.unscaledTime + float.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture); break; }
            try { Run(a); }
            catch (Exception ex) { Logger.LogError($"[Probe] {line}: {ex}"); }
        }
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + 0.3f;
        string path = commandPath;
        if (!File.Exists(path)) return;
        string[] lines = File.ReadAllLines(path);
        File.Delete(path);
        foreach (var line in lines)
            if (!string.IsNullOrWhiteSpace(line)) queue.Enqueue(line.Trim());
    }

    private static object Call(object target, string method, params object[] args) =>
        AccessTools.Method(target.GetType(), method).Invoke(target, args);

    private void Run(string[] a)
    {
        var gui = InventoryGui.instance;
        var player = Player.m_localPlayer;
        switch (a[0])
        {
            case "join":
            {
                // Refuse to touch the menus unless both the character and the world are listed.
                var s = FejdStartup.instance;
                var profiles = SaveSystem.GetAllPlayerProfiles();
                var worldList = SaveSystem.GetWorldList();
                Logger.LogInfo("[Probe] profiles: " + string.Join(", ", profiles.Select(p => p.GetFilename()))
                    + " | worlds: " + string.Join(", ", worldList.Select(w => w.m_name)));
                if (!profiles.Any(p => p.GetFilename() == a[1])) { Logger.LogError("[Probe] no profile " + a[1]); break; }
                var world = worldList.FirstOrDefault(w => w.m_name == a[2]);
                if (world == null) { Logger.LogError("[Probe] no world " + a[2]); break; }
                Call(s, "SetSelectedProfile", a[1]);
                s.OnCharacterStart();
                AccessTools.Field(typeof(FejdStartup), "m_world").SetValue(s, world);
                s.OnWorldStart();
                Logger.LogInfo($"[Probe] joining {a[2]}");
                break;
            }
            case "equip":
            {
                var item = player.GetInventory().GetItemAt(int.Parse(a[1]), int.Parse(a[2]));
                if (item != null && !item.m_equipped) player.EquipItem(item);
                break;
            }
            case "grave":
            {
                var grave = FindObjectsOfType<TombStone>().OrderBy(t => Vector3.Distance(t.transform.position, player.transform.position)).FirstOrDefault();
                Logger.LogInfo("[Probe] grave " + (grave ? Vector3.Distance(grave.transform.position, player.transform.position).ToString("0.0") : "none"));
                if (grave) grave.Interact(player, false, false);
                break;
            }
            case "inv": gui.Show(null, 1); break;
            case "close": gui.Hide(); break;
            case "recipe": Call(gui, "SetRecipe", int.Parse(a[1]), true); break;
            case "craft": Call(gui, "OnCraftPressed"); break;
            case "repair": Call(gui, "OnRepairPressed"); break;
            case "shiftrepair":
                Type.GetType("ValheimNewUI.CraftingRepair, ValheimNewUI").GetMethod("RepairAll", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).Invoke(null, new object[] { gui });
                break;
            case "dump":
            {
                var sb = new StringBuilder();
                Transform root = a.Length > 1 && a[1] == "settings" ? Settings.instance.transform : gui.m_crafting;
                if (a.Length > 1 && a[1] == "hotbar") root = Hud.instance.transform;
                Dump(root, 0, sb, a.Length > 2 ? int.Parse(a[2]) : 12);
                File.WriteAllText(Path.Combine(outputDirectory, "probe-dump.txt"), sb.ToString());
                Logger.LogInfo("[Probe] dumped");
                break;
            }
            case "damage":
                foreach (var item in player.GetInventory().GetAllItems())
                    if (item.m_shared.m_useDurability) item.m_durability = item.GetMaxDurability() * 0.3f;
                break;
            case "items":
            {
                var sb = new StringBuilder();
                var inv = player.GetInventory();
                sb.AppendLine($"size {inv.GetWidth()}x{inv.GetHeight()}");
                foreach (var item in inv.GetAllItems())
                    sb.AppendLine($"{item.m_shared.m_name} x{item.m_stack} at {item.m_gridPos.x},{item.m_gridPos.y} eq={item.m_equipped} dur={item.m_durability:0}/{item.GetMaxDurability():0}");
                player.TryGetUniqueKeyValue("valheimnewui_quick_slots", out var q);
                sb.AppendLine("quickkey " + q);
                File.WriteAllText(Path.Combine(outputDirectory, "probe-items.txt"), sb.ToString());
                break;
            }
            case "pick":
            case "drop":
            {
                var grid = gui.m_playerGrid;
                var pos = new Vector2i(int.Parse(a[1]), int.Parse(a[2]));
                var item = grid.GetInventory().GetItemAt(pos.x, pos.y);
                Call(gui, "OnSelectedItem", grid, item, pos, InventoryGrid.Modifier.Select);
                break;
            }
            case "key":
            {
                held = (Key)Enum.Parse(typeof(Key), a[1]);
                InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(held));
                releaseFrame = Time.frameCount + (a.Length > 2 ? int.Parse(a[2]) : 3);
                break;
            }
            case "keys":
            {
                var sb = new StringBuilder();
                foreach (var n in new[] { "NewUI_QuickSlot1", "NewUI_QuickSlot2", "NewUI_QuickSlot3", "Sit", "ToggleWalk", "AutoRun" })
                    sb.Append(n + "=" + ZInput.instance.GetButtonDef(n)?.GetActionPath(true) + " ");
                Logger.LogInfo("[Probe] " + sb);
                break;
            }
            case "settings": Menu.instance.Show(); Menu.instance.OnSettings(); break;
            case "tab":
            {
                var handler = (TabHandler)AccessTools.Field(typeof(Settings), "m_tabHandler").GetValue(Settings.instance);
                handler.SetActiveTab(int.Parse(a[1]));
                break;
            }
            case "ok": Call(Settings.instance, "OnOk"); break;
            case "back": Call(Settings.instance, "OnBack"); break;
            case "shot": ScreenCapture.CaptureScreenshot(Path.Combine(outputDirectory, "shot-" + a[1] + ".png")); break;
            case "cancel": Call(gui, "OnCraftCancelPressed"); break;
            case "shift": ShiftHeld = a[1] == "on"; break;
            case "give": player.GetInventory().AddItem(ObjectDB.instance.GetItemPrefab(a[1]), int.Parse(a[2])); break;
            case "removeat":
            {
                var inv = player.GetInventory();
                var item = inv.GetItemAt(int.Parse(a[1]), int.Parse(a[2]));
                if (item != null) inv.RemoveItem(item);
                break;
            }
            case "nocost": AccessTools.Field(typeof(Player), "m_noPlacementCost").SetValue(player, a[1] == "on"); break;
            case "bind":
            {
                var kbm = Settings.instance.GetComponentInChildren<Valheim.SettingsGui.KeyboardMouseSettings>(true);
                var keys = (System.Collections.Generic.List<Valheim.SettingsGui.KeySetting>)AccessTools.Field(kbm.GetType(), "m_keys").GetValue(kbm);
                Call(kbm, "OpenBindDialog", keys.Find(k => k.m_keyName == a[1]));
                break;
            }
            case "save": Game.instance.SavePlayerProfile(false, false); break;
            case "hp": player.SetHealth(float.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture)); break;
            case "hurt":
            {
                var hit = new HitData();
                hit.m_damage.m_damage = float.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture);
                hit.m_point = player.GetCenterPoint();
                player.Damage(hit);
                break;
            }
            case "heal": player.Heal(float.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture), true); break;
            case "eat":
            {
                var food = ObjectDB.instance.GetItemPrefab(a[1]).GetComponent<ItemDrop>().m_itemData.Clone();
                food.m_dropPrefab = ObjectDB.instance.GetItemPrefab(a[1]);
                Logger.LogInfo("[Probe] eat " + Call(player, "EatFood", food));
                break;
            }
            case "die": player.SetHealth(0); break;
            case "gauge":
            {
                var type = Type.GetType("ValheimNewUI.HealthGauge, ValheimNewUI");
                foreach (var g in FindObjectsOfType(type))
                {
                    float F(string n) => (float)AccessTools.Field(type, n).GetValue(g);
                    Logger.LogInfo($"[Probe] gauge t={Time.time:0.00} hp={player.GetHealth():0.000}/{player.GetMaxHealth():0.000} fill={F("fill"):0.0000} trail={F("trail"):0.0000} pulse={F("pulse"):0.00} hurt={F("hurt"):0.00} flash={F("flash"):0.00} grow={F("grow"):0.00}");
                }
                break;
            }
            case "life":
                Logger.LogInfo($"[Probe] hp {player.GetHealth():0.0}/{player.GetMaxHealth():0.0} dead={player.IsDead()} tele={player.IsTeleporting()} att={player.IsAttached()}");
                break;
            case "filter": Call(Minimap.instance, "ToggleIconFilter", (Minimap.PinType)int.Parse(a[1])); break;
            case "vis":
            {
                var v = (bool[])AccessTools.Field(typeof(Minimap), "m_visibleIconTypes").GetValue(Minimap.instance);
                Logger.LogInfo("[Probe] vis " + string.Join(",", v.Select(b => b ? "1" : "0")) + " map=" + Minimap.instance.GetInstanceID());
                break;
            }
            case "addpin":
            {
                var pos = player.transform.position + new Vector3(float.Parse(a[1]), 0, float.Parse(a[2]));
                Minimap.instance.AddPin(pos, (Minimap.PinType)int.Parse(a[3]), a.Length > 4 ? a[4] : "", true, false);
                break;
            }
            case "tp":
            {
                var pos = player.transform.position + new Vector3(float.Parse(a[1]), 0, float.Parse(a[2]));
                player.TeleportTo(pos, player.transform.rotation, true);
                break;
            }
            case "bench":
            {
                var prefab = ZNetScene.instance.GetPrefab(a.Length > 1 ? a[1] : "piece_bench");
                var go = Instantiate(prefab, player.transform.position + player.transform.forward * 0.9f, player.transform.rotation);
                spawned = go;
                var chair = go.GetComponentInChildren<Chair>();
                Logger.LogInfo("[Probe] bench chair=" + (chair != null));
                if (chair) chair.Interact(player, false, false);
                break;
            }
            case "unbench":
                player.AttachStop();
                if (spawned) ZNetScene.instance.Destroy(spawned);
                break;
            case "build":
            {
                var hammer = player.GetInventory().GetAllItems().Find(i => i.m_shared.m_name == "$item_hammer");
                if (hammer != null && !hammer.m_equipped) player.UseItem(null, hammer, false);
                Call(Hud.instance, "TogglePieceSelection");
                break;
            }
            case "quality":
            {
                var item = player.GetInventory().GetItemAt(int.Parse(a[1]), int.Parse(a[2]));
                if (item != null) item.m_quality = int.Parse(a[3]);
                break;
            }
            case "scrollinfo":
            {
                var module = UnityEngine.EventSystems.EventSystem.current.currentInputModule;
                var prop = AccessTools.Property(module.GetType(), "scrollDeltaPerTick");
                var sb = new StringBuilder("[Probe] module " + module.GetType().FullName + " perTick=" + prop?.GetValue(module));
                foreach (var sr in Resources.FindObjectsOfTypeAll<ScrollRect>())
                    if (sr.gameObject.scene.IsValid()) sb.Append($" | {sr.name}:{sr.scrollSensitivity}:{sr.GetType().Name}");
                Logger.LogInfo(sb.ToString());
                break;
            }
            case "scroll":
            {
                var state = new MouseState { position = new Vector2(float.Parse(a[1]), float.Parse(a[2])) };
                state.scroll = new Vector2(0, float.Parse(a[3], System.Globalization.CultureInfo.InvariantCulture));
                InputSystem.QueueStateEvent(Mouse.current, state);
                break;
            }
            case "mouse":
                InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = new Vector2(float.Parse(a[1]), float.Parse(a[2])) });
                break;
            case "rdown":
                InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = new Vector2(float.Parse(a[1]), float.Parse(a[2])) }.WithButton(MouseButton.Right, true));
                break;
            case "ldown":
                InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = new Vector2(float.Parse(a[1]), float.Parse(a[2])) }.WithButton(MouseButton.Left, true));
                break;
            case "lup":
                InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = new Vector2(float.Parse(a[1]), float.Parse(a[2])) }.WithButton(MouseButton.Left, false));
                break;
            case "unequip":
            {
                var item = player.GetInventory().GetItemAt(int.Parse(a[1]), int.Parse(a[2]));
                if (item != null && item.m_equipped) player.UnequipItem(item);
                break;
            }
            case "qequip":
            case "qunequip":
            {
                var item = player.GetInventory().GetItemAt(int.Parse(a[1]), int.Parse(a[2]));
                if (item != null) Call(player, a[0] == "qequip" ? "QueueEquipAction" : "QueueUnequipAction", item);
                break;
            }
            case "sound":
            {
                var go = GameObject.Find("ValheimNewUI_Sound_low-health");
                var src = go ? go.GetComponent<AudioSource>() : null;
                Logger.LogInfo("[Probe] sound " + (src == null ? "missing" : "playing=" + src.isPlaying + " clip=" + (src.clip ? src.clip.length.ToString("0.00") : "none")
                    + " vol=" + src.volume + " mixer=" + (src.outputAudioMixerGroup ? src.outputAudioMixerGroup.name : "none") + " t=" + src.time.ToString("0.00")));
                break;
            }
            case "equipped":
                foreach (var it in player.GetInventory().GetAllItems())
                    Logger.LogInfo("[Probe] item " + it.m_shared.m_name + " at " + it.m_gridPos + " eq=" + it.m_equipped + " dur=" + it.m_shared.m_equipDuration);
                break;
            case "rup":
                InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = new Vector2(float.Parse(a[1]), float.Parse(a[2])) }.WithButton(MouseButton.Right, false));
                break;
            case "menu": Call(Menu.instance, "Hide"); break;
            case "tpto":
            {
                foreach (var info in ZNet.instance.GetPlayerList())
                {
                    if (info.m_name != a[1]) continue;
                    var zdo = ZDOMan.instance.GetZDO(info.m_characterID);
                    var at = zdo != null ? zdo.GetPosition() : info.m_position;
                    player.TeleportTo(at + new Vector3(2, 0, 2), player.transform.rotation, true);
                    Logger.LogInfo("[Probe] tpto " + at);
                }
                break;
            }
            case "retake":
            {
                var plugin = BepInEx.Bootstrap.Chainloader.PluginInfos["local.valheimnewui.vitals"].Instance;
                var cards = AccessTools.Field(plugin.GetType(), "playerCards").GetValue(plugin);
                AccessTools.Method(cards.GetType(), "Retake").Invoke(cards, null);
                break;
            }
            case "fonts":
                Logger.LogInfo("[Probe] fonts " + string.Join(", ", Resources.FindObjectsOfTypeAll<TMP_FontAsset>().Select(f => f.name)));
                break;
            case "mode": Logger.LogInfo("[Probe] mode " + Minimap.instance.m_mode); break;
            case "map": Minimap.instance.SetMapMode(a[1] == "large" ? Minimap.MapMode.Large : Minimap.MapMode.Small); break;
            case "respawn": Game.instance.RequestRespawn(1, false); break;
            case "quit": Application.Quit(); break;
            case "shot2": ScreenCapture.CaptureScreenshot(Path.Combine(outputDirectory, "shot-" + a[1] + ".png"), 2); break;
            case "eitr": player.UseEitr(player.GetEitr() - float.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture)); break;
            case "stam": player.UseStamina(player.GetStamina() - float.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture)); break;
            case "adren": AccessTools.Field(typeof(Player), "m_adrenaline").SetValue(player, float.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture)); break;
            case "se": player.GetSEMan().AddStatusEffect(a[1].GetStableHashCode(), true); break;
            case "power": player.SetGuardianPower(a[1]); break;
            case "gpcool": AccessTools.Field(typeof(Player), "m_guardianPowerCooldown").SetValue(player, float.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture)); break;
            case "page":
            {
                var type = Type.GetType("ValheimNewUI.CraftingMenu, ValheimNewUI");
                var menu = AccessTools.Field(type, "current").GetValue(null);
                var page = Enum.ToObject(AccessTools.Inner(type, "Page"), int.Parse(a[1]));
                AccessTools.Method(type, "Open").Invoke(menu, new[] { page });
                break;
            }
            case "radial": Hud.instance.m_radialMenu.Open(Hud.instance.m_config, null); break;
            case "radialclose": Hud.instance.m_radialMenu.QueuedClose(); break;
            case "ping": Chat.instance.SendPing(player.transform.position + player.transform.forward * float.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture) + Vector3.up); break;
            case "msg": MessageHud.instance.ShowMessage((MessageHud.MessageType)int.Parse(a[1]), string.Join(" ", a.Skip(2))); break;
            case "pickup":
            {
                var drop = ObjectDB.instance.GetItemPrefab(a[1]).GetComponent<ItemDrop>();
                MessageHud.instance.ShowMessage(MessageHud.MessageType.TopLeft, "$msg_added " + drop.m_itemData.m_shared.m_name, int.Parse(a[2]), drop.m_itemData.GetIcon());
                break;
            }
        }
        Logger.LogInfo("[Probe] done " + string.Join(" ", a));
    }

    private static void Dump(Transform t, int depth, StringBuilder sb, int max)
    {
        if (depth > max) return;
        var r = t as RectTransform;
        sb.Append(new string(' ', depth * 2)).Append(t.name).Append(t.gameObject.activeSelf ? "" : " [off]");
        if (r) sb.Append($" pos={r.anchoredPosition} size={r.rect.size} amin={r.anchorMin} amax={r.anchorMax} piv={r.pivot}");
        foreach (var c in t.GetComponents<Component>())
        {
            if (c is Transform) continue;
            sb.Append(" <").Append(c.GetType().Name);
            if (c is Image img) sb.Append($":{(img.sprite ? img.sprite.name : "-")}/{img.type}/{(Color32)img.color}/{(img.enabled ? "on" : "off")}");
            if (c is TMP_Text tx) sb.Append($":'{(tx.text ?? "").Replace("\n", "\\n").Substring(0, Math.Min(50, (tx.text ?? "").Length))}' {tx.fontSize} {(tx.font ? tx.font.name : "")}");
            sb.Append('>');
        }
        sb.AppendLine();
        foreach (Transform child in t) Dump(child, depth + 1, sb, max);
    }
}
