# Developing ShipbreakerVR

A VR mod for **Hardspace: Shipbreaker** (Unity 2020.3, Mono, HDRP 10.x), built as a BepInEx 5 plugin that loads
OpenXR at runtime. Tested with Meta Quest via Virtual Desktop (VDXR runtime). For players, see the [README](README.md).

- New to software? Start with the German guide [docs/EINSTIEG.md](docs/EINSTIEG.md).
- How the game works and why the mod does what it does: [docs/NOTES.md](docs/NOTES.md)
- Release notes: [docs/releases/](docs/releases)

## Layout
- `src/ShipbreakerVR/` – the BepInEx plugin (C#, net48). One file per concern; [CLAUDE.md](CLAUDE.md) (section
  *Layout*) names every module with a line on what it does, among them the larger newer ones: `VrSuitLocal` (the new
  body), `VrLooseTools` (tools afloat on a line), `VrChargeByHand` (demo charges by hand), `VrPullOff` (things pulled
  off by hand), `VrKiosk`, `VrThumbSkin`, `VrDetonatorLights`. [docs/NOTES.md](docs/NOTES.md) tells why each does what
  it does.
- `unity/ShipbreakerVRUnity/` – helper project (Unity 2020.3.35f1). Builds the `xrmanager` AssetBundle with the
  XR/OpenXR settings and collects the OpenXR DLLs (menu *ShipbreakerVR → Build for the game*).
  The project holds only the build script: the XR settings, the scene and the project settings are created by the
  build script through Unity's XR Plug-in Management and OpenXR APIs each time it runs.
- `tools/build-release.sh` – builds the release ZIP
- `tools/control-images.py` – draws the control overviews in `docs/images`; run it after changing a control

## Building
```
dotnet build src/ShipbreakerVR -c Release -p:GameDir="C:\path\to\Hardspace Shipbreaker"
```
Expects BepInEx and the Unity XR DLLs in the game folder (`BepInEx\core`, `BepInEx\plugins\ShipbreakerVR`).
`GameDir` defaults to Steam's standard library folder; it can also be set as an environment variable. Without an
installed game, set the three folders the build reads instead:
```
dotnet build src/ShipbreakerVR -c Release -p:ManagedDir=<Shipbreaker_Data/Managed> -p:BepInExDir=<BepInEx/core> -p:XrDir=<folder with Unity.XR.*.dll>
```
Copy the resulting `ShipbreakerVR.dll` to `BepInEx\plugins\ShipbreakerVR\`, or with BepInEx's ScriptEngine to
`BepInEx\scripts\` (see [docs/NOTES.md](docs/NOTES.md), "Reloading without restarting the game").
The DLL's version comes from `Plugin.Version` in `Plugin.cs`.

## Checks
```
tools/check.sh -p:GameDir="C:\path\to\Hardspace Shipbreaker"
```
builds the plugin with warnings as errors and runs the tests in `tests/ShipbreakerVR.Tests` (xUnit, .NET 8). Run it
before every pull request. The tests cover logic that runs without the engine: the settings (ranges, the thrust
range's gap, complete option texts), the hands' states (`VrHand`), the tool belt's zones, reading the tool fit and the
render resolution that fits into video memory. They load the plugin and the game's managed DLLs, so they need the
game's whole `Shipbreaker_Data/Managed` folder, not only the DLLs the build references. A test must not reach an
engine call (`Transform`, `Rigidbody`, `Input`, `Quaternion.Euler`, ...); move the logic into a function that takes
plain values, like `VrToolBelt.ZoneAt` or `VrResolution.FitScale`. There is no CI on GitHub: the game's DLLs cannot
go into the public repository.

## Testing without the headset
Set `[Test] Testmodus = true` in `BepInEx\config\de.marczahn.shipbreakervr.cfg` to run test scripts (examples in
`tools/vr-tests/`, commands at the top of `src/ShipbreakerVR/VrTestScript.cs`). To run VR without a headset, also set
`MockRuntime = true` and copy Unity's mock runtime from the helper project's package cache
(`Library/PackageCache/com.unity.xr.openxr@1.2.8/MockRuntime/windows/x64/openxr_loader.dll`) to
`BepInEx\plugins\ShipbreakerVR\MockRuntime\mock_runtime.dll`. Both need a restart; see
[docs/NOTES.md](docs/NOTES.md), "Testing without the headset".

## From the Unity helper project to a release
*ShipbreakerVR → Build for the game* in `unity/ShipbreakerVRUnity` writes `Output/` in the game's folder structure.
`tools/build-release.sh` reads the same files from a flatter `DEPLOY_DIR`, copied from `Output/` like this:

| `DEPLOY_DIR/` | from `Output/` | goes to (game folder) |
|---|---|---|
| `plugin/` | `BepInEx/plugins/ShipbreakerVR/*.dll` (`Unity.XR.*`, `Unity.InputSystem`) | `BepInEx/plugins/ShipbreakerVR/` |
| `native/` | `Shipbreaker_Data/Plugins/x86_64/` (`UnityOpenXR.dll`, `openxr_loader.dll`) | `Shipbreaker_Data/Plugins/x86_64/` |
| `subsys/` | `Shipbreaker_Data/UnitySubsystems/UnityOpenXR/UnitySubsystemsManifest.json` | `Shipbreaker_Data/UnitySubsystems/UnityOpenXR/` |
| `bundles/` | `AssetBundles/` (`xrmanager`, `xrmanager.manifest`) | `BepInEx/plugins/ShipbreakerVR/AssetBundles/` |

`plugin/` also serves as `XrDir` for building the plugin. License texts in the release come only from the repo
(`LICENSE`, `DISCLAIMER.md`, `licenses/`); the `licenses/` folder the Unity build writes also holds the license files of
the shipped Unity packages, for checking that `licenses/` still covers them when a package is upgraded. The steps
for a release are in `.claude/skills/release/SKILL.md`.

## No game files
The mod must not contain files from Hardspace: Shipbreaker, unchanged or modified: no assets (textures, models,
sounds, shaders, AssetBundles, ...), no code (game DLLs, decompiled source) and no game data, neither in the repo nor
in a release. Reference the game's DLLs from the game folder at build time only. `tools/build-release.sh` refuses to
build a ZIP that contains a file identical to one in `Shipbreaker_Data`. Details in `CLAUDE.md`, "No game files".

## Settings file
All settings are stored in `BepInEx\config\de.marczahn.shipbreakervr.cfg`. The keys are German
(`Bild/Weltmassstab`, `Steuerung/Drehen`, ...) and stay that way so existing user settings survive.

## License
MIT, see [LICENSE](LICENSE). Third-party components keep their own licenses, see [licenses/](licenses) and
[docs/INSTALL.md](docs/INSTALL.md#included-third-party-components).
