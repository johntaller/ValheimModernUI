using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using Image = UnityEngine.UI.Image;

namespace ValheimNewUI;

// The catalogue uses BuildPlanner. This smaller card follows the game's placement HUD
// while the hammer is out, leaving Hud.SetupPieceInfo in charge of the station marker.
internal sealed class BuildPieceCard
{
    private const float Width = 294, Padding = 12, RowHeight = 26;
    private static readonly AccessTools.FieldRef<Player, GameObject> Ghost =
        AccessTools.FieldRefAccess<Player, GameObject>("m_placementGhost");
    private static readonly AccessTools.FieldRef<Hud, Image> Snapping =
        AccessTools.FieldRefAccess<Hud, Image>("m_snappingIcon");
    private readonly RectTransform root, materials;
    private readonly Hud hud;
    private readonly Artwork art;
    private readonly TMP_FontAsset font;
    private readonly Image icon, snap, stationIcon;
    private readonly TextMeshProUGUI title, description, station, comfort;
    private readonly List<BuildPlanner.MaterialRow> rows = new();
    private readonly List<Piece> nearby = new();
    private Piece piece;
    private int used, lastComfort;
    private bool free;
    private bool? inRange;
    private string language;
    private float nextCheck;

    internal RectTransform Rect => root;

    internal BuildPieceCard(RectTransform parent, Hud hud, Artwork art)
    {
        this.hud = hud;
        this.art = art;
        font = hud.m_healthText.font;
        root = ItemUi.Image(parent, "NewUI_BuildPiece", art["item-card"]).rectTransform;
        // Keep a fixed bottom margin as material rows come and go.
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0);
        root.anchoredPosition = new Vector2(0, 40);
        root.gameObject.SetActive(false);
        icon = JournalUi.Icon(root, "PieceIcon");
        ItemUi.TopLeft(icon.rectTransform, Padding, 8, 40, 40);
        title = MenuStyle.Label(root, "SelectedPiece", HudStyle.BrandFont(font), "", 20, ItemUi.Accent);
        snap = JournalUi.Icon(root, "Snapping");
        ItemUi.TopLeft(snap.rectTransform, Width - Padding - 24, 16, 24, 24);
        description = MenuStyle.Label(root, "Description", font, "", 15, ItemUi.Muted);
        description.textWrappingMode = TextWrappingModes.Normal;
        materials = ItemUi.Rect(root, "Materials");
        stationIcon = JournalUi.Icon(root, "StationIcon");
        station = MenuStyle.Label(root, "Station", font, "", 15, ItemUi.Ink);
        station.textWrappingMode = TextWrappingModes.NoWrap;
        comfort = MenuStyle.Label(root, "Comfort", font, "", 15, ItemUi.Accent);
    }

    internal void Refresh(Player player)
    {
        var selected = hud.m_buildHud.activeInHierarchy ? player.GetSelectedPiece() : null;
        if (!selected)
        {
            if (root.gameObject.activeSelf) root.gameObject.SetActive(false);
            return;
        }
        bool changed = selected != piece || !root.gameObject.activeSelf;
        if (changed || Time.unscaledTime >= nextCheck)
        {
            nextCheck = Time.unscaledTime + 0.2f;
            var zone = ZoneSystem.instance;
            bool cheat = player.NoCostCheat();
            bool noCost = cheat || zone && zone.GetGlobalKey(selected.FreeBuildKey());
            bool needsStation = selected.m_craftingStation && !cheat && !(zone && zone.GetGlobalKey(GlobalKeys.NoWorkbench));
            if (changed || noCost != free || station.enabled != needsStation || language != Localization.instance.GetSelectedLanguage())
                Bind(selected, noCost, needsStation);
            for (int i = 0; i < used; i++) rows[i].Draw(player.GetInventory(), 1);
            var required = piece.m_craftingStation;
            if (station.enabled)
            {
                bool available = CraftingStation.HaveBuildStationInRange(required.m_name, player.transform.position);
                if (available != inRange)
                {
                    inRange = available;
                    string stationName = JournalUi.Local(required.m_name);
                    station.text = available ? stationName : MenuStyle.Translate($"Requires {stationName}", $"Нужен рядом: {stationName}");
                    station.color = available ? ItemUi.Ink : new Color32(245, 139, 126, 255);
                }
            }
            if (comfort.enabled) UpdateComfort(player);
        }
        var snapping = Snapping(hud);
        JournalUi.Show(snap, snapping && snapping.enabled ? snapping.sprite : null);
    }

    private void Bind(Piece selected, bool noCost, bool needsStation)
    {
        piece = selected;
        free = noCost;
        language = Localization.instance.GetSelectedLanguage();
        root.gameObject.SetActive(true);
        JournalUi.Show(icon, piece.m_icon);
        title.text = JournalUi.Local(piece.m_name);
        CraftingMenu.Put(title.rectTransform, 60, 6, 40, 44);
        description.text = JournalUi.Local(piece.m_description);
        description.enabled = !string.IsNullOrWhiteSpace(description.text);
        float y = 52;
        if (description.enabled)
        {
            float height = Mathf.Min(42, Mathf.Ceil(description.GetPreferredValues(description.text, Width - 2 * Padding, 0).y) + 2);
            CraftingMenu.Put(description.rectTransform, Padding, y, Padding, height);
            y += height + 4;
        }

        used = 0;
        if (!free)
            foreach (var cost in piece.m_resources ?? Array.Empty<Piece.Requirement>())
            {
                if (!RecipePins.IsBuildMaterial(cost)) continue;
                if (used == rows.Count) rows.Add(new BuildPlanner.MaterialRow(materials, art, font, RowHeight));
                rows[used].Bind(cost, used);
                used++;
            }
        for (int i = used; i < rows.Count; i++) rows[i].Root.gameObject.SetActive(false);
        float rowsHeight = used * (RowHeight + 4);
        CraftingMenu.Put(materials, Padding, y, Padding, rowsHeight);
        y += rowsHeight;
        station.enabled = needsStation;
        JournalUi.Show(stationIcon, station.enabled ? piece.m_craftingStation.m_icon : null);
        if (station.enabled)
        {
            inRange = null;
            ItemUi.TopLeft(stationIcon.rectTransform, Padding + 6, y + 1, 22, 22);
            CraftingMenu.Put(station.rectTransform, Padding + 34, y, Padding, 24);
            y += 24;
        }
        lastComfort = -1;
        comfort.enabled = piece.m_comfort > 0;
        if (comfort.enabled)
        {
            CraftingMenu.Put(comfort.rectTransform, Padding, y, Padding, 24);
            y += 24;
        }
        root.sizeDelta = new Vector2(Width, y + 8);
    }

    private void UpdateComfort(Player player)
    {
        // As in SE_Rested, only the best active piece of a group counts. Ungrouped
        // items stack by distinct name. The game excludes placement ghosts here.
        var ghost = Ghost(player);
        Vector3 point = ghost && ghost.activeInHierarchy ? ghost.transform.position : player.transform.position;
        nearby.Clear();
        Piece.GetAllComfortPiecesInRadius(point, 10f, nearby);
        int best = 0;
        foreach (var other in nearby)
            if (piece.m_name == other.m_name || piece.m_comfortGroup != 0 && piece.m_comfortGroup == other.m_comfortGroup)
                best = Mathf.Max(best, other.GetComfort());

        int gain = Mathf.Max(0, piece.m_comfort - best);
        if (gain == lastComfort) return;
        lastComfort = gain;
        comfort.color = gain > 0 ? ItemUi.Accent : ItemUi.Muted;
        comfort.text = gain > 0
            ? MenuStyle.Translate($"Sheltered comfort +{gain}", $"Комфорт в укрытии +{gain}")
            : MenuStyle.Translate("Comfort +0 · already provided", "Комфорт +0 · уже учтено");
    }
}
