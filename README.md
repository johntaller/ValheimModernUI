<p align="center">
  <img src=".github/banner.svg" alt="MODERN UI" style="transform: scale(150%)" width="100%">
  <img style="border: 2px dashed orange; padding: 5px" src=".github/banner2.svg" alt="STATE DEVELOPING" width="max">
  
---

  <h3>Below are gameplay clips showcasing some of the game's features. The visuals are not final, and everything is subject to significant changes in the future.</h3>

---

  <img src=".github/bannerpreview.svg" alt="PREVIEW" width="max">
  <img style="border-radius: 14px;" src=".github/hpfood.gif" alt="GIF PREVIEW 1" width="max">
  <img style="border-radius: 14px;" src=".github/hpfoodhover.gif" alt="GIF PREVIEW 2" width="max">
  <img style="border-radius: 14px;" src=".github/steitadr.gif" alt="GIF PREVIEW 3" width="max">
  <img style="border-radius: 14px;" src=".github/qsesc.gif" alt="GIF PREVIEW 4" width="max">
  <img style="border-radius: 14px;" src=".github/mplay.gif" alt="GIF PREVIEW 5" width="max">
</p>

## Merge notes for `feature-teleport`

Both settings under **Modern UI → Gameplay** are independent and enabled by default.

- `PortalTransition` replaces the local player's distant teleport screen. The scene and HUD spiral into the portal's glow, then a pixel-art tunnel with flying runes reveals the destination. Wood and stone portals share the same ring of light. Short dungeon fades and item restrictions stay unchanged.
- `FastPortals` starts loading linked destinations earlier in solo play with no connected peers. It lowers the minimum wait from 8 to 2.5 seconds when the active area is loaded. Valheim still checks the destination and floor. Multiplayer keeps the original timing.

When merging, keep the Harmony hooks in [PortalTransition.cs](src/PortalTransition.cs) and the uGUI effects in [PortalTunnel.cs](src/PortalTunnel.cs) together. Preserve initialization in `Plugin.cs`, cleanup in `NotificationHud.cs`, both toggles in `ModernSettingsPage.cs` and the `portal-stream` and `portal-runes` textures registered in `Artwork.cs`. Run the [portal checks](DEVELOPMENT.md#portal-checks) after merging.
