# PoV HUD stat length checks

This isolated test uses the final InventorySlots DLL, an unmodified PoV DLL and the original Valheim managed assemblies on Valheim's bundled Windows x64 Mono runtime. It does not start Unity or a game session and does not publicize the game assemblies.

```powershell
./build/HudStatBarSmoke/Run-MonoSmoke.ps1 -PovDll '<installed PathOfValheiman.dll>' -OptionalDependencyDirectory '<Jotunn directory>'
```

The runner builds only this test executable. Build/deploy InventorySlots separately before running it. The native host source is reused from `InventoryActions/build/CompatibilitySmoke/MonoHost.cpp`. Input SHA-256 hashes, the run output and exit code are stored under `obj/MonoHost-x64`.

Checks cover the native PoV-free fallback, both orders of the original PoV and InventorySlots HUD prefixes, one logarithmic conversion, shared Rune Shield/ward and reserved HP/eitr length contracts, several PoV cap settings, live Linear/Logarithmic changes, bridge cleanup and rejection of an unrelated same-signature implementation. Only the Unity-facing bodies of the original `Hud.Set*BarSize` methods are replaced with capture sinks; the original PoV prefixes, `Cap`/`Length`, and InventorySlots hooks execute. Rune Shield drawing and reserved-segment rendering are checked through their original IL call contracts and shared numerical extents, not rendered in Unity. Visual placement, game-frame update order and actual character resource changes still require an in-game check.
