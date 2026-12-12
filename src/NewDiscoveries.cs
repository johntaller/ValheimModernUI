using System;
using System.Collections.Generic;
using UnityEngine;

namespace ValheimNewUI;

// Keep unread entries independent of the capped, chronological journal history.
internal static class NewDiscoveries
{
    private const string Key = "ValheimNewUI.Unread";
    private static readonly HashSet<string> unread = new(StringComparer.Ordinal);
    // Look up raw item names without constructing a new ID per slot every frame.
    private static readonly Dictionary<string, string> itemIds = new(StringComparer.Ordinal);
    private static Player owner;
    private static string stored;
    internal static int Revision { get; private set; }

    internal static IEnumerable<string> Unread
    {
        get
        {
            Sync();
            return unread;
        }
    }

    internal static int Count
    {
        get
        {
            Sync();
            return unread.Count;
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
        return unread.Contains(id);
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

    internal static void Record(Player player, string id)
    {
        if (player != Player.m_localPlayer) return;
        Sync();
        if (Add(id)) Save();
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
        bool show = item != null && itemIds.ContainsKey(item.m_shared.m_name);
        if (show && !frame) frame = GoldFrame.Create(parent, true);
        if (frame && frame.gameObject.activeSelf != show) frame.gameObject.SetActive(show);
    }
}
