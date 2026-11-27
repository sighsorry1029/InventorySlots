# Appearance camera contract check

Build the mod with `dotnet build InventorySlots.csproj -c Debug -p:DeployToGame=true`.
Build this isolated test with `dotnet build build/AppearanceCameraSmoke/AppearanceCameraSmoke.csproj -c Debug`.
Use the repository's native Mono host (`InventoryActions/build/CompatibilitySmoke/MonoHost.cpp`,
build instructions in `build/PathOfValheimanSmoke/Run-MonoSmoke.ps1`):

```powershell
& $monoHost $originalMono $originalManaged $monoEtc $testExe $modDll $originalManaged $bepInExCore
```

`GetCameraPosition(float, out Vector3, out Quaternion)`, `m_camera` and the
`Vector3 m_playerPos` follow position must retain their original private access.
The test checks that the production postfix reads the follow position by value,
installs the hook before and
after a competing prefix, compiles field/out/ref/`__runOriginal` injection on
game Mono, invokes the patched wrapper with the native engine body skipped,
checks unchanged output and removes both owners. Loader/Unity startup services
are fixtures; no game world, collision or rendered camera is exercised here.

The movement fixture invokes the original `Player.SetControls` with the production
Harmony prefix installed. It checks the player's movement and look vectors for
W and D against a pitched preview camera, a stale pose, blocked UI and tab close,
then verifies hook removal. Camera transforms, frame time, input focus and the
animator use fixtures.

The same process exercises the Stats page's modifier calculations and text on an
isolated original-game player, including stacked and skill-specific effects, equipment
set progress, separate flat and percentage block costs, cached cover, and optional ADM
resistance/fall rows in English and Korean. Append a compatible AdditiveDamageModifier
DLL path to also check the real binding, resistance hand-off and changing fall settings
on game Mono. For each of
the four armor channels the render fixture swaps the actual equipped reference,
including a higher-quality copy and a different prefab. It checks the original visual setters, owner ZDO hash and
mask, observer draw arguments, character custom-data reload, clearing a slot and
local-only previews. Prefab identity, ownership and outbound replication are
isolated engine boundaries in this fixture.

The hand fixture exercises the original held and stowed setters for a sword
and shield, the owner's ZDO and the observer's draw arguments. It checks shield
pattern fallback, quality updates for the same mesh, and restoration after
a refused backpack preview and a stowed-item preview. Mesh lookup and drawing use fixtures.
The dual-weapon fixture checks both held models, their remote originals and the single
sheathed pair. Append a ValheimArmory DLL path to the command above to also install
its actual mirror postfix in the isolated host and verify its live registry. Additional
arguments can name dependency directories such as the profile's Jotunn plugin directory.

The equipped-gallery fixture clicks a cape and leg look, checks retained previews and
scroll position, and verifies that taking gear off removes its looks and prevents
payment. It covers search privacy, category availability, shared sorting rules,
applied and favorite ordering, clearing bookmarks for unequipped pieces and
restoring a saved hidden piece. The native preview and equipped-target paths run
on Mono. The UI, prefab source and final payment use fixture boundaries.

2026-11-11: passed with original Valheim 1.0.21 client build 26249040. The managed
`CraftingFrameTests` also passed 106 camera checks. Logs/contract report and final
Debug deployment hashes are in `artifacts/pov-appearance-camera-20261111`.
The whole project retains its existing publicizer build configuration; this new
hook binds private access explicitly through Harmony and was checked against
unmodified originals. No Armoire dependency is added.

Game checks still needed: front/full-body framing with narrow and ultrawide
screens and moved panels; left-drag only in empty space; left-click item drop/transfer, right-click equip and
cancel-item-drag; indoor walls and slopes; tab/dialog switches and rapid reopen;
death, teleport, attachment, logout, focus loss and other camera mods. Verify
unchanged zoom/facing and normal camera restoration. These automated checks do
not establish game/multiplayer execution or FPS improvements.
