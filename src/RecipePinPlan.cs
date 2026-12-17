using System;
using System.Collections.Generic;
using System.Linq;

namespace ValheimNewUI;

internal readonly struct PinIngredient
{
    internal readonly string Name;
    internal readonly long Amount;
    internal readonly int MaxQuality;
    internal readonly bool AnyQuality;
    internal PinIngredient(string name, long amount, int maxQuality = 1, bool anyQuality = false) =>
        (Name, Amount, MaxQuality, AnyQuality) = (name, amount, maxQuality, anyQuality);
}

internal sealed class RecipePinCost
{
    internal readonly bool AnyIngredient;
    internal readonly PinIngredient[] Ingredients;
    internal RecipePinCost(bool anyIngredient, PinIngredient[] ingredients) =>
        (AnyIngredient, Ingredients) = (anyIngredient, ingredients);
}

internal readonly struct PinMaterial
{
    internal readonly string Name;
    internal readonly long Have, Need;
    internal bool Ready => Have >= Need;
    internal PinMaterial(string name, long have, long need) => (Name, Have, Need) = (name, have, need);
}

internal sealed class RecipePinPlan
{
    internal readonly struct RecipeMaterials
    {
        internal readonly PinMaterial[] Materials;
        internal readonly bool Ready;
        internal RecipeMaterials(PinMaterial[] materials, bool ready) => (Materials, Ready) = (materials, ready);
    }

    internal readonly RecipeMaterials[] Recipes;
    internal readonly PinMaterial[] Total;
    internal readonly bool Ready;

    private RecipePinPlan(RecipeMaterials[] recipes, PinMaterial[] total, bool ready) =>
        (Recipes, Total, Ready) = (recipes, total, ready);

    internal static RecipePinPlan Calculate(IReadOnlyList<RecipePinCost> costs, Func<string, int, int> count)
    {
        var supplies = new Dictionary<string, Supply>(StringComparer.Ordinal);
        foreach (var cost in costs)
        {
            if (cost == null) continue;
            foreach (var ingredient in cost.Ingredients)
            {
                if (!supplies.TryGetValue(ingredient.Name, out var supply))
                    supplies.Add(ingredient.Name, supply = new Supply(ingredient.Name));
                supply.MaxQuality = Math.Max(supply.MaxQuality, ingredient.MaxQuality);
            }
        }
        foreach (var supply in supplies.Values) supply.Read(count);

        var recipes = new RecipeMaterials[costs.Count];
        var choices = new List<Allocation[]>();
        for (int i = 0; i < costs.Count; i++)
        {
            var cost = costs[i];
            if (cost == null)
            {
                recipes[i] = new RecipeMaterials(Array.Empty<PinMaterial>(), false);
                continue;
            }
            var ingredients = cost.AnyIngredient ? cost.Ingredients : cost.Ingredients
                .GroupBy(x => x.Name, StringComparer.Ordinal)
                .Select(group => new PinIngredient(group.Key, group.Sum(x => x.Amount), group.Min(x => x.MaxQuality), group.All(x => x.AnyQuality))).ToArray();
            var materials = new PinMaterial[ingredients.Length];
            var alternatives = cost.AnyIngredient ? new List<Allocation>() : null;
            for (int j = 0; j < ingredients.Length; j++)
            {
                var ingredient = ingredients[j];
                var supply = supplies[ingredient.Name];
                long most = 0;
                for (int q = 0; q < ingredient.MaxQuality; q++)
                    most = ingredient.AnyQuality ? most + supply.Have[q] : Math.Max(most, supply.Have[q]);
                materials[j] = new PinMaterial(ingredient.Name, most, ingredient.Amount);
                if (cost.AnyIngredient) AddQualities(alternatives, ingredient, supply);
                else if (ingredient.AnyQuality) new Allocation(supply, -1, ingredient.Amount).Add();
                else if (ingredient.MaxQuality == 1) new Allocation(supply, 0, ingredient.Amount).Add();
                else
                {
                    var qualityOptions = new List<Allocation>();
                    AddQualities(qualityOptions, ingredient, supply);
                    choices.Add(qualityOptions.ToArray());
                }
            }
            if (alternatives?.Count > 0) choices.Add(alternatives.ToArray());
            recipes[i] = new RecipeMaterials(materials,
                cost.AnyIngredient ? materials.Any(x => x.Ready) : materials.All(x => x.Ready));
        }

        // Reserve fixed inputs first, then find a plan for recipes with alternate materials or
        // qualities. A batch uses a single quality, but separate batches can use different ones.
        var shared = new HashSet<Supply>();
        var seen = new HashSet<Supply>();
        foreach (var options in choices)
            foreach (var supply in options.Select(x => x.Supply).Distinct())
                if (!seen.Add(supply)) shared.Add(supply);

        // Independent choices cannot affect a later allocation. Resolve them once so
        // their combinations never consume the search budget for contested stock.
        choices.RemoveAll(options =>
        {
            if (options.Any(x => shared.Contains(x.Supply))) return false;
            options.OrderBy(x => x.Shortage).First().Add();
            return true;
        });
        Allocate(choices);
        var total = supplies.Values.Where(supply => supply.PooledNeed > 0 || supply.Need.Any(n => n > 0)).Select(supply => supply.Summary()).ToArray();
        return new RecipePinPlan(recipes, total, recipes.All(x => x.Ready) && total.All(x => x.Ready));
    }

