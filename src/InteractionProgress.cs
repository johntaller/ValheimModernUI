using System;
using HarmonyLib;
using UnityEngine;
using static ValheimNewUI.MenuStyle;

namespace ValheimNewUI;

// Read the game's synchronized state. Never advance a production timer from the HUD.
internal readonly struct InteractionProgress
{
    internal readonly string Text;
    internal readonly float Fraction;

    private InteractionProgress(string text, float fraction)
    {
        Text = text;
        Fraction = Mathf.Clamp01(fraction);
    }

    private static Func<T, R> Reader<T, R>(string method) =>
        AccessTools.MethodDelegate<Func<T, R>>(AccessTools.Method(typeof(T), method));

    private static readonly Func<Plant, double> Age = Reader<Plant, double>("TimeSincePlanted");
    private static readonly Func<Plant, float> Growth = Reader<Plant, float>("GetGrowTime");
    private static readonly Func<Tameable, int> Tameness = Reader<Tameable, int>("GetTameness");
    private static readonly Func<Fermenter, double> Fermented = Reader<Fermenter, double>("GetFermentationTime");
    private static readonly Func<CookingStation, bool> HasFire = Reader<CookingStation, bool>("IsFireLit");

    internal static string TimeLeft(float seconds)
    {
        int n = Mathf.Max(0, Mathf.CeilToInt(seconds));
        return n >= 3600 ? $"{n / 3600}:{n / 60 % 60:00}:{n % 60:00}" : $"{n / 60}:{n % 60:00}";
    }

    private static InteractionProgress Percent(string name, float fraction) =>
        fraction < 0.01f ? default : new($"{name}  {Mathf.FloorToInt(Mathf.Clamp01(fraction) * 100)}%", fraction);

    internal static InteractionProgress Read(GameObject target)
    {
        var view = target.GetComponentInParent<ZNetView>();
        if (!view || !view.IsValid()) return default;
        var data = view.GetZDO();
        if (view.TryGetComponent<CookingStation>(out var stove))
            return Cooking(stove);
        if (view.TryGetComponent<Fireplace>(out var fire) && !fire.m_infiniteFuel && fire.m_maxFuel > 0)
        {
            float fuel = data.GetFloat(ZDOVars.s_fuel);
            string label = fire.IsBurning() ? Translate("Burn time", "Время горения") : Translate("Fuel left", "Остаток топлива");
            return new InteractionProgress(label + "  " + TimeLeft(fuel * fire.m_secPerFuel), fuel / fire.m_maxFuel);
        }
        if (view.TryGetComponent<Plant>(out var plant))
            return Percent(Translate("Growth", "Рост"), (float)Age(plant) / Mathf.Max(1, Growth(plant)));
        if (view.TryGetComponent<Smelter>(out var furnace) && furnace.m_secPerProduct > 0)
        {
            int queued = data.GetInt(ZDOVars.s_queued);
            if (queued <= 0) return default;
            float fraction = data.GetFloat(ZDOVars.s_bakeTimer) / furnace.m_secPerProduct;
            bool running = furnace.IsActive() && (!furnace.m_windmill || furnace.m_windmill.GetPowerOutput() > 0);
            string label = running ? Translate("Processing", "Обработка") : Translate("Paused", "Пауза");
            return Percent(label + $"  ·  {queued}/{furnace.m_maxOre}  ·", fraction);
        }
        if (view.TryGetComponent<Fermenter>(out var vat) && vat.m_fermentationDuration > 0 &&
            data.GetLong(ZDOVars.s_startTime) > 0 && data.GetInt(ZDOVars.s_content) != 0)
            return Percent(Translate("Fermentation", "Брожение"), (float)Fermented(vat) / vat.m_fermentationDuration);
        if (view.TryGetComponent<Beehive>(out var hive))
            return Production(data, hive.m_maxHoney, hive.m_secPerUnit);
        if (view.TryGetComponent<SapCollector>(out var tap))
            return Production(data, tap.m_maxLevel, tap.m_secPerUnit);
        if (view.TryGetComponent<ShieldGenerator>(out var generator))
            return Percent(Translate("Shield charge", "Заряд щита"), generator.GetFuelRatio());
        if (view.TryGetComponent<Procreation>(out var breeding) && breeding.m_pregnancyDuration > 0 &&
            data.GetLong(ZDOVars.s_pregnant) > 0 && ZNet.instance)
        {
            long ticks = ZNet.instance.GetTime().Ticks - data.GetLong(ZDOVars.s_pregnant);
            return Percent(Translate("Pregnancy", "Беременность"), ticks / (float)TimeSpan.TicksPerSecond / breeding.m_pregnancyDuration);
        }
        if (view.TryGetComponent<Growup>(out var young) && young.m_growTime > 0 && view.TryGetComponent<BaseAI>(out var ai))
            return Percent(Translate("Growth", "Рост"), (float)ai.GetTimeSinceSpawned().TotalSeconds / young.m_growTime);
        if (view.TryGetComponent<Tameable>(out var animal))
        {
            if (!animal.IsTamed() && animal.m_tamingTime > 0)
            {
                int percent = Tameness(animal);
                return new InteractionProgress("", percent / 100f);
            }
            if (animal.m_fedDuration > 0 && ZNet.instance)
            {
                long fed = data.GetLong(ZDOVars.s_tameLastFeeding);
                double elapsed = (ZNet.instance.GetTime().Ticks - fed) / (double)TimeSpan.TicksPerSecond;
                return Percent(Translate("Fullness", "Сытость"), 1 - (float)elapsed / animal.m_fedDuration);
            }
        }
        return default;
    }

    private static InteractionProgress Production(ZDO data, int max, float duration)
    {
        if (data.GetInt(ZDOVars.s_level) >= max) return new InteractionProgress(Translate("Full", "Заполнено"), 1);
        return Percent(Translate("Production", "Выработка"), data.GetFloat(ZDOVars.s_product) / Mathf.Max(1, duration));
    }

    // Smelters, blast furnaces and kilns all synchronize progress for the next product.
    internal static InteractionProgress Smelting(Smelter furnace)
    {
        if (furnace.m_secPerProduct <= 0 || !furnace.TryGetComponent<ZNetView>(out var view) || !view.IsValid())
            return default;
        var data = view.GetZDO();
        if (data.GetInt(ZDOVars.s_queued) <= 0) return default;
        float elapsed = data.GetFloat(ZDOVars.s_bakeTimer);
        float rate = furnace.m_windmill ? furnace.m_windmill.GetPowerOutput() : 1f;
        string time = rate > 0 && furnace.IsActive()
            ? TimeLeft((furnace.m_secPerProduct - elapsed) / rate)
            : Translate("Paused", "Пауза");
        return new InteractionProgress(time, elapsed / furnace.m_secPerProduct);
    }

    // One dial per station. Show the first meal due, giving ready food priority.
    internal static InteractionProgress Cooking(CookingStation stove, bool dial = false)
    {
        var view = stove.GetComponent<ZNetView>();
        if (!view || !view.IsValid()) return default;
        var data = view.GetZDO();
        float remaining = float.MaxValue, duration = 0;
        bool burnt = false;
        for (int i = 0; i < stove.m_slots.Length; i++)
        {
            string key = "slot" + i;
            string item = data.GetString(key);
            if (string.IsNullOrEmpty(item)) continue;
            int status = data.GetInt("slotstatus" + i);
            if (status == 1) return new InteractionProgress(Translate("Ready", "Готово"), 1);
            if (status == 2) { burnt = true; continue; }
            foreach (var recipe in stove.m_conversion)
            {
                if (!recipe.m_from || recipe.m_from.name != item || recipe.m_cookTime <= 0) continue;
                float left = Mathf.Max(0, recipe.m_cookTime - data.GetFloat(key));
                if (left < remaining) { remaining = left; duration = recipe.m_cookTime; }
                break;
            }
        }
        if (duration <= 0) return burnt ? new InteractionProgress(Translate("Burnt", "Сгорело"), 1) : default;
        bool running = stove.m_requireFire && HasFire(stove) || stove.m_useFuel && data.GetFloat(ZDOVars.s_fuel) > 0;
        string time = running ? TimeLeft(remaining) : Translate("Paused", "Пауза");
        string label = dial ? time : Translate("Cooking", "Готовка") + $"  {time}";
        return new InteractionProgress(label, 1 - remaining / duration);
    }
}
