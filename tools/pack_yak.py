#!/usr/bin/env python3
"""Builds dist/<name>-<version>-rh7_0-win.yak without yak.exe (a .yak is a zip with manifest.yml at the root).

rh7_0: built against RhinoCommon 7, so the Package Manager offers it to Rhino 7 and Rhino 8.
win:   Windows only (WinForms UI).
On Windows you can instead run `yak build --platform win` in a folder with manifest.yml and the .gha.
"""
import pathlib, re, sys, zipfile

root = pathlib.Path(__file__).resolve().parent.parent
manifest = root / "yak" / "manifest.yml"
gha = root / "src" / "Cigarra" / "bin" / "Release" / "net48" / "Cigarra.gha"
files = {"manifest.yml": manifest, "Cigarra.gha": gha, "icon.png": root / "yak" / "icon.png", "LICENSE.txt": root / "LICENSE", "NOTICE.txt": root / "NOTICE",
         "README.md": root / "README.md"}

text = manifest.read_text(encoding="utf-8")
name = re.search(r"^name:\s*(\S+)", text, re.M).group(1)
version = re.search(r"^version:\s*(\S+)", text, re.M).group(1)
if not re.fullmatch(r"[a-z0-9][a-z0-9_-]*", name):
    sys.exit(f"invalid package name: {name}")
if not re.fullmatch(r"\d+\.\d+\.\d+([-+][0-9A-Za-z.-]+)?", version):
    sys.exit(f"version must be SemVer: {version}")
for k, p in files.items():
    if not p.is_file():
        sys.exit(f"missing {p} (build first: dotnet build src/Cigarra/Cigarra.csproj -c Release)")

out = root / "dist" / f"{name}-{version}-rh7_0-win.yak"
out.parent.mkdir(exist_ok=True)
with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
    for arcname, p in files.items():
        z.write(p, arcname)
print(out)
