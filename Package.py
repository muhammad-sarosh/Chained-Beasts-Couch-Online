import hashlib
import json
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED

root = Path("Smoke")
with ZipFile("CouchOnline-0.2.3-test.zip", "w", ZIP_DEFLATED, compresslevel=3) as archive:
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
            if file.is_file():
                archive.write(file, "Payload/" + file.relative_to(root).as_posix())
    for name in ("winhttp.dll", "doorstop_config.ini", ".doorstop_version"):
        archive.write(root / name, "Payload/" + name)
    archive.write("ChainedBeasts.CouchOnline.dll", "Payload/BepInEx/plugins/ChainedBeasts.CouchOnline.dll")
with ZipFile("CouchOnline-0.2.3-test.zip", "a", ZIP_DEFLATED) as archive:
    hashes = {name[len("Payload/"):]: hashlib.sha256(archive.read(name)).hexdigest()
              for name in archive.namelist() if name.startswith("Payload/")}
    archive.writestr("Payload.json", json.dumps(hashes))
with ZipFile("CouchOnline-0.2.3-test.zip") as archive:
    assert archive.testzip() is None
    assert not any("DirectLab" in f or ".Test.dll" in f or "SaveData" in f for f in archive.namelist())
    print(len(archive.namelist()), "files verified")
