using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace ValheimNewUI;

[HarmonyPatch]
internal static class LivePlayerMap
{
    private const string Rpc = "ValheimNewUI_MapPosition_v1";
    private static readonly Dictionary<ZDOID, Track> Tracks = new();
    private static readonly List<ZDOID> Removed = new();
    private static ZRoutedRpc route;
    private static bool active;
    private static float nextCheck, lastSend, nextCleanup;
    private static Vector3 sent;
    private static PortalBeam large;

    internal static void Refresh(bool enabled)
    {
        var net = ZNet.instance;
        var current = ZRoutedRpc.instance;
        active = enabled && net && current != null && !Game.m_noMap;
        if (route != current)
        {
            route = current;
            route?.Register<ZDOID, Vector3, bool>(Rpc, Receive);
            Reset();
        }
        if (!active)
        {
            Reset();
            return;
        }

        float now = Time.unscaledTime;
        if (now < nextCheck) return;
        nextCheck = now + 0.125f;
        if (now >= nextCleanup)
        {
            nextCleanup = now + 1;
            foreach (var id in Tracks.Keys)
                if (!Public(id)) Removed.Add(id);
            foreach (var id in Removed) Tracks.Remove(id);
            Removed.Clear();
        }
        var player = Player.m_localPlayer;
        if (!player || player.IsTeleporting() || !CanSend(player)) return;
        var position = player.transform.position;
        if (now - lastSend >= 1 || (position - sent).sqrMagnitude >= 0.01f)
            Send(player, position, false);
    }

    private static void Reset()
    {
        if (Tracks.Count != 0) Tracks.Clear();
        nextCheck = nextCleanup = lastSend = 0;
        if (large) Object.Destroy(large.gameObject);
        large = null;
    }

    private static bool CanSend(Player player) => active && ZNet.instance.IsReferencePositionPublic()
        && ZNet.instance.GetPlayerList().Count > 1 && !player.GetZDOID().IsNone();

    [HarmonyPatch(typeof(Player), nameof(Player.TeleportTo)), HarmonyPostfix]
    private static void Teleport(Player __instance, Vector3 __0, bool __result)
    {
        if (__result && __instance == Player.m_localPlayer && CanSend(__instance))
            Send(__instance, __0, true);
    }

