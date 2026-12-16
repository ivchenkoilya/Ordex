from pathlib import Path
artifacts = Path(__file__).resolve().parents[1] / "artifacts"
folder = artifacts / "windows"
paths = sorted(folder.rglob("*"),key=lambda p:-len(p.parts))
assert (folder / "Ordex.exe").exists()
with (artifacts / "uninstall.nsh").open("w",encoding="utf-8") as out:
    for p in paths:
        name = str(p.relative_to(folder)).replace("/", "\\")
        op = "RMDir" if p.is_dir() else "Delete"
        print(f'{op} "$INSTDIR\\{name}"',file=out)
