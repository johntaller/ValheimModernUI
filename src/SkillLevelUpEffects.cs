using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using static Skills.SkillType;

namespace ValheimNewUI;

internal static class SkillLevelUpEffects
{
    internal static string Describe(Skills.SkillType skill, int previousLevel, int level) =>
        Describe(skill, previousLevel, level, false);

    internal static string DescribeTotal(Skills.SkillType skill, int level) => Describe(skill, 0, level, true);

    private static string Describe(Skills.SkillType skill, int previousLevel, int level, bool totalOnly)
    {
        var lines = new List<string>(4);
        // Level zero is the baseline for cumulative skill effects.
        float before = previousLevel / 100f, after = level / 100f;
        var player = Player.m_localPlayer;
        var inventory = InventoryGui.instance;
        var culture = Localization.instance.GetSelectedLanguage() == "Russian"
            ? CultureInfo.GetCultureInfo("ru-RU") : CultureInfo.CurrentCulture;

        string Signed(float value, string unit)
        {
            if (totalOnly && value == 0) return "0" + unit;
            string sign = value < 0 ? "−" : "+";
            return sign + Mathf.Abs(value).ToString("0.##", culture) + unit;
        }

        void Numbers(string label, float gained, float total, string unit)
        {
            string values = totalOnly ? Signed(total, unit) : $"{Signed(gained, unit)} ({Signed(total, unit)})";
            lines.Add(label + $"  <nobr><color=#E1BB74>{values}</color></nobr>");
        }

        void Change(string english, string russian, float baseline, float previous, float current)
        {
            if (baseline <= 0 || previous <= 0 || (!totalOnly && Mathf.Approximately(previous, current))) return;
            Numbers(MenuStyle.Translate(english, russian), (current - previous) / previous * 100,
                (current - baseline) / baseline * 100, "%");
        }

        void Linear(string english, string russian, float atMax, float atZero = 1) =>
            Change(english, russian, atZero, Mathf.Lerp(atZero, atMax, before), Mathf.Lerp(atZero, atMax, after));

        static float AverageDamage(float factor)
        {
            // Damage rolls center on Lerp(0.4, 1, factor) with a ±0.15 range clamped to [0, 1].
            float center = Mathf.Lerp(0.4f, 1, factor);
            return (Mathf.Clamp01(center - 0.15f) + Mathf.Clamp01(center + 0.15f)) * 0.5f;
        }

        void Damage(string english = "Average damage", string russian = "Средний урон") =>
            Change(english, russian, AverageDamage(0), AverageDamage(before), AverageDamage(after));

        void Chance(string english, string russian, float maxChance)
        {
            if (maxChance <= 0) return;
            string Percent(float factor) => (factor * maxChance * 100).ToString("0.##", culture) + "%";
            string values = totalOnly ? Percent(after) : Percent(before) + " → " + Percent(after);
            lines.Add(MenuStyle.Translate(english, russian) + $"  <nobr><color=#E1BB74>{values}</color></nobr>");
        }

        void BonusYield(string russian) =>
            Chance("Bonus yield chance", russian, inventory ? inventory.m_craftBonusChance : 0);

        void ToolWear(string prefab, string english, string russian)
        {
            var item = ObjectDB.instance?.GetItemPrefab(prefab)?.GetComponent<ItemDrop>()?.m_itemData.m_shared;
            if (item != null && item.m_useDurability && item.m_placementDurabilitySkill == skill)
                Linear(english, russian, 1 - item.m_placementDurabilityMax);
        }

        switch (skill)
        {
            case Bows:
                Linear("Draw time", "Время натяжения", 0.2f);
                Linear("Stamina drain while drawing", "Расход выносливости при натяжении", 1 - 0.33f);
                Damage();
                break;
            case Crossbows:
                Linear("Reload time", "Время перезарядки", 0.5f);
                Damage();
                break;
            case Swords or Knives or Clubs or Polearms or Spears or Axes or Unarmed or Pickaxes:
                Damage();
                Linear("Attack stamina cost", "Расход выносливости на атаку", 1 - 0.33f);
                break;
            case WoodCutting:
                Damage("Average damage to trees", "Средний урон по деревьям");
                break;
            case ElementalMagic:
                Damage();
                Linear("Eitr cost", "Расход эйтра", 1 - 0.33f);
                break;
            case BloodMagic:
                Linear("Eitr cost", "Расход эйтра", 1 - 0.33f);
                Linear("Health cost", "Расход здоровья", 1 - 0.33f);
                Damage("Average spell damage", "Средний урон заклинаний");
                // SpawnAbility writes 1 + level * 0.02 to the summon’s random skill factor.
                Linear("Summon damage", "Урон призванных существ", 3);
                if (ObjectDB.instance?.GetStatusEffect("Staff_shield".GetStableHashCode()) is SE_Shield shield)
                    Numbers(MenuStyle.Translate("Barrier absorption", "Поглощение урона барьером"),
                        (level - previousLevel) * shield.m_absorbDamagePerSkillLevel, level * shield.m_absorbDamagePerSkillLevel, "");
                break;
            case Blocking:
                Linear("Block power", "Сила блока", 1.5f);
                // Before the cap, ordinary blocks cost stamina in proportion to absorbed damage / block power.
                Change("Stamina per damage blocked (uncapped)", "Расход на блок за ед. урона до лимита", 1,
                    1 / (1 + 0.5f * before), 1 / (1 + 0.5f * after));
                break;
            case Run:
                Linear("Run speed", "Скорость бега", 1.25f);
                Linear("Running stamina drain", "Расход выносливости при беге", 0.5f);
                break;
            case Jump:
                Linear("Jump force", "Сила прыжка", 1.4f);
                break;
            case Dodge:
                Linear("Dodge stamina cost", "Расход выносливости на кувырок", 0.5f);
                break;
            case Sneak:
                Change("Sneaking stamina drain", "Расход выносливости при скрытности", 1,
                    1 - 0.75f * Mathf.Sqrt(before), 1 - 0.75f * Mathf.Sqrt(after));
                // Player.UpdateStealth scales the sight range used by BaseAI.CanSeeTarget.
                Linear("Sight range in darkness", "Дальность обнаружения в темноте", 0.2f, 0.5f);
                Linear("Sight range in bright light", "Дальность обнаружения на свету", 0.6f);
                break;
            case Swim:
                if (player)
                    Linear("Swimming stamina drain", "Расход выносливости при плавании",
                        player.m_swimStaminaDrainMaxSkill, player.m_swimStaminaDrainMinSkill);
                break;
            case Ride:
                Linear("Mount run speed", "Скорость бега скакуна", 1.25f);
                Linear("Mount stamina drain", "Расход выносливости скакуна", 0.5f);
                break;
            case Fishing:
                var bobber = ZNetScene.instance?.GetPrefab("FishingRodFloat")?.GetComponent<FishingFloat>();
                if (bobber)
                {
                    Linear("Reel speed", "Скорость подмотки", bobber.m_pullLineSpeedMaxSkill, bobber.m_pullLineSpeed);
                    Linear("Reeling stamina cost", "Выносливость на подмотку", bobber.m_pullStaminaUseMaxSkillMultiplier);
                    Linear("Stamina drain while hooked", "Выносливость на удержание рыбы",
                        bobber.m_hookedStaminaPerSecMaxSkill, bobber.m_hookedStaminaPerSec);
                }
                break;
            case Cooking:
                BonusYield("Шанс получить больше еды");
                ToolWear("Feaster", "Serving tray wear", "Износ подноса");
                break;
            case Crafting:
                Linear("Building stamina cost", "Выносливость при постройке", 0.5f);
                ToolWear("Hammer", "Hammer wear", "Износ молота");
                if (inventory)
                    Linear("Crafting time", "Время изготовления", 1 - inventory.m_craftDurationSkillMaxDecrease);
                BonusYield("Шанс изготовить больше");
                break;
            case Farming:
                var crop = ZNetScene.instance?.GetPrefab("Pickable_Carrot")?.GetComponent<Pickable>();
                if (crop && crop.m_pickRaiseSkill == Farming)
                    Chance("Extra yield (carrot)", "Дополнительный урожай (морковь)", crop.m_maxLevelBonusChance);
                var scythe = ObjectDB.instance?.GetItemPrefab("Scythe")?.GetComponent<ItemDrop>()?.m_itemData.m_shared.m_attack;
                if (scythe != null && scythe.m_harvest)
                    Linear("Harvest radius", "Радиус сбора урожая", scythe.m_harvestRadiusMaxLevel, scythe.m_harvestRadius);
                Linear("Cultivating stamina cost", "Выносливость при обработке почвы", 0.5f);
                ToolWear("Cultivator", "Cultivator wear", "Износ культиватора");
                break;
        }

        if (!totalOnly && lines.Count == 0 && player)
        {
            var entry = player.GetSkills().GetSkillList().Find(candidate => candidate.m_info?.m_skill == skill);
            if (!string.IsNullOrEmpty(entry?.m_info?.m_description))
                return Localization.instance.Localize(entry.m_info.m_description);
        }
        return string.Join("\n", lines);
    }
}
