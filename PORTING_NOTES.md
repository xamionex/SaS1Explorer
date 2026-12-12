# SaS1Explorer porting notes

This file records the concrete SaS2Explorer -> SaS1Explorer mapping, the
changes forced by the Salt and Sanctuary engine, and anything that could not
be carried over.

## Source

The port starts from the complete SaS2Explorer source tree (85 C# files,
about 11.5k lines) and keeps the file layout, class names, panel structure,
cache/inspector model, hook system, console and log. Only engine-facing code
was adapted.

## Engine mapping

| SaS2Explorer | SaS1Explorer |
| --- | --- |
| `Common.Color`, `Vector2`, `Rectangle`, `Keys`, `ButtonState`, `GamePadState`, `SpriteEffects`, `Viewport` | FNA types in `Microsoft.Xna.Framework` |
| `Menumancer.hud.Text` | `ProjectTower.hud.Text` |
| `Menumancer.UIFormat.UIRender.DrawRect` | `ProjectTower.hud.InterfaceRender.DrawRect(rect, alpha, boxIdx, brite)` |
| `ProjectMage.Game1.nullTex` | `ProjectTower.Game1.nullTex` |
| `ProjectMage.gamestate.GlobalInputMgr` | `ProjectTower.gamestate.GlobalInputMgr` |
| `ProjectMage.config.MouseMgr` | `ProjectTower.hud.MouseMgr` (different namespace, flags are `isClick`, not `isLeftClick`) |
| `ProjectMage.player.menu.PlayerKeyboard` | `SaS1Explorer.Input.SaS1Keyboard`, a `TextInputEXT` + keyboard-poll adapter modelled on `NameCharacter` / `SetRandomizerSeed` |
| `ProjectMage.config.InputProfile.Update(int)` | `ProjectTower.config.InputProfile.Update(int)` (same shape, `inputMapping` is public) |
| `GameState.Update` hook | `Game1.Update(GameTime)` postfix |
| `GameDraw.DrawGame` hook | `Game1.Draw(GameTime)` postfix (draws after the game's backbuffer pass) |
| `FrameworkImpl.GraphicsDevice` | `Game1.graphics.GraphicsDevice` (falls back to `SpriteTools.sprite.GraphicsDevice`) |
| `ScrollManager` (SaS2 layer) | `MapEdit.ScrollManager`, same `GetScreenLoc` math |
| `CharMgr.character` | same, `Character[128]`, `exists`/`loc`/`hp`/`monsterIdx`/`playerIdx` |
| `PlayerMgr.player` | same, `Player[4]`, `ID`/`active`/`charIdx` |
| `GameSessionMgr.gameSession` | no equivalent; providers use `Game1.game`, `MapMgr.map` and the static managers |
| `ParticleManager.particleList` | same, `ParticleList[]` with `Particle.exists`/`loc`/`ID`/`type` |

## Text rendering

Salt and Sanctuary's glyph renderer has no inline color markup. The whole
explorer relies on color tags (signature highlighting, log colors, value
types), so `UI/GameUI.cs` implements a small markup renderer:

- `<color=#RRGGBB>`, `<color=#RRGGBBAA>`, `<color=name>` and `</color>` are
  resolved into runs, each drawn with its own color.
- The legacy SaS2 color chars U+02EC..U+02F6 are also mapped.
- Unknown tags (for example generic type names such as `List<int>`) are
  rendered literally instead of being dropped.
- Word wrap is implemented in `GameUI` because the SaS1 renderer has no wrap
  mode. This is used by the log panel, the console preview and multiline
  editors.

## Text input

SaS1 has no re-usable `PlayerKeyboard`. `SaS1Keyboard` subscribes to
`TextInputEXT.TextInput` while a field is focused, maps control characters to
`Keys`, and polls arrows/Home/End/Delete/Escape from
`GlobalInputMgr.ks`. Reference counting keeps the OS text input alive while
multiple fields are focused and releases it when the explorer closes.

The game's name and randomizer seed screens also use `TextInputEXT`. The
adapter detects those screens, leaves their OS text input running, and only
subscribes to its events instead of starting a second one. The game's
`OnTextInput` handlers are skipped while the explorer is open, and stopping
the explorer never stops text input that a game screen still owns.

## Mouse

- Clicks are captured in a `MouseMgr.Update` postfix. While the explorer is
  open the values are removed from `MouseMgr.isClick` / `isRightClick` and
  from the scroll timers, so the game's menus and inventory cannot react to
  clicks or wheel movement that belong to the explorer. `UIManager` consumes
  the captured click on the same frame.
- Cursor position: `MouseMgr.mLoc` in window pixels, divided by
  `VirtualScale` for the virtual 1080p UI.
- Wheel: the game exposes decaying `isScrollUp`/`isScrollDown` timers, not
  edge flags. The explorer reads `Mouse.GetState().ScrollWheelValue` and
  compares to the previous frame.
- The game cursor is hidden while the explorer is open and redrawn with the
  vanilla tile `(1344, 192, 64, 64)`, rotation `0.7853982`, origin `(0, 32)`.

## Input blocking

- Gameplay: `InputProfile.Update(int)` prefix, same as SaS2Explorer.
- Menus: `Player.UpdateGamepad` computes `keyUp`/`keyDown`/`keyAccept` and
  friends directly from `GlobalInputMgr` and the gamepad, so it is skipped
  and all of its fields and queued clicks are cleared while the explorer is
  open.
- "Press any button" states poll `PlayerMgr.GetAcceptGamepadIdx(bool)`
  directly; that method is stubbed to return -1 while the explorer is open.
- The mouse click/wheel capture above covers the draw-time mouse handlers in
  the inventory and dialog menus.
- The remaining raw input polls are skipped while the explorer is open:
  `NameCharacter.SelectedUpdate`, `SelectName.SelectedUpdate`,
  `SetRandomizerSeed.SelectedUpdate`, `RemapKey.SelectedUpdate` and
  `InterfaceRender.DrawQuantityBox`.

## Object providers

- Characters and players from `CharMgr.character` / `PlayerMgr.player`.
- Particles from `ParticleManager.particleList`, capped at 256 results.
- Managers: `Game1.game`, `MapMgr.map`, and `Type` entries for
  `GameStateManager`, `ScrollManager`, `CharMgr`, `PlayerMgr`,
  `ParticleManager`, `MonsterCatalog`, `LootCatalog`.
- Class search and singleton search are unchanged from SaS2Explorer, with
  `game`, `Game` and `map` added to the singleton field names.

## Options

Only the working options are registered:

- `log_unity_debug` mirrors `Common.gamestate.GameLog.WriteLog` into the
  explorer Log tab (default off). The key name is kept for config parity.
- The default hotkey stays F4. SaS1 DevTools uses F9 and Tweaks uses F1-F3.
- `Force_Unlock_Mouse`, `Disable_EventSystem_Override`,
  `Disable_Setup_Force_ReLoad_ManagedAssemblies`, `Bypass_UniverseLib_ICall`,
  `startup_delay_time`, `show_explorer_notification`, `auto_close_inspector`
  and `default_inspector_tab` are no longer registered because they had no
  effect in SaS1. Old config keys are ignored.

## Blockers and unverified items

No subsystem was removed. The plugin loads with the full mod set. The following still need
focused in-game checks:

1. Mono.CSharp REPL. The same net45 `Mono.CSharp.dll` used by SaS2Explorer is
   shipped. If the evaluator fails under Salt's Mono runtime, the exact
   exception is logged by `ConsoleController.DisableConsole` and the rest of
   the explorer keeps working.
2. `TextInputEXT` text entry in every field (click to focus, Enter to submit,
   Escape to unfocus) and the name/seed screen ownership handoff.
3. Inline markup rendering and word wrap in the game's glyph font.
4. Mouse inspect hit-testing against the live camera, including both halves of
   split-screen co-op.
5. Hooks: temporary patch compilation and Harmony apply/unapply.
6. All inspector editors (string, enum, color, struct, list, dictionary) and
   the method argument editor.

In split-screen co-op, mouse inspect now maps the left half to the main player
and the right half to the co-op player. The overlay UI itself always spans the
whole window.

## Deliberate differences from SaS2Explorer

- UI text is scaled by the viewport scale so the virtual 1080p layout keeps
  its proportions at resolutions other than 1080p.
- `RuntimeHelper` restores the SaS2 engine blacklist for
  `Microsoft.Xna.Framework` and `Microsoft.Xna.Framework.Graphics`. Game types
  that contain FNA values remain inspectable; engine internals do not.
- `GameUI` renders tags and wrapping itself instead of relying on engine
  support that SaS1 does not have.
- The log line count is cached per message instead of being recomputed every
  frame.
