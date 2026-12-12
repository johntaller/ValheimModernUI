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

        void Effect(string english, string russian)
        {
            if (!totalOnly || level > 0) lines.Add(MenuStyle.Translate(english, russian));
        }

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

        void BonusYield(string russian)
        {
            float maxChance = inventory ? inventory.m_craftBonusChance : 0;
            if (maxChance <= 0) return;
            Numbers(MenuStyle.Translate("Bonus yield chance", russian), (after - before) * maxChance * 100,
                after * maxChance * 100, totalOnly ? "%" : MenuStyle.Translate(" pp", " п. п."));
        }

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
                Effect("Stronger summons", "Сильнее призванные существа");
                Effect("Wards absorb more damage", "Щиты поглощают больше урона");
                break;
            case Blocking:
                Linear("Block power", "Сила блока", 1.5f);
                Effect("Less stamina for normal blocks", "Меньше выносливости на обычный блок");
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
                Effect("Harder to detect while sneaking", "Сложнее обнаружить в скрытности");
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
                Effect("Faster reeling", "Быстрее подмотка лески");
                Effect("Less stamina to reel in", "Меньше выносливости на подмотку");
                Effect("Less stamina while a fish is hooked", "Меньше выносливости на удержание рыбы");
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
                Effect("Better chance of extra crops", "Выше шанс дополнительного урожая");
                Effect("Larger harvest radius", "Больше радиус сбора урожая");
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
