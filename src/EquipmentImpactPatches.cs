using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace ValheimNewUI;

[HarmonyPatch]
internal static class EquipmentImpactPatches
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(Attack), "DoMeleeAttack");
        yield return AccessTools.Method(typeof(Attack), "DoAreaAttack");
        foreach (var method in AccessTools.GetDeclaredMethods(typeof(Attack)))
        {
            if (method.Name.StartsWith("<DoAreaAttack>g__checkHits|", StringComparison.Ordinal))
                yield return method;
        }
        yield return AccessTools.Method(typeof(Projectile), nameof(Projectile.OnHit));
        yield return AccessTools.Method(typeof(Aoe), "OnHit", new[] { typeof(Collider), typeof(Vector3) });
        yield return AccessTools.Method(typeof(Humanoid), "BlockAttack");
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        bool block = original.DeclaringType == typeof(Humanoid);
        var call = block
            ? AccessTools.Method(typeof(HitData), nameof(HitData.BlockDamage))
            : AccessTools.Method(typeof(IDestructible), nameof(IDestructible.Damage));
        var replacement = AccessTools.Method(typeof(EquipmentImpactPatches), block ? nameof(BlockDamage) : nameof(HitTarget));
        var item = AccessTools.Field(original.DeclaringType, block ? "m_leftItem"
            : original.DeclaringType == typeof(Aoe) ? "m_itemData" : "m_weapon");

        foreach (var instruction in instructions)
        {
            if (!instruction.Calls(call) || item == null)
            {
                yield return instruction;
                continue;
            }

            var source = new CodeInstruction(OpCodes.Ldarg_0);
            source.labels.AddRange(instruction.labels);
            source.blocks.AddRange(instruction.blocks);
            yield return source;
            if (block) yield return new CodeInstruction(OpCodes.Ldarg_0);
            yield return new CodeInstruction(OpCodes.Ldfld, item);
            yield return new CodeInstruction(OpCodes.Call, replacement);
        }
    }

    private static void HitTarget(IDestructible target, HitData hit, ItemDrop.ItemData weapon)
    {
        // The native damage call follows collision, friendly-fire and hit selection.
        int quality = weapon?.m_quality ?? 0;
        var point = hit.m_point;
        var outward = -hit.m_dir;
        bool show = quality >= 5 && weapon.IsWeapon() && Player.m_localPlayer
            && hit.GetAttacker() == Player.m_localPlayer;
        target.Damage(hit);
        if (show) EquipmentImpactSync.Publish(point, outward, quality, shield: false);
    }

    private static void BlockDamage(HitData hit, float amount, Humanoid defender, ItemDrop.ItemData shield)
    {
        var point = hit.m_point;
        var outward = -hit.m_dir.normalized;
        hit.BlockDamage(amount);

        // Valheim calls BlockDamage only after the stamina and stagger checks succeed.
        if (amount <= 0f || defender is not Player player || player != Player.m_localPlayer) return;
        if (shield == null || shield.m_quality < 5 || shield.m_shared.m_itemType != ItemDrop.ItemData.ItemType.Shield) return;
        if (outward == Vector3.zero) outward = player.transform.forward;
        EquipmentImpactSync.Publish(EquipmentQualityEffects.ShieldContact(player, point, outward),
            outward, shield.m_quality, shield: true);
    }
}