    private static void Allocate(List<Allocation[]> choices)
    {
        if (choices.Count == 0) return;
        var best = new Allocation[choices.Count];
        var path = new Allocation[choices.Count];
        var options = new Allocation[choices.Count][];
        var next = new int[choices.Count];
        var deficit = new long[choices.Count + 1];
        long bestMissing = long.MaxValue;
        int budget = Math.Max(16384, choices.Count);
        int depth = 0;
        // Walk the search tree iteratively, so large pin lists cannot overflow the stack.
        while (depth >= 0)
        {
            if (depth == choices.Count)
            {
                Array.Copy(path, best, path.Length);
                bestMissing = deficit[depth];
            }
            else if (budget > 0 && bestMissing > 0 && next[depth] < choices[depth].Length)
            {
                if (next[depth] == 0)
                    options[depth] = choices[depth].OrderBy(x => x.Shortage).ToArray();
                var input = options[depth][next[depth]++];
                budget--;
                if (deficit[depth] + input.Shortage < bestMissing)
                {
                    path[depth] = input;
                    deficit[depth + 1] = deficit[depth] + input.Add();
                    depth++;
                    continue;
                }
                // Remaining options have equal or greater shortage.
            }
            if (depth < choices.Count) next[depth] = 0;
            if (--depth >= 0) path[depth].Remove();
        }
        foreach (var input in best) input.Add();
    }

    private static void AddQualities(List<Allocation> options, PinIngredient ingredient, Supply supply)
    {
        for (int q = 0; q < ingredient.MaxQuality; q++)
            options.Add(new Allocation(supply, q, ingredient.Amount));
    }

    private sealed class Supply
    {
        internal readonly string Name;
        internal int MaxQuality;
        internal long[] Have, Need;
        internal long PooledNeed;
        internal Supply(string name) => Name = name;
        internal void Read(Func<string, int, int> count)
        {
            Have = new long[MaxQuality];
            Need = new long[MaxQuality];
            for (int i = 0; i < Have.Length; i++) Have[i] = count(Name, i + 1);
        }
        internal long Deficit()
        {
            long surplus = 0, shortage = 0;
            for (long i = 0; i < Need.Length; i++)
            {
                long remaining = Have[i] - Need[i];
                if (remaining > 0) surplus += remaining;
                else shortage -= remaining;
            }
            return shortage + Math.Max(0, PooledNeed - surplus);
        }

        internal PinMaterial Summary()
        {
            long requested = PooledNeed + Need.Sum();
            long missing = Deficit();
            return new PinMaterial(Name, missing == 0 ? Have.Sum() : requested - missing, requested);
        }
    }

    private readonly struct Allocation
    {
        internal readonly Supply Supply;
        private readonly int index;
        private readonly long amount;
        internal Allocation(Supply supply, int index, long amount) =>
            (Supply, this.index, this.amount) = (supply, index, amount);
        internal long Shortage
        {
            get
            {
                long shortage = Add();
                Remove();
                return shortage;
            }
        }

        internal long Add()
        {
            long previous = Supply.Deficit();
            if (index < 0) Supply.PooledNeed += amount;
            else Supply.Need[index] += amount;
            return Supply.Deficit() - previous;
        }

        internal void Remove()
        {
            if (index < 0) Supply.PooledNeed -= amount;
            else Supply.Need[index] -= amount;
        }
    }
}
