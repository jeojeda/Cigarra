# Changelog

## 1.2.0

- User Objects (`.ghuser`) are listed as read-only rows: one per subfolder of `%APPDATA%\Grasshopper\UserObjects`
  and one per package that installs them, with their tabs and components. Grasshopper always loads them, so they
  show "Always loads (cannot be disabled)".
- A disabled package whose User Objects still load (for example Isopod) shows a warning, explaining why its tab
  stays in Grasshopper.
- Plug-ins Grasshopper loaded from folders Cigarra does not scan are listed as "loaded from elsewhere", so no tab is
  left unexplained.
- *Uninstall Cigarra › Restore all plug-ins* in the Cigarra menu: deletes every marker Cigarra created, for every
  Rhino version, so no plug-in stays disabled after uninstalling.
- Files the running Rhino does not load (other Rhinos' packages, old versions) can no longer get a useless marker.
- Confirmation boxes are brought to the front, so they cannot open hidden behind Rhino.
- Rhino 9: scans `packages\9.0` and uses `.no9` markers; published for Rhino 7, 8 and 9 in the Package Manager.

## 1.1.1 (first public release)

- List every installed `.gha` (Libraries, Package Manager folders, GrasshopperDeveloperSettings folders and other
  Grasshopper load folders), with load state, components and tabs.
- Enable and disable plug-ins with Grasshopper's own marker files: `.no6` in Rhino 7 and Rhino 8.0–8.7, `.no8`
  from Rhino 8.8.
- Named profiles, applied from the window or the Cigarra menu.
- Keep packages disabled when the Package Manager updates them.
- Package Manager aware: active version from `manifest.txt`, framework folders (`net48`, `net7.0`, `net8.0`),
  sibling copies disabled together.
- Duplicate detection, markers of other Rhino versions, hidden rows for plug-ins this Rhino does not load.
- English and Spanish user interface.