    private static void Send(Player player, Vector3 position, bool teleport)
    {
        sent = position;
        lastSend = Time.unscaledTime;
        route.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, player.GetZDOID(), position, teleport);
    }

    private static bool Public(ZDOID id)
    {
        foreach (var info in ZNet.instance.GetPlayerList())
            if (info.m_characterID == id) return info.m_publicPosition;
        return false;
    }

    private static void Receive(long sender, ZDOID id, Vector3 position, bool teleport)
    {
        if (!active || sender == ZNet.GetUID() || id.IsNone() || id.UserID != sender
            || !float.IsFinite(position.sqrMagnitude) || position.sqrMagnitude > 1e10f || !Public(id)) return;
        var track = Get(id);
        track.Sample = position;
        track.Received = Time.unscaledTime;
        if (teleport && track.Initialized) track.Begin(position);
    }

    private static Track Get(ZDOID id)
    {
        if (!Tracks.TryGetValue(id, out var track)) Tracks.Add(id, track = new Track());
        return track;
    }

    private sealed class Track
    {
        internal Vector3 Position, Sample, From, To, Bend;
        internal float Received = -100, Progress = 1;
        internal bool Initialized;
        private float start, duration, holdUntil, lastLive = -100;
        private int frame = -1;
        private Vector3 previousList;

        internal void Begin(Vector3 target)
        {
            From = Position;
            To = target;
            // Keep the arc on the same side of the route in both directions.
            var delta = To - From;
            Bend = new Vector3(-delta.z, 0, delta.x) * (delta.x < 0 || (delta.x == 0 && delta.z < 0) ? -0.18f : 0.18f);
            start = Time.unscaledTime;
            duration = Mathf.Clamp(Mathf.Sqrt(Utils.DistanceXZ(From, To)) * 0.065f, 0.65f, 3.9f);
            Progress = 0;
            holdUntil = start + 8;
        }

        internal Vector3 Update(ZNet.PlayerInfo info)
        {
            if (frame == Time.frameCount) return Position;
            frame = Time.frameCount;
            float now = Time.unscaledTime;
            var instance = ZNetScene.instance ? ZNetScene.instance.FindInstance(info.m_characterID) : null;
            bool fresh = now - Received < 1.6f;
            Vector3 target = instance ? instance.transform.position : info.m_position;
            if (fresh && (!instance || now < holdUntil)) target = Sample;
            if (instance || fresh) lastLive = now;
            else if (info.m_position != previousList) lastLive = -100;
            // Do not fly back to a stale player list while a remote zone is loading.
            if (Initialized && Progress >= 1 && now < holdUntil && !fresh &&
                Utils.DistanceXZ(target, From) < Utils.DistanceXZ(target, To)) target = To;
            if (Initialized && Progress >= 1 && !fresh && !instance
                && now - lastLive < 4.5f) target = Position;
            previousList = info.m_position;
            if (!Initialized)
            {
                Initialized = true;
                return Position = target;
            }
            if (Progress >= 1 && Utils.DistanceXZ(Position, target) > 80) Begin(target);
            if (Progress < 1)
            {
                Progress = Mathf.Clamp01((now - start) / duration);
                float t = Mathf.SmoothStep(0, 1, Progress);
                return Position = Vector3.Lerp(From, To, t) + Bend * PortalBeam.Arc(t);
            }
            if ((target - Position).sqrMagnitude < 0.0004f) return Position = target;
            return Position = Vector3.Lerp(Position, target, 1 - Mathf.Exp(-Time.unscaledDeltaTime * 16));
        }
    }

    // Keep vanilla's public-only list, names, pin lifecycle and dirty checks. Only
    // change the positions consumed here, never the shared network PlayerInfo.
    [HarmonyPatch(typeof(Minimap), "UpdatePlayerPins"), HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> Positions(IEnumerable<CodeInstruction> instructions)
    {
        var field = AccessTools.Field(typeof(ZNet.PlayerInfo), nameof(ZNet.PlayerInfo.m_position));
        var move = AccessTools.Method(typeof(Vector3), nameof(Vector3.MoveTowards));
        foreach (var instruction in instructions)
        {
            if (instruction.LoadsField(field))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(LivePlayerMap), nameof(Position));
            }
            else if (instruction.Calls(move))
                instruction.operand = AccessTools.Method(typeof(LivePlayerMap), nameof(Move));
            yield return instruction;
        }
    }

    private static Vector3 Position(ZNet.PlayerInfo info) =>
        active ? Get(info.m_characterID).Update(info) : info.m_position;

    private static Vector3 Move(Vector3 from, Vector3 to, float step) =>
        active ? to : Vector3.MoveTowards(from, to, step);

    internal static Vector3 Displayed(ZNet.PlayerInfo info) =>
        Tracks.TryGetValue(info.m_characterID, out var track) && track.Initialized ? track.Position : info.m_position;

    [HarmonyPatch(typeof(Minimap), "UpdatePlayerPins"), HarmonyPostfix]
    private static void Draw(Minimap __instance, Minimap.MapMode ___m_mode, bool[] ___m_visibleIconTypes,
        List<ZNet.PlayerInfo> ___m_tempPlayerInfo)
    {
        if (!active) return;
        if (large) large.Clear();
        if (Small) Small.Clear();
        if (!___m_visibleIconTypes[(int)Minimap.PinType.Player]) return;
        foreach (var info in ___m_tempPlayerInfo)
        {
            if (!Tracks.TryGetValue(info.m_characterID, out var track) || track.Progress >= 1) continue;
            bool big = ___m_mode == Minimap.MapMode.Large;
            var image = big ? __instance.m_mapImageLarge : __instance.m_mapImageSmall;
            if (big && !large) large = PortalBeam.Create(image.rectTransform, false);
            var beam = big ? large : Small;
            if (beam) beam.Add(__instance, image.uvRect, track.From, track.To, track.Bend, track.Progress);
        }
    }

    internal static PortalBeam Small;
}
