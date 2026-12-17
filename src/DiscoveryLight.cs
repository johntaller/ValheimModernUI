using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

// A soft quarter-disc behind toasts, or a travelling halo centred on the menu icon.
internal sealed class DiscoveryLight : MaskableGraphic
{
    private bool wave;
    private float start = float.NegativeInfinity;
    private bool glowing;
    private float transitionStart, initialAlpha;

    internal static DiscoveryLight Create(Transform parent, bool wave)
    {
        var rect = ItemUi.Rect(parent, wave ? "DiscoveryWave" : "DiscoveryGlow");
        var light = rect.gameObject.AddComponent<DiscoveryLight>();
        light.raycastTarget = false;
        light.wave = wave;
        if (wave) HudStyle.Center(rect, -13, 10, 400, 400);
        else
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.right;
            rect.sizeDelta = new Vector2(325, 307.5f);
            rect.gameObject.SetActive(false);
        }
        return light;
    }

    internal void Restart() => start = Time.unscaledTime;

    internal void RefreshGlow(bool showing, bool obscured, float now)
    {
        if (!showing && !gameObject.activeSelf) return;
        if (!showing && obscured)
        {
            glowing = false;
            gameObject.SetActive(false);
            return;
        }

        if (glowing != showing)
        {
            // Resume from the current opacity if another batch arrives mid-fade.
            initialAlpha = gameObject.activeSelf ? canvasRenderer.GetAlpha() : 0;
            transitionStart = now;
            glowing = showing;
            if (showing) gameObject.SetActive(true);
        }

        float elapsed = now - transitionStart;
        if (showing)
        {
            float pulse = 0.8f + 0.2f * Mathf.Cos(elapsed * (2 * Mathf.PI / 3f));
            canvasRenderer.SetAlpha(Mathf.SmoothStep(initialAlpha, pulse, elapsed / 0.25f));
        }
        else
        {
            const float fadeDuration = 0.9f;
            canvasRenderer.SetAlpha(Mathf.SmoothStep(initialAlpha, 0, elapsed / fadeDuration));
            if (elapsed >= fadeDuration) gameObject.SetActive(false);
        }
    }

    internal bool RefreshWave(RectTransform icon)
    {
        const float period = 2.6f, duration = 2.2f;
        float elapsed = Time.unscaledTime - start;
        bool playing = elapsed < 2 * period + duration;
        if (gameObject.activeSelf != playing) gameObject.SetActive(playing);
        if (!playing)
        {
            icon.localScale = Vector3.one;
            return false;
        }
        float t = Mathf.Clamp01(Mathf.Repeat(elapsed, period) / duration);
        icon.localScale = Vector3.one * (1 + 0.1f * Mathf.Sin(Mathf.PI * t));
        float scale = Mathf.Lerp(0.08f, 1, t);
        rectTransform.localScale = new Vector3(scale, scale, 1);
        canvasRenderer.SetAlpha(Mathf.Clamp01(t * 8) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.83f, 1, t))));
        return true;
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var r = rectTransform.rect;
        Vector2 origin = wave ? r.center : new Vector2(r.xMax, r.yMin);
        Vector2 extent = wave ? r.size / 2 : r.size;
        if (wave)
        {
            Band(0.76f, 0.93f, 0, 0.32f);
            Band(0.93f, 0.965f, 0.32f, 0.92f);
            Band(0.965f, 1, 0.92f, 0);
        }
        else
        {
            const float intensity = 0.7f;
            Band(0, 0.46f, 0.33f * intensity, 0.18f * intensity);
            Band(0.46f, 1, 0.18f * intensity, 0);
        }

        void Band(float inner, float outer, float a, float b)
        {
            for (int i = 0; i <= (wave ? 96 : 24); i++)
            {
                float angle = (wave ? i : i + 24) * Mathf.PI / 48;
                var dir = new Vector2(Mathf.Cos(angle) * extent.x, Mathf.Sin(angle) * extent.y);
                int n = mesh.currentVertCount;
                mesh.AddVert(origin + inner * dir, new Color(1, 0.65f, 0.13f, a), Vector2.zero);
                mesh.AddVert(origin + outer * dir, new Color(1, 0.75f, 0.26f, b), Vector2.zero);
                if (i == 0) continue;
                mesh.AddTriangle(n - 2, n - 1, n);
                mesh.AddTriangle(n, n - 1, n + 1);
            }
        }
    }
}
