from pathlib import Path
import tempfile, os, subprocess, zipfile, sys, json, hashlib
with tempfile.TemporaryDirectory(dir=Path.cwd()) as tmp:
    root = Path(tmp)
    kit = root / 'Installer folder'
    version = json.loads(Path("mod.json").read_text())["version"]
    with zipfile.ZipFile(f"dist/CouchOnline-{version}-standalone.zip") as z:
        z.extractall(kit)
    steam = root / '.var/app/com.valvesoftware.Steam/data/Steam/steamapps'
    steam.mkdir(parents=True)
    lib = root / "Games Library"
    (steam/'libraryfolders.vdf').write_text(f'"path" "{lib.as_posix()}"')
    game = lib / 'steamapps/common/Chained Beasts'
    for name in ('ChainedBeasts.exe','GameAssembly.dll','ChainedBeasts_Data/il2cpp_data/Metadata/global-metadata.dat'):
        dest=game/name
        dest.parent.mkdir(parents=True,exist_ok=True)
        os.link(Path('Smoke')/name,dest)
    saves=lib/'steamapps/compatdata/3569420/pfx/drive_c/users/steamuser/AppData/LocalLow/Featherweight Games/ChainedBeasts'
    saves.mkdir(parents=True)
    for name in ('SaveData','SaveDataPrivate'):
        (saves/name).write_text('fixture')
    env=dict(os.environ,USERPROFILE=str(root),TMP=str(root),TEMP=str(root))
    (root/'python3').write_bytes(b'#!/bin/bash\nexec python "$@"\n')
    def run(ok=True):
        result=subprocess.run([r'C:\Program Files\Git\bin\bash.exe','-c','PATH="$PWD:$PATH" bash "Installer folder/Install.sh"'],cwd=root,env=env,capture_output=True,text=True)
        print(result.stdout,result.stderr)
        assert (result.returncode==0)==ok
    conflict=game/'winhttp.dll'
    conflict.write_text('existing')
    run(False)
    assert conflict.read_text()=='existing' and not (game/'BepInEx').exists()
    conflict.unlink()
    run()
    run()
    assert len(list(kit.glob('Backups/*/SaveData')))==1
    for name,sha in json.loads((kit/'Payload.json').read_text()).items():
        assert hashlib.sha256((game/name).read_bytes()).hexdigest()==sha
    print('Verified all files')
