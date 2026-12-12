# SaS1Explorer

Note: AI was used for writing some of the code in this mod

An in-game runtime inspector, object explorer and C# REPL for Salt and Sanctuary. This is a port
of SaS2Explorer, which is itself a port of UnityExplorer re-targeted to the game's engine.

This mod is part of the Salt and Sacrifice mod port for Salt and Sanctuary. It requires
[SaltedBepInEx](https://github.com/xamionex/SaltedBepInEx).

## Features

- Object Explorer: search live entities, singletons and classes.
- Inspector: browse and edit fields, properties, methods, constructors, lists and dictionaries.
- Method argument editor with typed arguments.
- C# Console: interactive REPL with history, autocomplete and startup scripts.
- Hooks: temporary Harmony hooks with an in-game patch editor.
- Log viewer, mouse inspect and configurable hotkey.

## Install

1. Install SaltedBepInEx and check that the game starts through `run_bepinex.sh`.
2. Copy `amione.SaS1Explorer.dll` and `Mono.CSharp.dll` into
   `BepInEx/plugins/SaS1Explorer/`.
3. Start the game and press F4. The hotkey can be changed in Options.

## Notes

- The game is MonoGame/FNA, not Unity. The Unity object model is replaced with the game's own
  entities.
- In split-screen co-op, mouse inspect maps the left half to the main player and the right half
  to the co-op player.
- While the explorer is open, the game's raw text screens and mouse-only menu controls are
  blocked so typing and clicking stay in the explorer.
- The explorer redraws the game cursor with MouseMgr.isActive and the activeFrame timer, so it
  fades out after ten seconds without input and returns on the next mouse move.
- Log line counts are measured lazily and cached against font generation, language and the
  actual wrap width, so a font or language change does not leave a stale count.
- Only the hotkey and game log options are registered. Unity-only config keys from older builds
  are ignored.
- In-game verification is still pending. Expect rough edges.
- `PORTING_NOTES.md` documents the SaS2Explorer to SaS1Explorer engine mapping.

## Build

The `lib/` folder must contain the game and BepInEx assemblies and is ignored by git. It also
needs `Mono.CSharp.dll`.

    mkdir -p lib
    GAME="/path/to/Salt and Sanctuary"
    cp "$GAME/Salt.exe" "$GAME/FNA.dll" "$GAME/Steamworks.NET.dll" lib/
    cp "$GAME/BepInEx/core/"*.dll lib/
    cp /path/to/Mono.CSharp.dll lib/
    dotnet build SaS1Explorer.csproj -c Release

The release is written to `SaS1Explorer.zip`.

## License

UnityExplorer is MIT licensed. This port keeps that license. SaS1Explorer is not affiliated with
Ska Studios.
