using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection.Emit;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

[HarmonyPatch]
internal sealed class PortalTransition
{
    private const float PullDuration = 1.04f;
    private const float StreamDelay = 0.78f;
    private const float RevealDuration = 0.4f;
    private static ConfigEntry<bool> tunnelEnabled, fastPortals;
    private static Artwork artwork;
    private static PortalTransition current;

    private readonly Player player;
    private readonly Hud hud;
    private readonly Vector3 destination;
    private readonly bool showTunnel;
    private TeleportWorld source;
    private bool fast;
    private GameObject overlay;
    private RenderTexture screen;

    internal static void Configure(ConfigFile config, Artwork art)
    {
        tunnelEnabled = config.Bind("Gameplay", "PortalTransition", true,
            "Pull the screen into a light tunnel during distant teleports.");
        fastPortals = config.Bind("Gameplay", "FastPortals", true,
            "In single player, start streaming earlier and leave the portal as soon as the destination is ready.");
        artwork = art;
    }

    private PortalTransition(Player player, Hud hud, Vector3 destination)
    {
        this.player = player;
        this.hud = hud;
        this.destination = destination;
        showTunnel = tunnelEnabled.Value && hud && hud.m_loadingScreen;
    }

    [HarmonyPatch(typeof(Player), nameof(Player.TeleportTo)), HarmonyPostfix]
    private static void Begin(Player __instance, Vector3 __0, bool __result)
    {
        if (!__result || __instance != Player.m_localPlayer || !__instance.ShowTeleportAnimation() ||
            !NativeMessagePatch.Enabled || !Game.instance || Game.instance.IsShuttingDown()) return;

        Reset();
        current = new PortalTransition(__instance, Hud.instance, __0);
        Game.instance.StartCoroutine(current.Play());
    }

    // Only actual portals qualify for faster travel. Commands can also request a distant teleport.
    [HarmonyPatch(typeof(TeleportWorld), nameof(TeleportWorld.Teleport)), HarmonyPrefix]
    private static void BeforePortal(out PortalTransition __state) => __state = current;

    [HarmonyPatch(typeof(TeleportWorld), nameof(TeleportWorld.Teleport)), HarmonyPostfix]
    private static void AfterPortal(TeleportWorld __instance, Player __0, PortalTransition __state)
    {
        if (current == null || current == __state || current.player != __0) return;
        current.source = __instance;
        current.fast = fastPortals.Value && ZNet.instance && ZNet.IsSinglePlayer && ZNet.instance.GetPeers().Count == 0;
    }

    private bool Active => current == this && Game.instance && !Game.instance.IsShuttingDown() &&
        player && player == Player.m_localPlayer && !player.IsDead() && !player.IsSleeping() &&
        (!showTunnel || hud && hud == Hud.instance && hud.m_loadingScreen);

    [HarmonyPatch(typeof(Hud), "UpdateBlackScreen"), HarmonyPrefix]
    private static bool LoadingScreen(Hud __instance, Player __0)
    {
        var trip = current;
        if (trip == null || !trip.showTunnel || __instance != trip.hud || __0 != trip.player ||
            !trip.Active || !__0.ShowTeleportAnimation()) return true;

        __instance.m_loadingScreen.alpha = 0f;
        __instance.m_loadingScreen.gameObject.SetActive(false);
        return false;
    }

