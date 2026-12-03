using UnityEngine;
using UnityEngine.Rendering;

namespace ValheimNewUI;

internal sealed class EquipmentImpactEffects : MonoBehaviour
{
    internal const float ViewDistance = 64f;
    private const float ArcWidth = 0.062f;
    private const int RingSegments = 24;
    private static EquipmentImpactEffects instance;

    private sealed class Flash
    {
        internal Light Light;
        internal LineRenderer Arc;
        internal LineRenderer Ring;
        internal Vector3 Center, Tangent, Bitangent;
        internal Color Color;
        internal float Radius;
        internal float Intensity;
        internal float Duration;
        internal float EndsAt;
    }

    private readonly Flash[] flashes = new Flash[6];
    private readonly System.Random random = new();
    private ParticleSystem sparks;
    private int nextFlash;

    internal static void Play(Vector3 point, Vector3 outward, int quality, bool shield)
    {
        var camera = GameCamera.instance;
        if (!camera || !((point - camera.transform.position).sqrMagnitude <= ViewDistance * ViewDistance)) return;
        if (!instance)
        {
            var material = EquipmentQualityEffects.GetParticleMaterial();
            if (!material) return;
            instance = new GameObject("NewUI_EquipmentImpacts").AddComponent<EquipmentImpactEffects>();
            instance.Setup(material);
        }
        instance.Burst(point, outward, (camera.transform.position - point).normalized, quality, shield);
    }

