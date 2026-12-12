using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class AchievementsPage
{
    private enum Filter { All, Unlocked, Locked }
    private static readonly AccessTools.FieldRef<AchievementsGui, RectTransform> NativeRows =
        AccessTools.FieldRefAccess<AchievementsGui, RectTransform>("m_achievementDetailsListRoot");

    private readonly InventoryGui gui;
    private readonly AchievementsGui native;
    private readonly Artwork art;
    private readonly TMP_FontAsset font;
    private readonly JournalScroll list, reader;
    private readonly RectTransform overview, details, conditions;
    private readonly TextMeshProUGUI summary, name, status, description, empty;
    private readonly Image icon, fill;
    private readonly Button[] filters = new Button[3];
    private readonly List<AchievementDetailUnlockCondition> sourceRows = new();
    private readonly List<Achievement> achievements = new();
    private readonly List<ConditionRow> conditionRows = new();
    private readonly CanvasGroup nativeCanvas;
    private readonly MenuStyle style;
    private readonly bool originalEnabled;
    private float measuredWidth = -1;
    private int measuredRows = -1;
    private Achievement current;
    private Button previousRow;
    private Player owner;
    private Filter filter;
    internal readonly RectTransform Root;

    internal AchievementsPage(Transform parent, InventoryGui gui, Artwork art, TMP_FontAsset font)
    {
        this.gui = gui;
        this.art = art;
        this.font = font;
        native = gui.m_achievementsPanel;
        originalEnabled = native.enabled;
        native.enabled = false;
        style = new MenuStyle(art);
        nativeCanvas = native.GetComponent<CanvasGroup>();
        if (nativeCanvas)
        {
            float alpha = nativeCanvas.alpha;
            bool interactable = nativeCanvas.interactable, raycasts = nativeCanvas.blocksRaycasts;
            style.Remember(() =>
            {
                if (!nativeCanvas) return;
                nativeCanvas.alpha = alpha;
                nativeCanvas.interactable = interactable;
                nativeCanvas.blocksRaycasts = raycasts;
            });
        }
        else
        {
            nativeCanvas = native.gameObject.AddComponent<CanvasGroup>();
            style.Remember(() => { if (nativeCanvas) UnityEngine.Object.Destroy(nativeCanvas); });
        }
        HideNative();
        Root = ItemUi.Rect(parent, "NewUI_Achievements");
        ItemUi.Stretch(Root, Vector2.zero, Vector2.zero);
        overview = JournalUi.Split(Root, "Overview", 0, 1, 0);
        details = JournalUi.Split(Root, "Details", 0, 1, 0);
        summary = JournalUi.Label(overview, "UnlockedCount", font, "", 19, ItemUi.Accent);
        CraftingMenu.Put(summary.rectTransform, 4, 0, 4, 32);
        var track = ItemUi.Image(overview, "CompletionTrack", art["meter-fill"]);
        track.color = MenuStyle.Edge;
        CraftingMenu.Put(track.rectTransform, 4, 36, 4, 5);
        fill = ItemUi.Image(track.transform, "Completion", art["meter-fill"]);
        fill.color = ItemUi.Accent;
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        ItemUi.Stretch(fill.rectTransform, Vector2.zero, Vector2.zero);
        var toolbar = ItemUi.Rect(overview, "AchievementFilters");
        CraftingMenu.Put(toolbar, 0, 49, 0, 34);
        toolbar.gameObject.AddComponent<HorizontalLayoutGroup>().spacing = 5;
        for (int i = 0; i < filters.Length; i++)
        {
            var value = (Filter)i;
            filters[i] = MenuStyle.Button(toolbar, art, font, FilterName(value), () =>
            {
                filter = value;
                Populate();
            }, out _);
            filters[i].name = "AchievementFilter" + value;
        }
        list = new JournalScroll(JournalUi.Split(overview, "AchievementList", 0, 1, 91), art, "AchievementScroll");
        empty = JournalUi.Label(overview, "Empty", font, "", 17, ItemUi.Muted);
        CraftingMenu.Put(empty.rectTransform, 8, 92, 8, 50);
        var back = MenuStyle.Button(details, art, font, MenuStyle.Translate("‹  Achievements", "‹  Достижения"), Back, out _);
        back.name = "BackToAchievements";
        ItemUi.TopLeft((RectTransform)back.transform, 0, 0, 170, 34);
        reader = new JournalScroll(JournalUi.Split(details, "AchievementReader", 0, 1, 42), art, "AchievementDetails");
        icon = JournalUi.Icon(reader.Content, "AchievementIcon");
        ItemUi.TopLeft(icon.rectTransform, 8, 8, 64, 64);
        name = JournalUi.Label(reader.Content, "AchievementName", font, "", 23, ItemUi.Accent, true);
        name.alignment = TextAlignmentOptions.TopLeft;
        status = JournalUi.Label(reader.Content, "Status", font, "", 15, ItemUi.Muted);
        description = JournalUi.Label(reader.Content, "Description", font, "", 17, ItemUi.Ink, true);
        description.alignment = TextAlignmentOptions.TopLeft;
        conditions = ItemUi.Rect(reader.Content, "Requirements");
        details.gameObject.SetActive(false);
        Root.gameObject.SetActive(false);
    }

    internal void Open(Player player)
    {
        if (owner != player)
        {
            owner = player;
            filter = Filter.All;
        }
        Root.gameObject.SetActive(true);
        Populate();
    }

    internal void Close()
    {
        CloseDetails();
        previousRow = null;
        if (Root) Root.gameObject.SetActive(false);
    }

    internal void Dispose()
    {
        Close();
        if (native) native.enabled = originalEnabled;
        style.Dispose();
    }

    private void HideNative()
    {
        nativeCanvas.alpha = 0;
        nativeCanvas.interactable = nativeCanvas.blocksRaycasts = false;
    }

    private void Populate()
    {
        achievements.Clear();
        var database = Achievements.m_instance;
        if (database)
            foreach (var group in database.m_achievementLists)
                if (group)
                    foreach (var achievement in group.m_achievements)
                        if (achievement) achievements.Add(achievement);

        int unlocked = achievements.FindAll(a => a.m_unlocked).Count;
        summary.text = MenuStyle.Translate($"Unlocked  {unlocked} / {achievements.Count}",
            $"Открыто  {unlocked} / {achievements.Count}");
        if (Achievements.IsCheatedAtAll()) summary.text += MenuStyle.Translate(" · Unlocking disabled", " · Получение отключено");
        fill.fillAmount = achievements.Count == 0 ? 0 : (float)unlocked / achievements.Count;
        for (int i = 0; i < filters.Length; i++)
            ((Image)filters[i].targetGraphic).sprite = art[i == (int)filter ? "selected" : "button"];

        JournalUi.Clear(list.Content);
        int row = 0;
        foreach (var achievement in achievements)
        {
            if (filter == Filter.Unlocked && !achievement.m_unlocked || filter == Filter.Locked && achievement.m_unlocked)
                continue;
            bool secret = IsHidden(achievement);
            Button button = null;
            button = MenuStyle.Button(list.Content, art, font, "", () => Show(achievement, button), out var label);
            label.gameObject.SetActive(false);
            button.name = "AchievementRow";
            list.Track(button);
            CraftingMenu.Put((RectTransform)button.transform, 0, row++ * 55, 0, 50);
            var thumbnail = JournalUi.Icon(button.transform, "Badge");
            ItemUi.TopLeft(thumbnail.rectTransform, 7, 7, 36, 36);
            JournalUi.Show(thumbnail, Badge(achievement));
            var title = JournalUi.Label(button.transform, "Name", font,
                secret ? MenuStyle.Translate("Secret achievement", "Секретное достижение") : JournalUi.Local(achievement.m_name),
                17, ItemUi.Ink);
            CraftingMenu.Put(title.rectTransform, 54, 2, 8, 25);
            var state = JournalUi.Label(button.transform, "State", font, State(achievement), 14,
                achievement.m_unlocked ? ItemUi.Accent : ItemUi.Muted);
            CraftingMenu.Put(state.rectTransform, 54, 25, 8, 21);
        }

        list.SetHeight(row * 55, true);
        empty.enabled = row == 0;
        empty.text = MenuStyle.Translate("No achievements in this view", "В этом списке пока ничего нет");
    }

    private void Show(Achievement value, Button row)
    {
        previousRow = row;
        current = value;
        overview.gameObject.SetActive(false);
        details.gameObject.SetActive(true);
        foreach (var condition in conditionRows) condition.Root.gameObject.SetActive(false);
        JournalUi.Show(icon, Badge(value));
        bool secret = IsHidden(value);
        name.text = secret ? MenuStyle.Translate("Secret achievement", "Секретное достижение") : JournalUi.Local(value.m_name);
        status.text = State(value);
        description.text = secret
            ? MenuStyle.Translate("The requirements are revealed when unlocked.", "Условия откроются после получения.")
            : JournalUi.Local(value.m_description);
        if (!secret && value.m_clickable)
        {
            native.gameObject.SetActive(true);
            HideNative();
            native.OnOpenAchievementDetails(value, true);
        }
        DrawDetails(true);
        if (ZInput.IsGamepadActive()) details.GetChild(0).GetComponent<Button>().Select();
    }

    internal void Refresh()
    {
        if (current) DrawDetails(false);
    }

    private void DrawDetails(bool reset)
    {
        sourceRows.Clear();
        if (native.gameObject.activeSelf && native.m_achievementDetails.activeSelf)
            NativeRows(native).GetComponentsInChildren(false, sourceRows);
        float width = Mathf.Max(30, reader.Content.rect.width);
        if (!reset && measuredRows == sourceRows.Count && measuredWidth == width) return;
        measuredRows = sourceRows.Count;
        measuredWidth = width;
        int rowCount = 0, hidden = 0;
        foreach (var source in sourceRows)
        {
            if (source.StatName.text == "???") hidden++;
            else AddCondition(source.StatName.text, source.Progress.text);
        }
        if (hidden > 0) AddCondition(MenuStyle.Translate("Undiscovered conditions", "Неизвестные условия"), hidden.ToString());
        for (int i = rowCount; i < conditionRows.Count; i++) conditionRows[i].Root.gameObject.SetActive(false);
        float nameHeight = Mathf.Max(30, name.GetPreferredValues(name.text, width - 94, 0).y + 3);
        CraftingMenu.Put(name.rectTransform, 84, 9, 8, nameHeight);
        CraftingMenu.Put(status.rectTransform, 84, 12 + nameHeight, 8, 23);
        float descriptionTop = Mathf.Max(84, 43 + nameHeight);
        float descriptionHeight = Mathf.Max(28, description.GetPreferredValues(description.text, width - 16, 0).y + 4);
        CraftingMenu.Put(description.rectTransform, 8, descriptionTop, 8, descriptionHeight);
        float conditionsTop = descriptionTop + descriptionHeight + 10;
        CraftingMenu.Put(conditions, 4, conditionsTop, 4, rowCount * 36);
        reader.SetHeight(conditionsTop + rowCount * 36 + 8, reset);

        void AddCondition(string condition, string progress)
        {
            if (rowCount == conditionRows.Count) conditionRows.Add(new ConditionRow(conditions, art, font));
            var row = conditionRows[rowCount];
            row.Root.gameObject.SetActive(true);
            CraftingMenu.Put(row.Root, 0, rowCount++ * 36, 0, 32);
            row.Title.text = condition;
            row.Progress.text = progress;
        }
    }

    private void Back()
    {
        CloseDetails();
        if (previousRow && ZInput.IsGamepadActive()) previousRow.Select();
    }

    private void CloseDetails()
    {
        current = null;
        if (native && native.gameObject.activeSelf)
        {
            native.StopAllCoroutines();
            native.OnCloseAchievementDetails();
            native.gameObject.SetActive(false);
        }
        if (details) details.gameObject.SetActive(false);
        if (overview) overview.gameObject.SetActive(true);
    }

    private Sprite Badge(Achievement value) => IsHidden(value) ? gui.m_secretAchievementIcon :
        value.m_unlocked ? value.m_icon : value.m_iconLocked;
    private static bool IsHidden(Achievement value) => value.m_isSecret && !value.m_unlocked;
    private static string State(Achievement value) => value.m_unlocked
        ? MenuStyle.Translate("Unlocked", "Открыто") : MenuStyle.Translate("Locked", "Закрыто");
    private static string FilterName(Filter value) => value switch
    {
        Filter.Unlocked => MenuStyle.Translate("Unlocked", "Открытые"),
        Filter.Locked => MenuStyle.Translate("Locked", "Закрытые"),
        _ => MenuStyle.Translate("All", "Все")
    };

    private sealed class ConditionRow
    {
        internal readonly RectTransform Root;
        internal readonly TextMeshProUGUI Title, Progress;

        internal ConditionRow(Transform parent, Artwork art, TMP_FontAsset font)
        {
            Root = ItemUi.Image(parent, "Requirement", art["slot"]).rectTransform;
            Title = JournalUi.Label(Root, "Condition", font, "", 15, ItemUi.Ink);
            Title.richText = true;
            Progress = JournalUi.Label(Root, "Progress", font, "", 15, ItemUi.Accent);
            Progress.richText = true;
            Progress.alignment = TextAlignmentOptions.MidlineRight;
            CraftingMenu.Put(Title.rectTransform, 8, 0, 106, 32);
            CraftingMenu.Put(Progress.rectTransform, 8, 0, 8, 32);
        }
    }
}
