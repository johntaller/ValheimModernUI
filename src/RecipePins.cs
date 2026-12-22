using System;
using System.Collections.Generic;
using UnityEngine;

namespace ValheimNewUI;

// Attached to the item interface: one character list and one inventory-only snapshot feed both views.
internal sealed class RecipePins
{
    private const string SaveKey = "valheimnewui_recipe_pins";
    private const string BuildSaveKey = "valheimnewui_build_pins";
    private const string OnceSaveKey = "valheimnewui_once_pins";
    private const string BuildPrefix = "build::";
    internal const int MaxBuildCopies = 999;
    private readonly List<string> ids = new();
    private readonly List<Recipe> recipes = new();
    private readonly List<Piece> pieces = new();
    private readonly Dictionary<string, int> buildCounts = new(StringComparer.Ordinal);
    private readonly HashSet<string> once = new(StringComparer.Ordinal);
    private readonly List<RecipePinCost> costs = new();
    private readonly Dictionary<string, ItemDrop.ItemData> materials = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Name, int Quality), int> stock = new();
    private readonly List<(string Name, int Quality)> stockKeys = new();
    private Player owner;
    private ObjectDB database;
    private ZNetScene scene;
    private int databaseCount = -1;
    private float nextRead;
    private bool dirty;

    internal IReadOnlyList<string> Ids => ids;
    internal RecipePinPlan Plan { get; private set; }
    internal int Revision { get; private set; }
    internal int PinRevision { get; private set; }
    internal int Session { get; private set; }

    internal static bool CanEdit(InventoryGui gui) => gui && InventoryGui.IsVisible() &&
        !Menu.IsVisible() && !Console.IsVisible() && !(gui.m_variantDialog && gui.m_variantDialog.gameObject.activeSelf)
        && !(gui.m_splitDialog && gui.m_splitDialog.IsActive);

    internal static bool CanPin(Recipe recipe) => recipe && recipe.m_item && recipe.m_enabled && !recipe.m_noCraftOnlyUpgrade;

    internal static string Id(Recipe recipe) => Uri.EscapeDataString(recipe.name) + ":" + Uri.EscapeDataString(recipe.m_item.name);

    internal bool Contains(string id) => ids.Contains(id);
    internal bool IsPermanent(string id) => !once.Contains(id);
    internal bool IsPermanent(Piece piece) => IsPermanent(BuildId(piece));
    internal int BuildCount(Piece piece) => buildCounts.TryGetValue(BuildId(piece), out int count) ? count : 0;
    internal static bool CanPin(Piece piece) => piece && piece.m_enabled && !piece.m_repairPiece && !piece.m_removePiece &&
        !piece.m_harvest && Array.Exists(piece.m_resources ?? Array.Empty<Piece.Requirement>(), IsBuildMaterial);
    internal static bool IsBuildMaterial(Piece.Requirement cost) => cost != null && cost.m_resItem && cost.m_amount > 0;
    internal Piece BuildPiece(int index) => pieces[index];
    internal static string BuildId(Piece piece) => BuildPrefix + Uri.EscapeDataString(Utils.GetPrefabName(piece.gameObject));

    internal Sprite Icon(int index) => pieces[index] ? pieces[index].m_icon : Result(index)?.GetIcon();

    internal string Title(int index)
    {
        if (!ids[index].StartsWith(BuildPrefix, StringComparison.Ordinal))
            return Result(index) is ItemDrop.ItemData item ? JournalUi.Local(item.m_shared.m_name) :
                MenuStyle.Translate("Unavailable recipe", "Рецепт недоступен");
        string title = pieces[index] ? JournalUi.Local(pieces[index].m_name) :
            MenuStyle.Translate("Unavailable piece", "Постройка недоступна");
        return IsPermanent(ids[index]) ? title : $"{title} ×{buildCounts[ids[index]]}";
    }

    internal ItemDrop.ItemData Result(int index) => recipes[index] ? recipes[index].m_item.m_itemData : null;
    internal bool HasAlternatives(int index) => costs[index]?.AnyIngredient == true;
    internal ItemDrop.ItemData Material(string name) => materials.TryGetValue(name, out var item) ? item : null;

    internal void Refresh(Player player)
    {
        if (owner != player)
        {
            owner = player;
            ids.Clear();
            buildCounts.Clear();
            once.Clear();
            if (player && player.TryGetUniqueKeyValue(SaveKey, out var saved))
                foreach (string id in saved.Split('|'))
                    if (id.IndexOf(':') > 0 && !id.StartsWith(BuildPrefix, StringComparison.Ordinal) && !ids.Contains(id)) ids.Add(id);
            if (player && player.TryGetUniqueKeyValue(BuildSaveKey, out var savedBuild))
                foreach (string entry in savedBuild.Split('|'))
                {
                    int split = entry.IndexOf('=');
                    if (split <= BuildPrefix.Length || !entry.StartsWith(BuildPrefix, StringComparison.Ordinal) ||
                        !int.TryParse(entry.Substring(split + 1), out int savedCount) || savedCount < 1 || savedCount > MaxBuildCopies) continue;
                    string id = entry.Substring(0, split);
                    if (buildCounts.TryAdd(id, savedCount)) ids.Add(id);
                }
            if (player && player.TryGetUniqueKeyValue(OnceSaveKey, out var savedOnce))
                foreach (string id in savedOnce.Split('|'))
                    if (ids.Contains(id)) once.Add(id);
            Session++;
            PinRevision++;
            dirty = true;
        }
        var currentDb = ObjectDB.instance;
        int count = currentDb ? currentDb.m_recipes.Count : 0;
        var currentScene = ZNetScene.instance;
        if (database != currentDb || databaseCount != count || scene != currentScene)
        {
            database = currentDb;
            scene = currentScene;
            databaseCount = count;
            dirty = true;
        }
        if (!dirty && (ids.Count == 0 || Time.unscaledTime < nextRead)) return;
        nextRead = Time.unscaledTime + 0.15f;
        if (dirty) Resolve();
        bool changed = dirty;
        var inventory = owner ? owner.GetInventory() : null;
        foreach (var key in stockKeys)
        {
            int have = inventory?.CountItems(key.Name, key.Quality, true) ?? 0;
            if (have == stock[key]) continue;
            stock[key] = have;
            changed = true;
        }
        dirty = false;
        if (!changed) return;
        Plan = RecipePinPlan.Calculate(costs, (name, quality) => stock[(name, quality)]);
        Revision++;
    }

    internal void Toggle(Recipe recipe)
    {
        if (!CanPin(recipe) || !CanChange()) return;
        string id = Id(recipe);
        if (ids.Contains(id))
        {
            Remove(id);
            return;
        }
        ids.Add(id);
        once.Add(id);
        Save();
    }

    internal void Remove(string id)
    {
        if (!CanChange() || !ids.Remove(id)) return;
        buildCounts.Remove(id);
        once.Remove(id);
        Save();
    }

    internal void RemoveBuild(Piece piece) => Remove(BuildId(piece));

    internal void SetBuild(Piece piece, int count, bool permanent)
    {
        if (!CanChange() || !CanPin(piece)) return;
        string id = BuildId(piece);
        if (!Contains(id)) ids.Add(id);
        buildCounts[id] = Mathf.Clamp(count, 1, MaxBuildCopies);
        if (permanent) once.Remove(id);
        else once.Add(id);
        Save();
    }

    internal void TogglePermanent(string id)
    {
        if (!CanChange() || !Contains(id)) return;
        if (!once.Remove(id)) once.Add(id);
        Save();
    }

    internal void Crafted(Player player, Recipe recipe)
    {
        if (player != owner || !CanPin(recipe)) return;
        string id = Id(recipe);
        if (once.Contains(id)) Remove(id);
    }

    internal void Built(Player player, Piece piece)
    {
        if (player != owner || !CanChange() || !piece) return;
        string id = BuildId(piece);
        if (!once.Contains(id) || !buildCounts.TryGetValue(id, out int remaining)) return;
        if (remaining <= 1) Remove(id);
        else
        {
            buildCounts[id] = remaining - 1;
            Save();
        }
    }

    private bool CanChange() => owner && owner == Player.m_localPlayer && !owner.IsDead();

    private void Save()
    {
        PinRevision++;
        // The native character save writes this value with the rest of the player's unique keys.
        var recipeIds = new List<string>();
        var buildIds = new List<string>();
        foreach (string id in ids)
            if (buildCounts.TryGetValue(id, out int count)) buildIds.Add(id + "=" + count);
            else recipeIds.Add(id);
        if (recipeIds.Count == 0) owner.RemoveUniqueKeyValue(SaveKey);
        else owner.AddUniqueKeyValue(SaveKey, string.Join("|", recipeIds));
        if (buildIds.Count == 0) owner.RemoveUniqueKeyValue(BuildSaveKey);
        else owner.AddUniqueKeyValue(BuildSaveKey, string.Join("|", buildIds));
        if (once.Count == 0) owner.RemoveUniqueKeyValue(OnceSaveKey);
        else owner.AddUniqueKeyValue(OnceSaveKey, string.Join("|", once));
        dirty = true;
    }

    private void Resolve()
    {
        recipes.Clear();
        pieces.Clear();
        costs.Clear();
        stock.Clear();
        stockKeys.Clear();
        materials.Clear();
        if (ids.Count == 0) return;
        var byId = new Dictionary<string, Recipe>(StringComparer.Ordinal);
        if (database)
            foreach (var recipe in database.m_recipes)
            {
                if (!CanPin(recipe)) continue;
                string id = Id(recipe);
                if (ids.Contains(id) && !byId.ContainsKey(id)) byId.Add(id, recipe);
            }
        foreach (string id in ids)
        {
            byId.TryGetValue(id, out var recipe);
            recipes.Add(recipe);
            Piece piece = null;
            bool building = buildCounts.TryGetValue(id, out int count);
            if (building && scene)
            {
                var prefab = scene.GetPrefab(Uri.UnescapeDataString(id.Substring(BuildPrefix.Length)));
                if (prefab) prefab.TryGetComponent(out piece);
            }
            pieces.Add(piece);
            costs.Add(building ? BuildCost(piece, IsPermanent(id) ? 1 : count) : BuildCost(recipe));
        }
    }

    private RecipePinCost BuildCost(Recipe recipe)
    {
        if (!recipe) return null;
        var costs = new List<PinIngredient>();
        bool upgrader = recipe.m_craftingStation && recipe.m_craftingStation.m_upgrader;
        foreach (var requirement in recipe.m_resources ?? Array.Empty<Piece.Requirement>())
        {
            if (requirement == null || !requirement.m_resItem || requirement.m_upgraderResource != upgrader) continue;
            var item = requirement.m_resItem.m_itemData;
            string name = item.m_shared.m_name;
            int amount = requirement.GetAmount(1);
            if (amount <= 0 || string.IsNullOrEmpty(name)) continue;
            int maxQuality = Mathf.Max(1, item.m_shared.m_maxQuality);
            costs.Add(new PinIngredient(name, amount, maxQuality));
            TrackMaterial(item, maxQuality);
        }
        return new RecipePinCost(recipe.m_requireOnlyOneIngredient, costs.ToArray());
    }

    private RecipePinCost BuildCost(Piece piece, int count)
    {
        if (!CanPin(piece)) return null;
        var costs = new List<PinIngredient>();
        foreach (var requirement in piece.m_resources)
        {
            if (!IsBuildMaterial(requirement)) continue;
            var item = requirement.m_resItem.m_itemData;
            string name = item.m_shared.m_name;
            if (string.IsNullOrEmpty(name)) continue;
            int maxQuality = Mathf.Max(1, item.m_shared.m_maxQuality);
            costs.Add(new PinIngredient(name, requirement.m_amount * count, maxQuality, anyQuality: true));
            TrackMaterial(item, maxQuality);
        }
        return new RecipePinCost(false, costs.ToArray());
    }

    private void TrackMaterial(ItemDrop.ItemData item, int maxQuality)
    {
        string name = item.m_shared.m_name;
        materials[name] = item;
        for (int quality = 1; quality <= maxQuality; quality++)
            if (stock.TryAdd((name, quality), 0)) stockKeys.Add((name, quality));
    }
}
