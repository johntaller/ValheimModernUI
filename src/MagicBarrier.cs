using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ValheimNewUI;

// Only change the local player's live instance. The network prefab and hit/break effects stay intact.
internal sealed class MagicBarrier
{
    private static readonly int StaffShield = "Staff_shield".GetStableHashCode();
    private static readonly AccessTools.FieldRef<StatusEffect, GameObject[]> Effects =
        AccessTools.FieldRefAccess<StatusEffect, GameObject[]>("m_startEffectInstances");
    private static readonly AccessTools.FieldRef<SE_Shield, float> Damage =
        AccessTools.FieldRefAccess<SE_Shield, float>("m_damage");
    private static readonly AccessTools.FieldRef<SE_Shield, float> Capacity =
        AccessTools.FieldRefAccess<SE_Shield, float>("m_totalAbsorbDamage");

    private readonly BarrierMesh geometry = new();
    private GameObject source, outline;
    private Renderer[] hidden;
    private Light light;
    private Material material;
    private Mesh mesh;
    private float lastWear = -1;

    internal void Refresh(Player player)
    {
        var shield = player ? player.GetSEMan()?.GetStatusEffect(StaffShield) as SE_Shield : null;
        GameObject effect = null;
        if (shield && Effects(shield) is { } instances)
        {
            foreach (var go in instances)
                if (go && (go == source || go.name == "vfx_StaffShield(Clone)"))
                {
                    effect = go;
                    break;
                }
        }
        if (!effect || source != effect) Release();
        if (!effect) return;
        if (!source)
        {
            var shader = Shader.Find("Sprites/Default");
            if (!shader) return;
            source = effect;
            mesh = new Mesh { name = "NewUI_Barrier" };
            material = new Material(shader) { name = "NewUI_Barrier" };
            hidden = System.Array.FindAll(source.GetComponentsInChildren<Renderer>(true), r => !r.forceRenderingOff);
            foreach (var r in hidden) r.forceRenderingOff = true;
            light = source.GetComponentInChildren<Light>();
            if (light && light.enabled) light.enabled = false;
            else light = null;

            outline = new GameObject("NewUI_Barrier") { layer = source.layer };
            outline.transform.SetParent(source.transform, false);
            outline.transform.localScale = Vector3.one * 1.09f;
            outline.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = outline.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        var camera = Utils.GetMainCamera();
        if (camera) outline.transform.rotation = camera.transform.rotation;
        float wear = Capacity(shield) > 0 ? Mathf.Clamp01(Damage(shield) / Capacity(shield)) : 0;
        if (wear == lastWear) return;
        geometry.Build(mesh, wear);
        lastWear = wear;
    }

    internal void Release()
    {
        if (hidden == null) return;
        foreach (var r in hidden) if (r) r.forceRenderingOff = false;
        if (light) light.enabled = true;
        if (outline) Object.Destroy(outline);
        Object.Destroy(mesh);
        Object.Destroy(material);
        hidden = null;
        source = outline = null;
        lastWear = -1;
    }
}
