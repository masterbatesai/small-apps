"""Turns built apps into release files: one zip per app, SmallApps.exe, and catalog.json.

  python tools/pack.py --built built --out dist --tag v1.0.0

built/ holds SmallApps.exe and one folder per app id (built/taskbar-eta/TaskbarETA.exe ...).
Everything in an app's folder goes into its zip.
"""
import argparse, base64, hashlib, json, pathlib, re, shutil, sys, zipfile

REPO = "https://github.com/masterbatesai/small-apps"
root = pathlib.Path(__file__).resolve().parent.parent
ap = argparse.ArgumentParser()
ap.add_argument("--built", required=True, type=pathlib.Path)
ap.add_argument("--out", required=True, type=pathlib.Path)
ap.add_argument("--tag", required=True)
a = ap.parse_args()

def die(msg): sys.exit("pack.py: " + msg)
def entry(path):
    data = path.read_bytes()
    return {"file": path.name, "url": f"{REPO}/releases/download/{a.tag}/{path.name}", "size": len(data), "sha256": hashlib.sha256(data).hexdigest()}

src = json.loads((root / "catalog/catalog.source.json").read_text("utf-8"))
hub_version = src["hub"]["version"]
for file, pattern in (("hub/Core.cs", rf'Version = "{re.escape(hub_version)}"'), ("hub/Program.cs", rf'AssemblyVersion\("{re.escape(hub_version)}\.0"\)')):
    if not re.search(pattern, (root / file).read_text("utf-8")): die(f"{file} doesn't say version {hub_version}, but catalog.source.json does")

shutil.rmtree(a.out, ignore_errors=True); a.out.mkdir(parents=True)
hub_exe = a.out / "SmallApps.exe"
shutil.copyfile(a.built / "SmallApps.exe", hub_exe)
catalog = {"hub": {"version": hub_version, **entry(hub_exe)}, "apps": []}
for app in src["apps"]:
    folder = a.built / app["id"]
    if not (folder / app["exe"]).is_file(): die(f"{folder / app['exe']} is missing")
    z = a.out / f"{pathlib.Path(app['exe']).stem}-{app['version']}.zip"
    with zipfile.ZipFile(z, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as f:
        for p in sorted(folder.rglob("*")):
            if p.is_file(): f.write(p, p.relative_to(folder).as_posix())
    item = {**app, **entry(z)}
    pic = root / "catalog/previews" / f"{app['id']}.png"
    if pic.is_file(): item["preview"] = base64.b64encode(pic.read_bytes()).decode()
    catalog["apps"].append(item)
(a.out / "catalog.json").write_text(json.dumps(catalog, indent=1, ensure_ascii=False), "utf-8")
for p in sorted(a.out.iterdir()): print(f"{p.stat().st_size:>12,}  {p.name}")