    private IEnumerator Play()
    {
        try
        {
            // Capture the last view of the entrance before streaming moves the camera.
            yield return new WaitForEndOfFrame();
            if (!Active || !player.ShowTeleportAnimation()) yield break;
            if (!showTunnel)
            {
                while (Active && player.ShowTeleportAnimation()) yield return null;
                yield break;
            }

            var focus = Entrance(out float entranceRadius);
            overlay = new GameObject("NewUI_Portal", typeof(RectTransform), typeof(Canvas));
            var canvas = overlay.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;
            var tunnel = Layer<PortalTunnel>("Tunnel");
            tunnel.texture = artwork["portal-stream"].texture;
            var runes = Layer<PortalRunes>("Runes");
            runes.texture = artwork["portal-runes"].texture;
            var pull = Layer<PortalPull>("Entrance");
            var glow = Layer<PortalGlow>("Horizon");
            Capture(pull);
            float start = Time.unscaledTime;
            float? arrivedAt = null;
            while (Active)
            {
                float age = Time.unscaledTime - start;
                float enter = Mathf.Clamp01(age / PullDuration);
                if (!player.ShowTeleportAnimation()) arrivedAt ??= Time.unscaledTime;
                float exit = arrivedAt.HasValue ? Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - arrivedAt.Value) / RevealDuration) : 0f;
                if (exit >= 1f) break;
                var center = tunnel.Animate(age, focus, entranceRadius, enter, exit);
                if (pull.enabled)
                {
                    if (enter < 1f) pull.Animate(focus, center, tunnel.RingRadius, enter);
                    else
                    {
                        pull.enabled = false;
                        pull.texture = null;
                        ReleaseScreen();
                    }
                }
                glow.Animate(age, center, tunnel.RingRadius, enter, exit);
                runes.Animate(age, center, exit);
                runes.canvasRenderer.SetAlpha(Mathf.SmoothStep(0f, 1f, (enter - 0.45f) / 0.5f));
                yield return null;
            }
        }
        finally
        {
            if (current == this) Reset();
        }
    }

    private T Layer<T>(string name) where T : Graphic
    {
        var rect = ItemUi.Rect(overlay.transform, name);
        ItemUi.Stretch(rect, Vector2.zero, Vector2.zero);
        var layer = rect.gameObject.AddComponent<T>();
        layer.raycastTarget = false;
        return layer;
    }

    private Vector2 Entrance(out float radius)
    {
        radius = 0.175f;
        if (source && source.m_model && GameCamera.instance && GameCamera.instance.TryGetComponent<Camera>(out var camera))
        {
            // The stone frame extends well above its opening. Follow the glow
            // emitter on both portals, falling back to the model on custom ones.
            var glow = source.m_target_found ? source.m_target_found.transform.Find("Particle System") : null;
            var point = camera.WorldToViewportPoint(glow ? glow.position : source.m_model.bounds.center);
            if (point.z > 0 && point.x > 0 && point.x < 1 && point.y > 0 && point.y < 1)
            {
                if (glow)
                {
                    float height = Vector3.Distance(glow.position, source.transform.position);
                    var top = camera.WorldToViewportPoint(glow.position + camera.transform.up * height);
                    radius = Mathf.Clamp((top.y - point.y) * 0.8f, 0.055f, 0.38f);
                }
                return point;
            }
        }
        return new Vector2(0.5f, 0.5f);
    }

    private void Capture(PortalPull pull)
    {
        var previous = RenderTexture.active;
        try
        {
            screen = RenderTexture.GetTemporary(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
            screen.wrapMode = TextureWrapMode.Clamp;
            ScreenCapture.CaptureScreenshotIntoRenderTexture(screen);
            pull.texture = screen;
        }
        catch (Exception ex)
        {
            pull.enabled = false;
            ReleaseScreen();
            Debug.LogWarning($"Valheim Modern UI could not capture the portal entrance: {ex.Message}");
        }
        finally { RenderTexture.active = previous; }
    }

    private void ReleaseScreen()
    {
        if (screen) RenderTexture.ReleaseTemporary(screen);
        screen = null;
    }

    [HarmonyPatch(typeof(Game), "OnDestroy"), HarmonyPrefix]
    internal static void Reset()
    {
        var trip = current;
        current = null;
        if (trip == null) return;
        if (trip.overlay)
        {
            trip.overlay.SetActive(false);
            UnityEngine.Object.Destroy(trip.overlay);
        }
        trip.ReleaseScreen();
    }

    // ZoneSystem normally builds at most one nearby zone per 100 ms. Give it
    // one more opportunity halfway through that interval on smooth frames.
    // Running the entire Update twice would also age objects and unload zones.
    [HarmonyPatch(typeof(ZoneSystem), "Update")]
    private static class StreamDestination
    {
        private static Func<ZoneSystem, Vector3, bool> createLocalZones;

        private static bool Prepare()
        {
            var create = AccessTools.Method(typeof(ZoneSystem), "CreateLocalZones", new[] { typeof(Vector3) });
            if (create?.ReturnType != typeof(bool) || AccessTools.Field(typeof(ZoneSystem), "m_updateTimer")?.FieldType != typeof(float))
                return false;
            createLocalZones = AccessTools.MethodDelegate<Func<ZoneSystem, Vector3, bool>>(create);
            return true;
        }

        private static void Postfix(ZoneSystem __instance, float ___m_updateTimer)
        {
            var trip = current;
            if (trip == null || !trip.fast || ___m_updateTimer < 0.05f || ___m_updateTimer - Time.deltaTime >= 0.05f ||
                Time.unscaledDeltaTime > 0.045f || !trip.Active || !trip.player.ShowTeleportAnimation() || !ZNet.instance) return;
            var position = ZNet.instance.GetReferencePosition();
            if ((position - trip.destination).sqrMagnitude < 1f && !__instance.IsActiveAreaLoaded())
                createLocalZones(__instance, position);
        }
    }

    // Change only the two minimum waits. Never advance the actual clock: the 15 s
    // missing-floor fallback, cooldown, network handling and destination checks stay vanilla.
    [HarmonyPatch(typeof(Player), "UpdateTeleport"), HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> PortalDelays(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var timer = AccessTools.Field(typeof(Player), "m_teleportTimer");
        var move = new CodeMatcher(code).MatchStartForward(
            new CodeMatch(OpCodes.Ldfld, timer), new CodeMatch(OpCodes.Ldc_R4, 2f),
            new CodeMatch(i => i.opcode == OpCodes.Ble_Un || i.opcode == OpCodes.Ble_Un_S));
        var ready = new CodeMatcher(code).MatchStartForward(
            new CodeMatch(OpCodes.Ldfld, timer), new CodeMatch(OpCodes.Ldc_R4, 8f),
            new CodeMatch(i => i.opcode == OpCodes.Bgt || i.opcode == OpCodes.Bgt_S));
        if (!move.IsValid || !ready.IsValid || move.Pos >= ready.Pos)
        {
            Debug.LogWarning("Valheim Modern UI could not identify portal delays. Keeping the original timings.");
            return code;
        }
        foreach (int index in new[] { ready.Pos + 2, move.Pos + 2 })
        {
            code.Insert(index, new CodeInstruction(OpCodes.Ldarg_0));
            code.Insert(index + 1, CodeInstruction.Call(typeof(PortalTransition), nameof(Delay)));
        }
        return code;
    }

    private static float Delay(float seconds, Player player)
    {
        if (current == null || !current.fast || current.player != player) return seconds;
        if (seconds == 2f) return current.showTunnel ? StreamDelay : 1f;
        return ZoneSystem.instance && ZoneSystem.instance.IsActiveAreaLoaded() ? 2.5f : seconds;
    }
}
