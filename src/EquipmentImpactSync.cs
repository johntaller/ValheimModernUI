using HarmonyLib;
using UnityEngine;

namespace ValheimNewUI;

[HarmonyPatch]
internal static class EquipmentImpactSync
{
    private const string ImpactRpc = "ValheimNewUI_EquipmentImpact_v1";
    private const byte Gold = 1;
    private const byte Shield = 2;
    private const int PacketSize = 6 * sizeof(float) + sizeof(byte);
    // Allow room for the observer's camera and for movement between position updates.
    private const float ObserverDistance = EquipmentImpactEffects.ViewDistance + 16f;
    private static ZRoutedRpc route;

    [HarmonyPatch(typeof(ZNet), "Awake"), HarmonyPostfix]
    private static void Register(ZRoutedRpc ___m_routedRpc)
    {
        route = ___m_routedRpc;
        route?.Register<ZPackage>(ImpactRpc, Receive);
    }

    [HarmonyPatch(typeof(ZNet), "OnDestroy"), HarmonyPrefix]
    private static void Leave(ZRoutedRpc ___m_routedRpc)
    {
        if (route == ___m_routedRpc) Dispose();
    }

    internal static void Publish(Vector3 point, Vector3 outward, int quality, bool shield)
    {
        EquipmentImpactEffects.Play(point, outward, quality, shield);
        var net = ZNet.instance;
        var players = ZDOMan.instance;
        if (route == null || !net || players == null || net.GetPeerConnections() == 0) return;

        long local = ZNet.GetUID();
        ZPackage packet = null;
        foreach (var info in net.GetPlayerList())
        {
            var id = info.m_characterID;
            if (id.IsNone() || id.UserID == local) continue;
            var observer = players.GetZDO(id);
            if (observer == null || !((observer.GetPosition() - point).sqrMagnitude <= ObserverDistance * ObserverDistance))
                continue;

            if (packet == null)
            {
                packet = new ZPackage();
                packet.Write(point);
                packet.Write(outward.normalized);
                packet.Write((byte)((quality >= 6 ? Gold : 0) | (shield ? Shield : 0)));
            }
            route.InvokeRoutedRPC(id.UserID, ImpactRpc, packet);
        }
    }

    private static void Receive(long sender, ZPackage packet)
    {
        if (route == null || !Player.m_localPlayer || sender == ZNet.GetUID()
            || packet == null || packet.Size() - packet.GetPos() != PacketSize) return;

        var point = packet.ReadVector3();
        var outward = packet.ReadVector3();
        byte kind = packet.ReadByte();
        if (kind > (Gold | Shield) || !(outward.sqrMagnitude <= 1.01f)) return;
        EquipmentImpactEffects.Play(point, outward, (kind & Gold) != 0 ? 6 : 5, (kind & Shield) != 0);
    }

    internal static void Dispose() => route = null;
}