    private void Setup(Material material)
    {
        sparks = gameObject.AddComponent<ParticleSystem>();
        sparks.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = sparks.main;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.gravityModifier = 0.23f;
        main.maxParticles = 512;
        var emission = sparks.emission;
        emission.enabled = false;
        var shape = sparks.shape;
        shape.enabled = false;
        var size = sparks.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(0.22f, 0.92f), new Keyframe(1f, 0f)));
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.88f, 0.33f), new GradientAlphaKey(0f, 1f) });
        var color = sparks.colorOverLifetime;
        color.enabled = true;
        color.color = fade;

        var renderer = GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        sparks.Play(false);
    }

    private void Burst(Vector3 point, Vector3 outward, Vector3 towardCamera, int quality, bool shield)
    {
        bool gold = quality >= 6;
        var color = ItemQualityBadge.Tint(gold ? 6 : 5);
        var highlight = Color.Lerp(color, new Color(1f, 0.98f, 0.84f), gold ? 0.84f : 0.60f);
        outward = outward.normalized;
        if (outward == Vector3.zero) outward = Vector3.up;
        var tangent = Vector3.Cross(outward, Mathf.Abs(outward.y) < 0.90f ? Vector3.up : Vector3.right).normalized;
        var bitangent = Vector3.Cross(outward, tangent);
        var center = point + outward * 0.09f + towardCamera * 0.12f;
        // Bring the bright core to the visible side of the contact surface.
        sparks.Emit(new ParticleSystem.EmitParams
        {
            position = center,
            velocity = Vector3.zero,
            startSize = gold ? 1.10f : 0.80f,
            startLifetime = gold ? 0.35f : 0.29f,
            startColor = highlight
        }, 1);
        int count = gold ? 46 : 24;

        for (int i = 0; i < count; i++)
        {
            float angle = Range(0f, Mathf.PI * 2f);
            var radial = tangent * Mathf.Cos(angle) + bitangent * Mathf.Sin(angle);
            var direction = radial * Range(0.52f, 1f) + outward * Range(0.18f, shield ? 0.62f : 0.94f);
            sparks.Emit(new ParticleSystem.EmitParams
            {
                position = center + radial * Range(0.01f, shield ? 0.21f : 0.13f),
                velocity = direction * Range(1.05f, gold ? 3.60f : 2.80f),
                startSize = Range(0.074f, gold ? 0.192f : 0.145f),
                startLifetime = Range(0.39f, gold ? 0.86f : 0.69f),
                startColor = Color.Lerp(color, highlight, Range(0f, 1f))
            }, 1);
        }

        var flash = flashes[nextFlash] ??= CreateFlash();
        nextFlash = (nextFlash + 1) % flashes.Length;
        flash.Duration = gold ? 0.43f : 0.34f;
        flash.EndsAt = Time.time + flash.Duration;
        flash.Intensity = gold ? 5.2f : 2.25f;
        flash.Light.transform.position = center + outward * 0.12f;
        flash.Light.color = color;
        flash.Light.intensity = flash.Intensity;
        flash.Light.range = gold ? 2.5f : 1.55f;
        flash.Light.enabled = true;

        flash.Center = center;
        flash.Tangent = tangent;
        flash.Bitangent = bitangent;
        flash.Color = Color.Lerp(color, highlight, 0.55f);
        flash.Radius = (gold ? 0.91f : 0.69f) * (shield ? 1.24f : 1f);
        flash.Ring.enabled = true;
        UpdateRing(flash, 1f);

        flash.Arc.enabled = gold;
        if (!gold) return;

        var span = (tangent + bitangent * Range(-0.75f, 0.75f)).normalized;
        var rise = Vector3.Cross(outward, span);
        var start = center + outward * 0.07f;
        for (int i = 0; i < flash.Arc.positionCount; i++)
        {
            float t = i / (flash.Arc.positionCount - 1f);
            float offset = (i % 2 == 0 ? 1f : -1f) * Range(0.09f, 0.26f);
            flash.Arc.SetPosition(i, start + span * ((t - 0.5f) * (shield ? 1.40f : 1.22f))
                + rise * offset * Mathf.Sin(t * Mathf.PI));
        }
        flash.Arc.widthMultiplier = ArcWidth;
    }

    private Flash CreateFlash()
    {
        var host = new GameObject("NewUI_ImpactFlash");
        host.transform.SetParent(transform, false);
        var light = host.AddComponent<Light>();
        light.type = LightType.Point;
        light.renderMode = LightRenderMode.ForcePixel;
        light.shadows = LightShadows.None;
        var arc = CreateLine(host.transform, "Arc", 6);
        arc.widthCurve = new AnimationCurve(new Keyframe(0f, 0.12f), new Keyframe(0.32f, 1f),
            new Keyframe(0.68f, 1f), new Keyframe(1f, 0.12f));
        arc.startColor = arc.endColor = new Color(1f, 0.93f, 0.60f);
        var ring = CreateLine(host.transform, "Ring", RingSegments);
        ring.loop = true;
        return new Flash { Light = light, Arc = arc, Ring = ring };
    }

    private LineRenderer CreateLine(Transform parent, string name, int points)
    {
        var host = new GameObject(name);
        host.transform.SetParent(parent, false);
        var line = host.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.sharedMaterial = EquipmentQualityEffects.GetArcMaterial();
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.positionCount = points;
        return line;
    }

    private static void UpdateRing(Flash flash, float fade)
    {
        float radius = Mathf.Lerp(flash.Radius, 0.24f, fade * fade);
        for (int i = 0; i < RingSegments; i++)
        {
            float angle = i * (2f * Mathf.PI / RingSegments);
            var radial = flash.Tangent * Mathf.Cos(angle) + flash.Bitangent * Mathf.Sin(angle);
            flash.Ring.SetPosition(i, flash.Center + radial * radius);
        }
        var color = flash.Color;
        color.a = fade * 0.85f;
        flash.Ring.startColor = flash.Ring.endColor = color;
        flash.Ring.widthMultiplier = Mathf.Lerp(0.014f, 0.068f, fade);
    }

    private void LateUpdate()
    {
        float now = Time.time;
        foreach (var flash in flashes)
        {
            if (flash == null || !flash.Light.enabled) continue;
            float fade = Mathf.Clamp01((flash.EndsAt - now) / flash.Duration);
            flash.Light.enabled = flash.Ring.enabled = fade > 0f;
            if (fade > 0f)
            {
                flash.Light.intensity = flash.Intensity * fade * (0.50f + fade * 0.50f);
                UpdateRing(flash, fade);
            }
            if (!flash.Arc.enabled) continue;
            flash.Arc.widthMultiplier = ArcWidth * fade;
            flash.Arc.enabled = fade > 0f;
        }
    }

    private float Range(float min, float max) => min + (float)random.NextDouble() * (max - min);

    internal static void Dispose()
    {
        if (!instance) return;
        instance.gameObject.SetActive(false);
        Destroy(instance.gameObject);
        instance = null;
    }
}
