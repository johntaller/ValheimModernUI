using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ValheimNewUI;

[HarmonyPatch]
internal sealed class MagicBarrier
{
    private static readonly int StaffShield = "Staff_shield".GetStableHashCode();
    private static readonly int Prefab = "vfx_StaffShield".GetStableHashCode();
    private static readonly int WearKey = "ValheimNewUI.StaffShieldWear".GetStableHashCode();
    private static readonly AccessTools.FieldRef<StatusEffect, GameObject[]> Effects =
        AccessTools.FieldRefAccess<StatusEffect, GameObject[]>("m_startEffectInstances");
    private static readonly AccessTools.FieldRef<SE_Shield, float> Damage =
        AccessTools.FieldRefAccess<SE_Shield, float>("m_damage");
    private static readonly AccessTools.FieldRef<SE_Shield, float> Capacity =
        AccessTools.FieldRefAccess<SE_Shield, float>("m_totalAbsorbDamage");

    private static readonly List<MagicBarrier> Active = new();
    private readonly ZNetView view;
    // The animation is common to all shields. Only the damage mesh varies per player.
    private static readonly BarrierMesh Geometry = new();
    private static Material material;
    private static BarrierSurface surface;
    private static int visibleCount;
    private GameObject outline;
    private Renderer[] hidden;
    private Light light;
    private Mesh mesh;
    private float lastWear = -1;

    private MagicBarrier(ZNetView view) => this.view = view;

    // Track both newly cast shields and existing shields entering the network area.
    [HarmonyPatch(typeof(ZNetScene), nameof(ZNetScene.AddInstance)), HarmonyPostfix]
    private static void Added(ZDO __0, ZNetView __1)
    {
        if (__0.GetPrefab() == Prefab) Active.Add(new MagicBarrier(__1));
    }

    internal static void Refresh(bool enabled)
    {
        if (Active.Count == 0) return;
        var player = Player.m_localPlayer;
        var shield = player ? player.GetSEMan()?.GetStatusEffect(StaffShield) as SE_Shield : null;
        var camera = Utils.GetMainCamera();
        for (int i = Active.Count - 1; i >= 0; i--)
        {
            var barrier = Active[i];
            if (!barrier.view || !barrier.view.IsValid())
            {
                barrier.Release();
                Active.RemoveAt(i);
                continue;
            }

            float wear = barrier.GetWear(shield);
            if (enabled && camera && wear >= 0) barrier.Render(camera, wear);
            else barrier.Release();
        }
        surface?.Update(Time.time);
    }

    private float GetWear(SE_Shield shield)
    {
        var data = view.GetZDO();
        if (view.IsOwner() && shield && Effects(shield) is { } instances &&
            System.Array.IndexOf(instances, view.gameObject) >= 0)
        {
            float wear = Capacity(shield) > 0 ? Mathf.Clamp01(Damage(shield) / Capacity(shield)) : 0;
            int percent = Mathf.RoundToInt(wear * 100);
            if (data.GetInt(WearKey, -1) != percent) data.Set(WearKey, percent);
            return wear;
        }

        int remote = data.GetInt(WearKey, -1);
        if (remote >= 0) return Mathf.Clamp01(remote * .01f);

        // Vanilla peers don't publish durability. Only replace effects attached to players.
        var parent = data.GetConnectionZDOID(ZDOExtraData.ConnectionType.SyncTransform);
        var target = parent.IsNone() || !ZNetScene.instance ? null : ZNetScene.instance.FindInstance(parent);
        return target && target.TryGetComponent<Player>(out _) ? 0 : -1;
    }

    private void Render(Camera camera, float wear)
    {
        if (!outline)
        {
            if (visibleCount == 0)
            {
                var shader = Shader.Find("Sprites/Default");
                if (!shader) return;
                material = new Material(shader) { name = "NewUI_Barrier" };
                surface = new BarrierSurface();
            }
            visibleCount++;
            mesh = new Mesh { name = "NewUI_Barrier" };
            hidden = System.Array.FindAll(view.GetComponentsInChildren<Renderer>(true), r => !r.forceRenderingOff);
            foreach (var r in hidden) r.forceRenderingOff = true;
            light = view.GetComponentInChildren<Light>();
            if (light && light.enabled) light.enabled = false;
            else light = null;

            outline = AddMesh("NewUI_Barrier", view.transform, mesh);
            outline.transform.localScale = Vector3.one * 1.09f;
            AddMesh("NewUI_BarrierSurface", outline.transform, surface.Mesh);
        }
        outline.transform.rotation = camera.transform.rotation;
        if (wear == lastWear) return;
        Geometry.Build(mesh, wear);
        lastWear = wear;
    }

    private GameObject AddMesh(string name, Transform parent, Mesh shape)
    {
        var go = new GameObject(name) { layer = view.gameObject.layer };
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = shape;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return go;
    }

    internal static void ReleaseAll()
    {
        foreach (var barrier in Active) barrier.Release();
    }

    private void Release()
    {
        if (hidden == null) return;
        foreach (var r in hidden) if (r) r.forceRenderingOff = false;
        if (light) light.enabled = true;
        if (outline) Object.Destroy(outline);
        Object.Destroy(mesh);
        if (--visibleCount == 0)
        {
            Object.Destroy(surface.Mesh);
            Object.Destroy(material);
            surface = null;
        }
        hidden = null;
        lastWear = -1;
    }
}
