using System;
using System.Collections;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace ValheimNewUI;

[HarmonyPatch]
internal static class DeathRespawn
{
    private const float LiveCameraDuration = 1f;
    private const float MinimumPhotoDuration = 2.5f;
    private const float FadeToBlackDuration = 0.65f;
    private const float FadeFromBlackDuration = 0.32f;
    private static readonly Func<Game, Vector3, float, Bed> FindBedNearby =
        AccessTools.MethodDelegate<Func<Game, Vector3, float, Bed>>(AccessTools.Method(typeof(Game), "FindBedNearby"));
    private static Transition current;
    private static ConfigEntry<bool> fastDeath, holdDeathPhoto;
    private static Artwork artwork;

    internal static void Configure(ConfigFile config, Artwork art)
    {
        fastDeath = config.Bind("Gameplay", "FastDeath", false,
            "Stream the respawn area during the death photo. Set to false to use Valheim's normal respawn timing and loading screen.");
        holdDeathPhoto = config.Bind("Gameplay", "HoldDeathPhoto", true,
            "Give the death photo a minimum display time when FastDeath is enabled. Set to false to begin fading as soon as the player respawns.");
        artwork = art;
    }

    internal static bool TryBegin(NotificationHud.Notice notice)
    {
        var game = Game.instance;
        var hud = Hud.instance;
        if (fastDeath?.Value != true || !game || game.IsShuttingDown() || !hud || !hud.m_loadingScreen || !hud.m_healthText ||
            !Player.m_localPlayer || !Player.m_localPlayer.IsDead()) return false;

        Reset();
        current = new Transition(game, hud);
        current.HideInterface();
        game.StartCoroutine(Play(current, notice));
        return true;
    }

    internal static void Reset()
    {
        var transition = current;
        current = null;
        transition?.Frame?.Dispose();
        transition?.RestoreInterface();
    }

    private static bool Active(Transition transition) => current == transition && transition.Game &&
        transition.Hud && !transition.Game.IsShuttingDown();

    private static IEnumerator Play(Transition transition, NotificationHud.Notice notice)
    {
        bool holdPhoto = holdDeathPhoto.Value;
        try
        {
            yield return new WaitForSecondsRealtime(LiveCameraDuration);
            if (!Active(transition)) yield break;
            transition.HideInterface();
            yield return new WaitForEndOfFrame();
            if (!Active(transition)) yield break;

            transition.Frame = new DeathFrame(artwork, transition.Hud.m_healthText.font, notice);
            transition.Frame.Capture();
            // The final camera frame is in the overlay before Valheim changes its streaming position.
            transition.Game.RequestRespawn(0f, true);
            yield return null;
            float presentedAt = Time.unscaledTime;
            while (Active(transition) && (!transition.Spawned ||
                (holdPhoto && Time.unscaledTime - Mathf.Max(presentedAt, transition.Frame.PhotoReadyAt) < MinimumPhotoDuration)))
            {
                transition.Frame.Animate(Time.unscaledTime - presentedAt);
                yield return null;
            }

            if (!Active(transition)) yield break;
            float fadeAt = Time.unscaledTime;
            while (Active(transition))
            {
                float age = Time.unscaledTime - fadeAt;
                if (age >= FadeToBlackDuration) break;
                transition.Frame.Animate(Time.unscaledTime - presentedAt);
                transition.Frame.SetDarkness(age / FadeToBlackDuration);
                yield return null;
            }

            if (!Active(transition)) yield break;
            transition.Frame.Reveal();
            transition.RestoreInterface();
            yield return null;

            float revealAt = Time.unscaledTime;
            while (Active(transition))
            {
                float age = Time.unscaledTime - revealAt;
                if (age >= FadeFromBlackDuration) break;
                transition.Frame.SetDarkness(1f - age / FadeFromBlackDuration);
                yield return null;
            }
        }
        finally
        {
            if (current == transition) Reset();
        }
    }

    [HarmonyPatch(typeof(Game), nameof(Game.RequestRespawn)), HarmonyPrefix]
    private static void BeforeRequest(bool __1)
    {
        if (!__1) Reset();
    }

    [HarmonyPatch(typeof(Game), "FindSpawnPoint"), HarmonyPrefix]
    private static void BeforeFindSpawnPoint(Game __instance, out float? __state)
    {
        __state = null;
        var transition = current;
        if (transition == null || transition.Game != __instance || !Active(transition) ||
            __instance.m_respawnLoadDuration <= 0f || Time.unscaledTime < transition.NextBedCheck) return;

        var profile = __instance.GetPlayerProfile();
        if (!profile.HaveCustomSpawnPoint()) return;
        var point = profile.GetCustomSpawnPoint();
        if (!ZoneSystem.instance.IsZoneLoaded(point)) return;

        transition.NextBedCheck = Time.unscaledTime + 0.15f;
        // A confirmed bed can spawn as soon as the area is ready. Keep the native grace period for a missing bed.
        if (!FindBedNearby(__instance, point, 5f)) return;
        __state = __instance.m_respawnLoadDuration;
        __instance.m_respawnLoadDuration = 0f;
    }

    [HarmonyPatch(typeof(Game), "FindSpawnPoint"), HarmonyFinalizer]
    private static void RestoreSpawnDelay(Game __instance, float? __state)
    {
        if (__state.HasValue) __instance.m_respawnLoadDuration = __state.Value;
    }

    [HarmonyPatch(typeof(Game), "SpawnPlayer"), HarmonyPostfix]
    private static void AfterSpawn(Game __instance)
    {
        if (current?.Game == __instance) current.Spawned = true;
    }

    [HarmonyPatch(typeof(Player), "TakeInput"), HarmonyPostfix]
    private static void BlockInputBehindPhoto(Player __instance, ref bool __result)
    {
        if (current != null && current.Spawned && __instance == Player.m_localPlayer && Active(current)) __result = false;
    }

    [HarmonyPatch(typeof(Game), "OnDestroy"), HarmonyPrefix]
    private static void OnGameDestroyed(Game __instance)
    {
        if (current?.Game == __instance) Reset();
    }

    [HarmonyPatch(typeof(Hud), "UpdateBlackScreen"), HarmonyPrefix]
    private static bool SuppressLoadingScreen(Hud __instance)
    {
        if (current == null || __instance != current.Hud || !Active(current)) return true;
        __instance.m_loadingScreen.alpha = 0f;
        __instance.m_loadingScreen.gameObject.SetActive(false);
        return false;
    }

    private sealed class Transition
    {
        internal readonly Game Game;
        internal readonly Hud Hud;
        private readonly HashSet<Canvas> hiddenCanvases = new();
        internal DeathFrame Frame;
        internal float NextBedCheck;
        internal bool Spawned;

        internal Transition(Game game, Hud hud)
        {
            Game = game;
            Hud = hud;
        }

        internal void HideInterface()
        {
            // The scaled 3D viewport also uses a Canvas to present the camera's render texture.
            foreach (var canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!canvas.enabled || canvas.GetComponentInChildren<FrameBufferScaler>(true)) continue;
                hiddenCanvases.Add(canvas);
                canvas.enabled = false;
            }
        }

        internal void RestoreInterface()
        {
            foreach (var canvas in hiddenCanvases)
                if (canvas) canvas.enabled = true;
            hiddenCanvases.Clear();
        }
    }
}
