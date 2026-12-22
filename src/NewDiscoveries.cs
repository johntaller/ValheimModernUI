using System;
using System.Collections.Generic;
using UnityEngine;
using HarmonyLib;

namespace ValheimNewUI;

// Keep unread entries independent of the chronological journal history.
internal static class NewDiscoveries
{
    private const string Key = "ValheimNewUI.Unread";
    private static readonly HashSet<string> unread = new(StringComparer.Ordinal);
    // Look up raw item names without constructing a new ID per slot every frame.
    private static readonly Dictionary<string, string> itemIds = new(StringComparer.Ordinal);
    private static Player owner;
    private static string stored;
    internal static int Revision { get; private set; }
    internal static int Announcements { get; private set; }

    private static readonly HashSet<string> visible = new(StringComparer.Ordinal);
    private static readonly HashSet<string> catalog = new(StringComparer.Ordinal);
    private static readonly HashSet<string> materials = new(StringComparer.Ordinal);
    private static ObjectDB database;
    private static int checkedRevision = -1;

    internal static bool IsMaterial(string id) => materials.Contains(id);
    internal static bool KnownItem(Player player, string name) =>
        player.IsMaterialKnown(name) || player.IsRecipeKnown(name);

    internal static IEnumerable<string> Unread => Visible();
    internal static int Count => Visible().Count;

    // Unread flags can outlive a knowledge reset or a removed mod. Never advertise
    // a record the character cannot open, and retain its flag until rediscovery.
    private static HashSet<string> Visible()
    {
        Sync();
        var db = ObjectDB.instance;
        if (checkedRevision == Revision && database == db) return visible;
        visible.Clear();
        if (!owner || !db) return visible;
        if (database != db)
        {
            database = db;
            catalog.Clear();
            materials.Clear();
            foreach (var prefab in db.m_items)
            {
                if (!prefab || !prefab.TryGetComponent<ItemDrop>(out var drop)) continue;
                var shared = drop.m_itemData.m_shared;
                string id = "item:" + shared.m_name;
                if (shared.m_itemType != ItemDrop.ItemData.ItemType.Trophy) catalog.Add(id);
                if (shared.m_itemType == ItemDrop.ItemData.ItemType.Material) materials.Add(id);
                if (!shared.m_buildPieces) continue;
                foreach (var obj in shared.m_buildPieces.m_pieces)
                    if (obj && obj.TryGetComponent<Piece>(out var piece) && piece.m_enabled)
                        catalog.Add("building:" + piece.m_name);
            }
        }
        checkedRevision = Revision;
        bool texts = false;
        foreach (var id in unread)
        {
            if (id.StartsWith("text:", StringComparison.Ordinal)) texts = true;
            else if (catalog.Contains(id) && (id.StartsWith("item:", StringComparison.Ordinal)
                ? KnownItem(owner, id.Substring(5)) : owner.IsRecipeKnown(id.Substring(9))))
                visible.Add(id);
        }
        if (texts)
            foreach (var pair in owner.GetKnownTexts())
                if (unread.TryGetValue("text:" + pair.Key, out string id)) visible.Add(id);
        return visible;
    }

    [HarmonyPatch]
    private static class KnowledgeReset
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Player), nameof(Player.ResetCharacterKnownItems));
            yield return AccessTools.Method(typeof(Player), nameof(Player.ResetCharacter));
        }

        private static void Postfix(Player __instance)
        {
            if (__instance == Player.m_localPlayer) Revision++;
        }
    }

    internal static void Sync()
    {
        var player = Player.m_localPlayer;
        string value = null;
        if (player) player.m_customData.TryGetValue(Key, out value);
        if (ReferenceEquals(player, owner) && stored == value) return;
        owner = player;
        stored = value;
        unread.Clear();
        itemIds.Clear();
        if (!string.IsNullOrEmpty(value))
            foreach (string id in value.Split('|')) Add(Uri.UnescapeDataString(id));
        Revision++;
    }

    internal static bool Has(string id)
    {
        Sync();
        return Visible().Contains(id);
    }

    private static bool Add(string id)
    {
        if (!unread.Add(id)) return false;
        if (id.StartsWith("item:", StringComparison.Ordinal)) itemIds[id.Substring(5)] = id;
        return true;
    }

    internal static void Hover(ItemDrop.ItemData item)
    {
        if (item != null && itemIds.TryGetValue(item.m_shared.m_name, out var id)) Read(id);
    }

    internal static void RecipeKnown(Player player, string id)
    {
        if (player == owner && unread.Contains(id)) Revision++;
    }

    internal static void Record(Player player, string id)
    {
        if (player != Player.m_localPlayer) return;
        Sync();
        if (!Add(id))
        {
            Revision++;
            return;
        }
        Save();
        // QueueUnlockMsg also covers station upgrades and other notices with no journal entry.
        if (Visible().Contains(id)) Announcements++;
    }

    internal static void ReadSection(HashSet<string> ids)
    {
        Sync();
        if (unread.RemoveWhere(ids.Contains) == 0) return;
        foreach (var id in ids)
            if (id.StartsWith("item:", StringComparison.Ordinal)) itemIds.Remove(id.Substring(5));
        Save();
    }

    internal static void Read(string id)
    {
        Sync();
        if (!unread.Remove(id)) return;
        if (id.StartsWith("item:", StringComparison.Ordinal)) itemIds.Remove(id.Substring(5));
        Save();
    }

    private static void Save()
    {
        Revision++;
        if (unread.Count == 0)
        {
            owner.m_customData.Remove(Key);
            stored = null;
            return;
        }
        var values = new List<string>(unread.Count);
        foreach (var id in unread) values.Add(Uri.EscapeDataString(id));
        owner.m_customData[Key] = stored = string.Join("|", values);
    }

    internal static void Slot(ref GoldFrame frame, Transform parent, ItemDrop.ItemData item)
    {
        bool show = item != null && itemIds.TryGetValue(item.m_shared.m_name, out var id) && Has(id);
        if (show && !frame) frame = GoldFrame.Create(parent, true);
        if (frame && frame.gameObject.activeSelf != show) frame.gameObject.SetActive(show);
    }
}
