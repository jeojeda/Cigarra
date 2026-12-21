# Cigarra

<img src="yak/icon.png" alt="Cigarra icon" width="96" align="right">

**Enable and disable Grasshopper plug-ins without moving or deleting them, and switch between named sets of
plug-ins ("profiles").**

Cigarra is a Grasshopper plug-in for Rhino on Windows. It adds a **Cigarra** menu to the Grasshopper editor with
a window that lists every `.gha` installed on your computer, shows which ones are loaded and which components and
tabs each one adds, and lets you turn them on and off.

It is meant for people who have many plug-ins installed but only need some of them for a given project:
fewer tabs, fewer loading errors and, often, a faster Grasshopper start.

> **Changes take effect when you restart Rhino.** .NET cannot unload an assembly that is already loaded, so a
> plug-in you disable keeps working until Rhino closes. Pending changes are highlighted in the window.

## How it works

Grasshopper already has a built-in way to skip a plug-in: when it starts, it ignores any `.gha` that has a
marker file with the same name next to it. Cigarra only creates and deletes those marker files. **It never moves,
renames or deletes a `.gha`.**

| Rhino | Marker file | Grasshopper's rule (`GH_ComponentServer.ExternalFiles`) |
|---|---|---|
| Rhino 7 | `Kangaroo.no6` | `File.Exists(Path.ChangeExtension(gha, ".no6"))` |
| Rhino 8.0 – 8.7 | `Kangaroo.no6` | same as Rhino 7 |
| Rhino 8.8 and later | `Kangaroo.no8` | `".no" + RhinoApp.ExeVersion` (also `.no8-<scheme>` for a single Rhino scheme) |
| Rhino 9 | `Kangaroo.no9` | same rule as Rhino 8.8 |

Cigarra uses the marker of the Rhino it runs in. It checks for `GH_ComponentServer.NoLoadExtension`, the
property added in Rhino 8.8, instead of guessing from the version number. From Rhino 8.8, disabling a plug-in in
Rhino 8 does not disable it in Rhino 7, even in a shared folder such as `Libraries`.

### User Objects (`.ghuser`): listed, not disabled

Cigarra only enables and disables plug-in assemblies (`.gha`). Grasshopper always loads User Objects: every
`.ghuser` in `%APPDATA%\Grasshopper\UserObjects` and in the active version folder of each Package Manager package,
including subfolders. It has no marker file for them.

Some plug-ins are distributed partly or entirely as User Objects, for example Mesh+, Pufferfish's SubD components
or most of Isopod's fields. Their tabs stay in Grasshopper even when a profile disables the plug-in's `.gha`, and
User Objects that rely on a disabled plug-in will show errors when placed on the canvas.

Cigarra lists User Objects as read-only rows, so every tab can be explained:

- one row per subfolder of `UserObjects`, and one per package that installs `.ghuser` files;
- the tabs and components they add in the current session;
- "Always loads (cannot be disabled)" as their state;
- a warning on a disabled package whose User Objects still load.

To stop loading them, move their folder out of `UserObjects`, or uninstall the package, while Rhino is closed.

## Features

- **One list for every plug-in folder:**
  - `%APPDATA%\Grasshopper\Libraries`, including subfolders;
  - the Package Manager folders (`%APPDATA%\McNeel\Rhinoceros\packages\7.0`, `8.0` and `9.0`);
  - the folders added with `GrasshopperDeveloperSettings`, read from the Grasshopper API;
  - any other folder Grasshopper loads from (installers, `.ghlink` files).
- **Per plug-in:** whether it is loaded in this session, whether it will load after a restart, and its
  components grouped by tab and panel (for loaded plug-ins).
- **Search and filters:** search also matches component and tab names. Filter by source and by state.
- **Named profiles**, e.g. "Mesh Modeling" and "NURBS Only":
  - apply them from the window or from **Cigarra → Apply profile**;
  - plug-ins are identified by file name, so a profile keeps working after a package update;
  - plug-ins that are not in a profile are left alone.
- **Packages stay disabled when the Package Manager updates them.** Each new version is installed in a new
  folder without the marker. Cigarra re-creates it when Grasshopper starts, when its window is opened or
  refreshed, and when Rhino closes.
- **Package Manager aware:**
  - reads the package's `manifest.txt` to know which version is active;
  - picks the framework folder (`net48`, `net7.0`, `net8.0`…) that matches the running .NET;
  - disables all framework copies of a package together, so switching runtime with `SetDotNetRuntime` does not
    bring it back.
- **Duplicates:** plug-ins installed twice for the same Rhino are flagged ⚠. The context menu can keep one copy
  and disable the others.
- **Disabled in another Rhino:** markers of other Rhino versions are shown, e.g. "off in R7".
- **Plug-ins this Rhino does not load** (the other Rhino's packages, old versions) are hidden by default and can
  be shown with a checkbox.
- **Safety:**
  - marker files created by Grasshopper itself or by other tools are only deleted after confirmation;
  - settings are written atomically;
  - Cigarra never lists itself, so it cannot disable itself.
- **Languages:** English and Spanish, following Rhino's language.

Settings and profiles are stored in `%APPDATA%\Cigarra\settings.json`, shared by all Rhino versions.

## Installing

- **Package Manager:** search for `cigarra` in `_PackageManager` (once published).
- **Local package:** install it with yak:
  ```bash
  "C:\Program Files\Rhino 8\System\Yak.exe" install cigarra-<version>-rh7_0-win.yak
  ```
- **Manual:** copy `Cigarra.gha` to `%APPDATA%\Grasshopper\Libraries` and unblock it (right-click → Properties →
  Unblock).

**Before uninstalling**, use *Cigarra › Uninstall Cigarra › Restore all plug-ins*. It deletes every marker file
Cigarra created, for every Rhino version, and leaves markers from Grasshopper or other tools alone. Then uninstall the
package or delete `Cigarra.gha`. Otherwise the plug-ins you disabled stay disabled, because Grasshopper keeps
skipping them.

## Compatibility

| Rhino | Status |
|---|---|
| Rhino 8 (8.8 and later), Windows | Tested |
| Rhino 9, Windows | Tested |
| Rhino 7, Windows | Basic checks only (loads and lists plug-ins); not part of the full test |
| Rhino 8.0 – 8.7 | Supported by design (`.no6`), not tested |

Built once for .NET Framework 4.8 against RhinoCommon and Grasshopper 7.0 (the oldest Rhino 7 SDK). This is
because Grasshopper refuses a `.gha` built against a newer SDK than the running one. Rhino 8 loads it both in
its default .NET runtime and in .NET Framework mode.

## Building

Requires the .NET 8 SDK; the build also works on Linux and macOS.

```bash
dotnet build src/Cigarra/Cigarra.csproj -c Release
```

```bash
dotnet run --project tests/Cigarra.CoreTests
```

```bash
python3 tools/pack_yak.py
```

The last command creates `dist/cigarra-<version>-rh7_0-win.yak`, `-rh8_0-win.yak` and `-rh9_0-win.yak` (the same
`.gha`; the tag decides which Rhino's Package Manager offers it). The core (`src/Cigarra/Core`) has no Rhino
dependency and is covered by the tests above.

## Development

Cigarra was designed, specified and tested in Rhino by Juan Ojeda. Most of the code was written with the help of AI
coding assistants under his direction, and verified with automated tests and hands-on testing in Rhino 8 and Rhino 9, plus
basic checks in Rhino 7.

## License

- **Source code:** [MIT](LICENSE).
- **Name and images:** the name **Cigarra**, the cicada icon and all images in this repository are **not**
  covered by the MIT license. See [NOTICE](NOTICE).
