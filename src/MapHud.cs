using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class MapHud : IDisposable
{
    private static readonly System.Reflection.FieldInfo SharedFade = AccessTools.Field(typeof(Minimap), "m_sharedMapDataFade");
    private static readonly AccessTools.FieldRef<Minimap, Vector3> MapOffset =
        AccessTools.FieldRefAccess<Minimap, Vector3>("m_mapOffset");
    private static readonly AccessTools.FieldRef<Minimap, Vector3> MoveInertia =
        AccessTools.FieldRefAccess<Minimap, Vector3>("m_moveInertia");
    private static readonly Action<Minimap, Vector3> CenterMap =
        AccessTools.MethodDelegate<Action<Minimap, Vector3>>(AccessTools.Method(typeof(Minimap), "CenterMap"));

    internal static bool CanOpen => Minimap.instance && Player.m_localPlayer && !Game.m_noMap;

    internal static void OpenAtPlayer(OnlinePlayers.Peer peer)
    {
        if (peer == null || !CanOpen || !ZNet.instance) return;
        var local = Player.m_localPlayer.transform.position;
        if (peer.IsSelf) Open(local);
        else
        {
            // Use the current public position from the same list as the native map markers.
            foreach (var info in ZNet.instance.GetPlayerList())
            {
                if (info.m_characterID != peer.Character || !info.m_publicPosition) continue;
                Open(info.m_position);
                break;
            }
        }

        void Open(Vector3 target)
        {
            InventoryGui.instance.Hide();
            var map = Minimap.instance;
            map.SetMapMode(Minimap.MapMode.Large);
            MoveInertia(map) = Vector3.zero;
            MapOffset(map) = target - local;
            CenterMap(map, target);
        }
    }

    private readonly RectTransform root, area, pinRoot, mapRoot, caption, pvp;
    // The ring artwork, in its source pixels: the inner circle frames the map and the small
    // circle below it holds the wind indicator.
    private const float RingWidth = 865, RingHeight = 961, RingInner = 396.7f, RingOuter = 420;
    private static readonly Vector2 RingCenter = new(432.4f, 433.5f), WindCenter = new(432.4f, 865.8f);
    private const float WindRadius = 68.3f;
    // The map reaches into the middle of the band so the frame always covers its edge.
    private const float MapRadius = (RingInner + RingOuter) * 0.5f;

    private readonly CircleMap terrain;
    private readonly Hud hud;
    private readonly Image marker, ship, wind, windFace, ring, ringShadow;
    private readonly TextMeshProUGUI biome, clock;
    private readonly Image author;
    private readonly TextMeshProUGUI authorLabel;
    private readonly Image leftOrnament, rightOrnament;
    private readonly List<Image> mapPins = new();
    private readonly Compass compass;
    private readonly RestHud rest;
    private HiddenGraphics nativeMap;
    private HiddenGraphics nativeAuthor;
    private Minimap owner;
    private Image windSource, shipSource;
    private float lastSize;
    private int lastMinute = -1;
    private string lastAuthor, lastAuthorPrefix;
    private float authorWidth;
    private readonly RectTransform notice;
    private readonly DiscoveryLight wave;
    private static Game announcedWorld;
    private static int lastAnnouncement;
    private bool sleeping, wakePending;
    private readonly Image menuIcon;
    private readonly TMP_Text noticeKey, noticeCount;
    private float nextKey;

    internal MapHud(Hud hud, RectTransform parent, Artwork art)
    {
        this.hud = hud;
        var font = hud.m_healthText.font;
        var displayFont = HudStyle.DisplayFont(font);
        root = ItemUi.Rect(parent, "MapHud");
        ItemUi.Stretch(root, Vector2.zero, Vector2.zero);
        area = ItemUi.Rect(root, "MinimapArea");
        area.anchorMin = area.anchorMax = area.pivot = Vector2.one;
        area.anchoredPosition = new Vector2(-24, -23);
        var map = mapRoot = ItemUi.Rect(area, "RoundMinimap");
        ItemUi.Stretch(map, Vector2.zero, Vector2.zero);
        ringShadow = HudStyle.Shadow(map, art, 0.8f);
        var mapBack = ItemUi.Image(map, "Backing", art["disc"]);
        mapBack.color = new Color32(14, 22, 21, 255);
        ItemUi.Stretch(mapBack.rectTransform, Vector2.zero, Vector2.zero);
        terrain = ItemUi.Rect(map, "MapTexture").gameObject.AddComponent<CircleMap>();
        terrain.raycastTarget = false;
        ItemUi.Stretch(terrain.rectTransform, Vector2.zero, Vector2.zero);
        pinRoot = ItemUi.Rect(map, "Pins");
        ItemUi.Stretch(pinRoot, Vector2.zero, Vector2.zero);
        // Opaque, and above the map, so nothing of the map shows inside the small circle.
        windFace = ItemUi.Image(map, "WindBadge", art["disc"]);
        windFace.color = new Color32(14, 22, 21, 255);
        ring = ItemUi.Image(map, "Ring", art["map-ring"]);
        ring.preserveAspect = true;
        marker = ItemUi.Image(map, "Player", art["player-marker"]);
        marker.rectTransform.sizeDelta = new Vector2(23, 23);
        ship = ItemUi.Image(map, "Ship");
        ship.preserveAspect = true;
        ship.rectTransform.sizeDelta = new Vector2(21, 21);
        wind = ItemUi.Image(map, "WindDirection", art["wind"]);
        wind.preserveAspect = true;

        pvp = ItemUi.Rect(map, "PvPStatus");
        pvp.sizeDelta = new Vector2(26, 36);
        var pvpShade = HudStyle.Shadow(pvp, art, 0.94f);
        HudStyle.Center(pvpShade.rectTransform, 0, 0, 48, 44);
        var swords = ItemUi.Image(pvp, "Swords", art["pvp-swords"]);
        swords.color = ItemUi.Warning;
        HudStyle.Center(swords.rectTransform, 0, 5, 26, 26);
        var swordShadow = swords.gameObject.AddComponent<Shadow>();
        swordShadow.effectColor = new Color(0, 0, 0, 0.8f);
        swordShadow.effectDistance = new Vector2(0, -1.5f);
        var pvpLabel = ItemUi.Text(pvp, "Label", font, 12, new Color32(255, 221, 213, 255));
        pvpLabel.alignment = TextAlignmentOptions.Center;
        pvpLabel.fontStyle = FontStyles.Bold;
        pvpLabel.text = "PVP";
        HudStyle.Center(pvpLabel.rectTransform, 0, -12, 26, 12);
        author = ItemUi.Image(map, "BuildingAuthor", art["pill"]);
        author.color = new Color32(123, 151, 145, 210);
        var authorPlate = ItemUi.Image(author.transform, "Backing", art["pill"]);
        authorPlate.color = new Color32(15, 23, 22, 250);
        ItemUi.Stretch(authorPlate.rectTransform, Vector2.one, -Vector2.one);
        var hammer = ItemUi.Image(author.transform, "Hammer", art["build-hammer"]);
        hammer.color = new Color32(135, 196, 182, 255);
        ItemUi.TopLeft(hammer.rectTransform, 9, 6, 16, 16);
        authorLabel = ItemUi.Text(author.transform, "Name", font, 16, ItemUi.Ink);
        authorLabel.alignment = TextAlignmentOptions.MidlineLeft;
        authorLabel.textWrappingMode = TextWrappingModes.NoWrap;
        authorLabel.overflowMode = HudStyle.ClippedText(authorLabel);
        authorLabel.richText = authorLabel.parseCtrlCharacters = false;
        ItemUi.Stretch(authorLabel.rectTransform, new Vector2(31, 1), new Vector2(-10, -1));
        pvp.gameObject.SetActive(false);
        author.gameObject.SetActive(false);

        caption = ItemUi.Rect(map, "Location");
        caption.anchorMin = caption.anchorMax = new Vector2(0.5f, 0);
        caption.pivot = new Vector2(0.5f, 1);
        caption.anchoredPosition = new Vector2(0, -7);
        var shade = HudStyle.Shadow(caption, art, 0.79f);
        ItemUi.Stretch(shade.rectTransform, new Vector2(-68, -39), new Vector2(68, 34));
        leftOrnament = ItemUi.Image(caption, "LeftOrnament", art["map-ornament"]);
        rightOrnament = ItemUi.Image(caption, "RightOrnament", art["map-ornament"]);
        leftOrnament.color = rightOrnament.color = ItemUi.Accent;
        rightOrnament.rectTransform.localScale = new Vector3(-1, 1, 1);
        biome = ItemUi.Text(caption, "Biome", displayFont, 20, ItemUi.Ink);
        biome.alignment = TextAlignmentOptions.Center;
        biome.overflowMode = HudStyle.ClippedText(biome);
        biome.textWrappingMode = TextWrappingModes.NoWrap;
        clock = ItemUi.Text(caption, "WorldTime", displayFont, 17, ItemUi.Accent);
        clock.alignment = TextAlignmentOptions.Center;
        rest = new RestHud(caption, art, displayFont);
        compass = new Compass(root, art, font, displayFont);
        notice = ItemUi.Rect(root, "DiscoveryNotice");
        notice.anchorMin = notice.anchorMax = notice.pivot = Vector2.one;
        notice.sizeDelta = new Vector2(66, 52);
        notice.anchoredPosition = new Vector2(-9, -6);
        wave = DiscoveryLight.Create(notice, true);
        var shadow = HudStyle.Shadow(notice, art, 0.95f);
        ItemUi.Stretch(shadow.rectTransform, new Vector2(-24, -18), new Vector2(24, 18));
        menuIcon = ItemUi.Image(notice, "MenuBars", art.UiKit("icon-menu"));
        HudStyle.Center(menuIcon.rectTransform, -13, 10, 26, 26);
        noticeCount = ItemUi.Text(notice, "NewCount", displayFont, 20, ItemUi.Accent);
        ItemUi.TopLeft(noticeCount.rectTransform, 35, 2, 34, 28);
        noticeCount.enableAutoSizing = true;
        noticeCount.fontSizeMin = 12;
        noticeCount.fontSizeMax = 20;
        noticeKey = ItemUi.Text(notice, "InventoryKey", font, 14, ItemUi.Ink);
        noticeKey.alignment = TextAlignmentOptions.Center;
        ItemUi.TopLeft(noticeKey.rectTransform, 0, 28, 62, 20);
    }

    internal void Refresh(Player player, bool visible, float highlightDistance, float markerDistance)
    {
        bool asleep = player && player.IsSleeping();
        if (sleeping && player && !asleep) wakePending = true;
        sleeping = asleep;
        var map = Minimap.instance;
        if (map != owner)
        {
            nativeMap?.Restore();
            nativeMap = null;
            owner = map;
            if (map && map.m_smallRoot)
            {
                nativeMap = new HiddenGraphics(map.m_smallRoot);
                nativeMap.SetRaycasts(false);
                windSource = map.m_windMarker ? map.m_windMarker.GetComponentInChildren<Image>(true) : null;
                shipSource = map.m_smallShipMarker ? map.m_smallShipMarker.GetComponentInChildren<Image>(true) : null;
            }
        }
        if (root.gameObject.activeSelf != visible) root.gameObject.SetActive(visible);
        bool mapVisible = map && map.m_smallRoot && map.m_smallRoot.activeInHierarchy && map.m_mapImageSmall;
        if (mapVisible && nativeAuthor == null && hud.m_hoveredPieceAuthorWindow)
        {
            nativeAuthor = new HiddenGraphics(hud.m_hoveredPieceAuthorWindow);
            nativeAuthor.SetRaycasts(false);
        }
        else if (!mapVisible && nativeAuthor != null)
        {
            nativeAuthor.Restore();
            nativeAuthor = null;
        }
        if (!visible) return;

        int count = NewDiscoveries.Count;
        // A portal or reopening the HUD can reactivate the hierarchy in the same world.
        bool ready = mapVisible && !asleep && !player.IsTeleporting() && !player.InIntro();
        if (ready && (announcedWorld != Game.instance || wakePending || lastAnnouncement != NewDiscoveries.Announcements))
        {
            announcedWorld = Game.instance;
            lastAnnouncement = NewDiscoveries.Announcements;
            wakePending = false;
            wave.Restart();
        }
        bool playing = ready && wave.RefreshWave(menuIcon.rectTransform);
        bool showNotice = ready && (playing || count > 0);
        if (notice.gameObject.activeSelf != showNotice) notice.gameObject.SetActive(showNotice);
        if (showNotice)
        {
            noticeCount.enabled = count > 0;
            if (count > 0) noticeCount.SetText("{0}", count);
            if (Time.unscaledTime >= nextKey)
            {
                nextKey = Time.unscaledTime + 0.5f;
                noticeKey.text = Localization.instance.GetBoundKeyString("Inventory", true);
            }
        }
        if (mapRoot.gameObject.activeSelf != mapVisible) mapRoot.gameObject.SetActive(mapVisible);

        float size = Mathf.Clamp(root.rect.width * 0.15f, 170, 250);
        if (size != lastSize)
        {
            area.sizeDelta = new Vector2(size, size);
            // Icon centre is 55 units from the edge, map starts at 24. Allow 24 beyond it.
            wave.rectTransform.sizeDelta = Vector2.one * (2 * (size - 7));
            caption.sizeDelta = new Vector2(size, 48);
            LayoutRing(size);
            ItemUi.TopLeft(biome.rectTransform, 24, 1, size - 48, 27);
            ItemUi.TopLeft(clock.rectTransform, 0, 27, size, 20);
            AlignOrnaments(size);
            lastSize = size;
        }
        if (mapVisible)
        {
            RefreshIndicators(player, size);
            var pins = MapFilterMemory.Pins(map);
            RefreshMap(map, pins, size);
            rest.Refresh(player);
            compass.Refresh(player, pins, MapFilterMemory.FindLastDeathPin(pins), MapFilterMemory.Visible(map),
                SharedFade?.GetValue(map) is float fade ? fade : 0, highlightDistance, markerDistance);
        }
        else
        {
            compass.Hide();
        }
    }

    private void RefreshIndicators(Player player, float size)
    {
        bool showPvp = player.IsPVPEnabled();
        if (pvp.gameObject.activeSelf != showPvp) pvp.gameObject.SetActive(showPvp);

        var piece = player.GetHoveringPiece(); // Valheim only returns a target in build mode.
        bool showAuthor = piece && piece.GetCreator() != 0;
        if (author.gameObject.activeSelf != showAuthor) author.gameObject.SetActive(showAuthor);
        if (!showAuthor) return;

        string name = CreatorName(piece);
        string prefix = MenuStyle.Translate("Author: ", "Автор: ");
        if (name != lastAuthor || prefix != lastAuthorPrefix)
        {
            lastAuthor = name;
            lastAuthorPrefix = prefix;
            authorLabel.text = prefix + name.Replace('\r', ' ').Replace('\n', ' ');
            authorWidth = Mathf.Ceil(authorLabel.GetPreferredValues(authorLabel.text).x) + 41;
        }
        float maxWidth = Mathf.Clamp(root.rect.width - size - 48, 64, 230);
        float width = Mathf.Min(authorWidth, maxWidth);
        if (author.rectTransform.sizeDelta.x != width) author.rectTransform.sizeDelta = new Vector2(width, 28);
    }

    private static string CreatorName(Piece piece)
    {
        // The saved world history includes authors who are no longer connected.
        var history = ZNet.World?.m_playerHistory;
        int index = piece.GetCreatorPlatformUserIdIndex();
        if (history != null && index >= 0 && index < history.Count)
        {
            var creator = history[index];
            string name = creator.m_serverAssignedDisplayName ?? creator.m_displayName;
            if (!string.IsNullOrWhiteSpace(name)) return name;
        }
        return Localization.instance.Localize("$build_piece_author_unknown");
    }

    private void RefreshMap(Minimap map, List<Minimap.PinData> pins, float size)
    {
        var source = map.m_mapImageSmall;
        if (terrain.texture != source.texture) terrain.texture = source.texture;
        if (terrain.material != source.material) terrain.material = source.material;
        if (terrain.uvRect != source.uvRect) terrain.uvRect = source.uvRect;

        if (map.m_biomeNameSmall && biome.text != map.m_biomeNameSmall.text)
        {
            biome.text = map.m_biomeNameSmall.text;
            AlignOrnaments(size);
        }
        if (EnvMan.instance)
        {
            int minute = Mathf.FloorToInt(Mathf.Repeat(EnvMan.instance.GetDayFraction(), 1) * 1440);
            if (minute != lastMinute)
            {
                lastMinute = minute;
                clock.text = $"{minute / 60:00}:{minute % 60:00}";
            }
        }

        marker.enabled = map.m_smallMarker && map.m_smallMarker.gameObject.activeInHierarchy;
        if (marker.enabled) marker.rectTransform.rotation = map.m_smallMarker.rotation;
        ship.enabled = shipSource && shipSource.gameObject.activeInHierarchy;
        marker.enabled &= !ship.enabled;
        if (ship.enabled)
        {
            ship.sprite = shipSource.sprite;
            ship.rectTransform.rotation = map.m_smallShipMarker.rotation;
        }
        wind.enabled = EnvMan.instance;
        if (wind.enabled)
        {
            // The minimap keeps north up, so the icon turns to where the wind blows.
            var direction = EnvMan.instance.GetWindDir();
            float intensity = Mathf.Clamp01(EnvMan.instance.GetWindIntensity());
            wind.rectTransform.localEulerAngles = new Vector3(0, 0, -Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg);
            // Calm air fades the gusts; a gale makes them bright and a little larger.
            wind.color = Color.Lerp(new Color32(150, 190, 180, 150), new Color32(170, 255, 236, 255), intensity);
            float scale = Mathf.Lerp(0.85f, 1.08f, intensity);
            wind.rectTransform.localScale = new Vector3(scale, scale, 1);
        }

        int shown = 0;
        Vector2 sourceSize = source.rectTransform.rect.size;
        if (pins != null && sourceSize.x > 0 && sourceSize.y > 0)
        {
            foreach (var pin in pins)
            {
                if (!pin.m_icon || !pin.m_uiElement || pin.m_uiElement.parent != map.m_pinRootSmall) continue;
                Vector2 relative = pin.m_uiElement.anchoredPosition / sourceSize - Vector2.one * 0.5f;
                if (relative.sqrMagnitude > 0.46f * 0.46f) continue;
                if (shown == mapPins.Count) mapPins.Add(ItemUi.Image(pinRoot, "Pin"));
                var image = mapPins[shown++];
                image.sprite = pin.m_icon;
                image.color = pin.m_checked ? Color.Lerp(pin.m_iconElement.color, ItemUi.Muted, 0.45f) : pin.m_iconElement.color;
                image.preserveAspect = true;
                image.rectTransform.anchoredPosition = relative * size;
                image.rectTransform.sizeDelta = pin.m_uiElement.rect.size * (size / sourceSize.x);
                image.enabled = true;
            }
        }
        for (int i = shown; i < mapPins.Count; i++) mapPins[i].enabled = false;
    }

    private void LayoutRing(float size)
    {
        float scale = size / (MapRadius * 2);
        // Keep the whole ring on screen: it reaches past the map at the top and on the right.
        area.anchoredPosition = new Vector2(-16 - (RingWidth - RingCenter.x - MapRadius) * scale,
            -14 - (RingCenter.y - MapRadius) * scale);
        var center = new Vector2(RingWidth, RingHeight) * 0.5f;
        // Source pixels run downwards; UI coordinates run upwards from the map centre.
        Vector2 Place(Vector2 source) => new Vector2(source.x - RingCenter.x, RingCenter.y - source.y) * scale;
        HudStyle.Center(ring.rectTransform, 0, 0, RingWidth * scale, RingHeight * scale);
        ring.rectTransform.anchoredPosition = Place(center);
        HudStyle.Center(ringShadow.rectTransform, 0, 0, RingWidth * scale * 1.35f, RingHeight * scale * 1.3f);
        ringShadow.rectTransform.anchoredPosition = Place(center) + new Vector2(0, -4);
        var windAt = Place(WindCenter);
        float face = (WindRadius + 8) * scale * 2;
        HudStyle.Center(windFace.rectTransform, windAt.x, windAt.y, face, face);
        HudStyle.Center(wind.rectTransform, windAt.x, windAt.y, WindRadius * scale * 1.45f, WindRadius * scale * 1.45f);
        // Anchor the right edges to the left of the map and reserve separate rows.
        pvp.anchorMin = pvp.anchorMax = Vector2.up;
        pvp.pivot = author.rectTransform.pivot = new Vector2(1, 0.5f);
        author.rectTransform.anchorMin = author.rectTransform.anchorMax = Vector2.up;
        float row = size * 0.48f;
        pvp.anchoredPosition = new Vector2(-12, -row + 38);
        author.rectTransform.anchoredPosition = new Vector2(-12, -row);
        // The location caption sits under the ring's lowest point.
        caption.anchoredPosition = new Vector2(0, -((RingHeight - RingCenter.y) * scale - size * 0.5f) + 2);
    }

    private void AlignOrnaments(float size)
    {
        float textWidth = Mathf.Min(size - 48, biome.GetPreferredValues(biome.text).x);
        float width = (size - textWidth) * 0.5f - 8;
        HudStyle.Center(leftOrnament.rectTransform, (width - size) * 0.5f, 9, width, 10);
        HudStyle.Center(rightOrnament.rectTransform, (size - width) * 0.5f, 9, width, 10);
    }

    public void Dispose()
    {
        nativeMap?.Restore();
        nativeAuthor?.Restore();
        ItemUi.Destroy(root);
    }
}

// The game's terrain material can render on a circular mesh without relying on stencil support.
internal sealed class CircleMap : RawImage
{
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        const int segments = 72;
        mesh.Clear();
        var rect = GetPixelAdjustedRect();
        var uv = uvRect;
        mesh.AddVert(rect.center, color, uv.center);
        for (int i = 0; i <= segments; i++)
        {
            float angle = i * Mathf.PI * 2 / segments;
            var unit = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 0.5f;
            mesh.AddVert(rect.center + unit * rect.size, color, uv.center + unit * uv.size);
            if (i > 0) mesh.AddTriangle(0, i + 1, i);
        }
    }
}
