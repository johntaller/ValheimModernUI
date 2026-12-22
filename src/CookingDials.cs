using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace ValheimNewUI;

internal sealed class CookingDials
{
    private readonly RectTransform root;
    private readonly Artwork art;
    private readonly TMP_FontAsset font;
    private readonly List<Piece> pieces = new();
    private readonly List<Dial> pool = new();
    private Transform layer;
    private float nextScan, lastRange;

    internal CookingDials(RectTransform parent, Artwork art, TMP_FontAsset font)
    {
        root = parent;
        this.art = art;
        this.font = HudStyle.BrandFont(font);
    }

    internal void Hide()
    {
        foreach (var dial in pool) dial.Hide();
        nextScan = 0;
    }

    internal void Dispose()
    {
        foreach (var dial in pool) dial.Dispose();
        pool.Clear();
        nextScan = 0;
    }

    internal void Refresh(Camera camera, Vector3 eye, float range, RectTransform card)
    {
        var hud = EnemyHud.instance;
        var current = hud && hud.m_hudRoot ? hud.m_hudRoot.transform : null;
        if (!ReferenceEquals(current, layer))
        {
            Dispose();
            layer = current;
        }
        if (!layer) return;
        if (range != lastRange || Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + 0.5f;
            lastRange = range;
            pieces.Clear();
            if (range > 0) Piece.GetAllPiecesInRadius(eye, range, pieces);
            int count = 0;
            foreach (var piece in pieces)
            {
                if (!piece) continue;
                InteractionProgress meal;
                if (piece.TryGetComponent<CookingStation>(out var station) && station.isActiveAndEnabled)
                    meal = InteractionProgress.Cooking(station, true);
                else if (piece.TryGetComponent<Smelter>(out var furnace) && furnace.isActiveAndEnabled)
                    meal = InteractionProgress.Smelting(furnace);
                else continue;
                if (meal.Text == null) continue;
                if (count == pool.Count) pool.Add(new Dial(layer, art, font));
                pool[count++].Bind(piece, meal);
            }
            for (int i = count; i < pool.Count; i++) pool[i].Hide();
        }
        foreach (var dial in pool) dial.Place(camera, root, eye, range, card);
    }

    private sealed class Dial
    {
        private readonly RectTransform rect;
        private readonly WorldIndicator indicator;
        private readonly ProgressRing ring;
        private readonly TextMeshProUGUI time;
        private Piece station;
        private float height;

        internal Dial(Transform root, Artwork art, TMP_FontAsset font)
        {
            rect = ItemUi.Rect(root, "CookingClock");
            indicator = rect.gameObject.AddComponent<WorldIndicator>();
            rect.sizeDelta = new Vector2(68, 68);
            var disc = ItemUi.Image(rect, "Face", art["disc"]);
            disc.color = new Color(0.06f, 0.10f, 0.11f, 0.9f);
            ItemUi.Stretch(disc.rectTransform, Vector2.zero, Vector2.zero);
            ring = ItemUi.Rect(rect, "Ring").gameObject.AddComponent<ProgressRing>();
            ring.raycastTarget = false;
            ItemUi.Stretch(ring.rectTransform, Vector2.zero, Vector2.zero);
            time = ItemUi.Text(rect, "Remaining", font, 20, ItemUi.Ink);
            time.alignment = TextAlignmentOptions.Center;
            time.textWrappingMode = TextWrappingModes.NoWrap;
            time.enableAutoSizing = true;
            time.fontSizeMin = 12;
            time.fontSizeMax = 20;
            ItemUi.Stretch(time.rectTransform, new Vector2(7, 7), new Vector2(-7, -7));
        }

        internal void Bind(Piece source, InteractionProgress meal)
        {
            if (source != station)
            {
                station = source;
                indicator.Source = source.transform;
                height = 0.8f;
                if (source.TryGetComponent<CookingStation>(out var stove))
                {
                    foreach (var slot in stove.m_slots)
                        if (slot) height = Mathf.Max(height, slot.position.y - source.transform.position.y);
                }
                else
                {
                    foreach (var collider in source.GetComponentsInChildren<Collider>())
                        if (collider.enabled && !collider.isTrigger)
                            height = Mathf.Max(height, collider.bounds.max.y - source.transform.position.y);
                }
            }
            ring.Set(meal.Fraction);
            time.text = meal.Text;
        }

        internal void Hide()
        {
            station = null;
            if (!rect || !rect.gameObject.activeSelf) return;
            indicator.Source = null;
            rect.gameObject.SetActive(false);
        }

        internal void Dispose() => ItemUi.Destroy(rect);

        internal void Place(Camera camera, RectTransform root, Vector3 eye, float range, RectTransform card)
        {
            if (!station || !station.isActiveAndEnabled) { Hide(); return; }
            var position = station.transform.position;
            var top = position.y + height;
            var point = camera.WorldToViewportPoint(new Vector3(position.x, top + 0.55f, position.z));
            bool show = point.z > 0 && point.x > 0 && point.x < 1 && point.y > 0 && point.y < 1 &&
                (position - eye).sqrMagnitude <= range * range;
            if (rect.gameObject.activeSelf != show) rect.gameObject.SetActive(show);
            if (!show) return;
            Rect area = root.rect;
            Rect viewport = camera.rect;
            var screen = new Vector2(area.xMin + area.width * (viewport.x + point.x * viewport.width),
                area.yMin + area.height * (viewport.y + point.y * viewport.height));
            // Keep the entire dial clear of the reticle and the interaction card.
            if (card)
            {
                Vector2 min = root.InverseTransformPoint(card.TransformPoint(card.rect.min));
                Vector2 max = root.InverseTransformPoint(card.TransformPoint(card.rect.max));
                if (screen.x > min.x - 38 && screen.x < max.x + 38 &&
                    screen.y > min.y - 38 && screen.y < max.y + 38)
                    screen.y = max.y + 38;
                if (Mathf.Abs(screen.x - area.center.x) < 52 && Mathf.Abs(screen.y - area.center.y) < 52)
                    screen.y = area.center.y + 52;
            }
            rect.position = root.TransformPoint(screen);
        }
    }
}
