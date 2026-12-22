using UnityEngine;
using UnityEngine.UI;

namespace ValheimNewUI;

internal sealed class MobHealth : MonoBehaviour
{
    private Character owner;
    private HealthGauge gauge;
    private float trail;

    internal static void Attach(RectTransform health, Character owner)
    {
        var rect = ItemUi.Rect(health, "MobHealth");
        var bar = rect.gameObject.AddComponent<MobHealth>();
        bar.owner = owner;
        bar.gauge = rect.gameObject.AddComponent<HealthGauge>();
        bar.gauge.raycastTarget = false;
        // The player gauge is vertical. Rotate it so the same tips and damage trail run left to right.
        float width = Mathf.Max(40, health.rect.width);
        float height = Mathf.Clamp(health.rect.height, 11, 14);
        HudStyle.Center(rect, 0, 0, height * 3, width * 3);
        rect.localRotation = Quaternion.Euler(0, 0, -90);
        rect.localScale = Vector3.one / 3;
        foreach (var image in health.GetComponentsInChildren<Image>(true))
            image.enabled = false;
        bar.LateUpdate();
    }

    private void LateUpdate()
    {
        if (!owner) return;
        var player = Player.m_localPlayer;
        gauge.SetFriendly(player && !BaseAI.IsEnemy(player, owner));
        float fill = Mathf.Clamp01(owner.GetHealthPercentage());
        trail = Mathf.Max(fill, trail - Time.deltaTime * 0.45f);
        gauge.Set(fill, trail, 0, -1, 0, 0);
    }
}
