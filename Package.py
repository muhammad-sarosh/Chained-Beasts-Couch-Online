import argparse
import hashlib
import json
from pathlib import Path
from tempfile import TemporaryDirectory
from zipfile import ZIP_DEFLATED, ZipFile

PLUGIN = Path("ChainedBeasts.CouchOnline.dll")


def manager_package(output):
    with ZipFile(output, "w", ZIP_DEFLATED) as archive:
        archive.write("mod.json")
        archive.write(PLUGIN, f"BepInEx/plugins/{PLUGIN.name}")
        archive.write("icon.png")


def standalone_package(output):
    root = Path("Smoke")
    with ZipFile(output, "w", ZIP_DEFLATED, compresslevel=3) as archive:
        for script in ("Install.cmd", "Install.ps1", "Backup.ps1"):
            archive.write(script)
        archive.write("InstallLinux.py")
        archive.writestr("Install.sh", """#!/usr/bin/env bash
set -eu
command -v python3 >/dev/null || { echo 'Python 3 is required.'; exit 1; }
exec python3 "$(dirname "$0")/InstallLinux.py" "$@"
""")
        for folder in ("BepInEx/core", "BepInEx/interop", "BepInEx/config", "dotnet"):
            for file in (root / folder).rglob("*"):
                if file.is_file() and (folder != "BepInEx/config" or file.name == "BepInEx.cfg"):
                    archive.write(file, "Payload/" + file.relative_to(root).as_posix())
        for name in ("winhttp.dll", "doorstop_config.ini", ".doorstop_version"):
            archive.write(root / name, "Payload/" + name)
        archive.write(PLUGIN, f"Payload/BepInEx/plugins/{PLUGIN.name}")
    with ZipFile(output, "a", ZIP_DEFLATED) as archive:
        hashes = {name[len("Payload/"):]: hashlib.sha256(archive.read(name)).hexdigest()
                  for name in archive.namelist() if name.startswith("Payload/")}
        archive.writestr("Payload.json", json.dumps(hashes))
    with ZipFile(output) as archive:
        assert archive.testzip() is None
        assert not any("DirectLab" in f or ".Test.dll" in f or "SaveData" in f for f in archive.namelist())
        print(len(archive.namelist()), "files verified")


def main():
    parser = argparse.ArgumentParser(description="Package Couch Online for BeastManager.")
    parser.add_argument("--standalone", action="store_true", help="Also build the standalone installer")
    args = parser.parse_args()
    manifest = json.loads(Path("mod.json").read_text(encoding="utf-8"))
    version = manifest["version"]
    if not PLUGIN.is_file():
        parser.error("Run Build.ps1 first.")
    # BepInPlugin stores the short version as a length-prefixed UTF-8 string after the name.
    version_bytes = version.encode("utf-8")
    marker = b"Chained Beasts Couch Online" + bytes([len(version_bytes)]) + version_bytes
    if marker not in PLUGIN.read_bytes():
        parser.error("The compiled plugin version differs from mod.json. Rebuild with Build.ps1.")
    if f'"Chained Beasts Couch Online", "{version}"' not in Path("Plugin.cs").read_text(encoding="utf-8"):
        parser.error("Plugin.cs and mod.json must declare the same version.")

    dist = Path("dist")
    dist.mkdir(exist_ok=True)
    packages = {manifest["updates"]["asset"].format(version=version): manager_package}
    if args.standalone:
        packages[f"CouchOnline-{version}-standalone.zip"] = standalone_package
    with TemporaryDirectory(dir=dist) as temp:
        for name, build in packages.items():
            archive = Path(temp) / name
            build(archive)
            archive.replace(dist / name)
            print(dist / name)


if __name__ == "__main__":
    main()
