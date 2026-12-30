"""Build and check a self-contained x64 desktop application on the target OS."""

import argparse
import filecmp
import os
from pathlib import Path
import platform
import re
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory


ROOT = Path(__file__).resolve().parents[1]
NAME = "JAM Usage Analyzer"
PROJECT = "src/UsageAnalyzer.csproj"
THEMES = Path("app/assets/JAM Themes.json")


def assemble(system, work):
    windows = system == "windows"
    rid = "win-x64" if windows else "linux-x64"
    launcher = NAME + (".exe" if windows else "")
    publish = work / "publish"
    subprocess.run(["dotnet", "restore", PROJECT, "--locked-mode"], cwd=ROOT, check=True)
    # Keep the RID-specific restore separate from the portable project lock file.
    subprocess.run([
        "dotnet", "publish", PROJECT, "-c", "Release", "-r", rid,
        "--self-contained", "true", "-o", str(publish),
        "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true",
        "-p:DebugType=None", "-p:DebugSymbols=false",
        f"-p:NuGetLockFilePath={work / 'publish.lock.json'}",
    ], cwd=ROOT, check=True)
    unexpected = {p.name for p in publish.iterdir() if p.suffix.lower() != ".pdb"} - {launcher}
    if unexpected:
        raise SystemExit(f"Unexpected publish files {sorted(unexpected)}")

    folder = work / NAME
    support = folder / "app"
    support.mkdir(parents=True)
    shutil.copy2(publish / launcher, folder / launcher)
    if not windows:
        (folder / launcher).chmod(0o755)
    for name in ("README.md", "LICENSE", "THIRD-PARTY-NOTICES.txt"):
        shutil.copy2(ROOT / name, support / name)
    (folder / THEMES).parent.mkdir()
    shutil.copy2(ROOT / "assets" / THEMES.name, folder / THEMES)
    manual = (support / "README.md").read_text(encoding="utf-8")
    images = set(re.findall(r"!\[[^\]]*\]\((docs/screenshots/[a-zA-Z0-9_-]+\.png)\)", manual))
    if not images or len(images) != manual.count("](docs/screenshots/"):
        raise SystemExit("Check the manual screenshot references")
    for relative in images:
        png = ROOT / relative
        if png.is_symlink() or not png.is_file():
            raise SystemExit(f"Missing or redirected screenshot {relative}")
        destination = support / "docs/screenshots" / png.name
        destination.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(png, destination)
    return folder, launcher


def install(folder, launcher, target):
    # Replace only the generated files. Never clear a user's portable directory.
    files = [Path(launcher)]
    files.extend(p.relative_to(folder) for p in (folder / "app").rglob("*") if p.is_file())
    for relative in files:
        dest = target / relative
        if dest.parent.resolve() != dest.parent:
            raise SystemExit(f"Refusing to write through a redirected directory {dest.parent}")
        dest.parent.mkdir(parents=True, exist_ok=True)
        # Users can edit or clear the portable collection in place.
        if relative == THEMES and (dest.exists() or dest.is_symlink()):
            continue
        with TemporaryDirectory(dir=dest.parent) as stage:
            staged = Path(stage) / relative.name
            shutil.copy2(folder / relative, staged)
            staged.replace(dest)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("system", choices=("windows", "linux"))
    system = parser.parse_args().system
    expected_os = {"windows": "win32", "linux": "linux"}[system]
    if sys.platform != expected_os or platform.machine().lower() not in ("amd64", "x86_64"):
        parser.error(f"Run this build on x64 {system}")
    target = ROOT / "dist" / system / NAME
    with TemporaryDirectory() as temp:
        work = Path(temp).resolve()
        folder, launcher = assemble(system, work)
        profile = work / "profile"
        profile.mkdir()
        env = dict(os.environ, HOME=str(profile), USERPROFILE=str(profile),
                   CODEX_HOME=str(profile / ".codex"),
                   APPDATA=str(profile), LOCALAPPDATA=str(profile), XDG_CONFIG_HOME=str(profile),
                   DOTNET_BUNDLE_EXTRACT_BASE_DIR=str(profile / "bundle"))
        subprocess.run([str(folder / launcher), "--check-install"],
                       check=True, timeout=60, cwd=profile, env=env)
        existing = target / THEMES
        if existing.is_symlink() or existing.parent.resolve() != existing.parent:
            raise SystemExit("Refusing to follow a redirected theme collection")
        original = existing.read_bytes() if existing.exists() else None
        install(folder, launcher, target)
        if original is not None and existing.read_bytes() != original:
            raise SystemExit("Installed themes changed during the build")
        for source in folder.rglob("*"):
            if source == folder / THEMES and original is not None:
                continue
            if source.is_file() and not filecmp.cmp(source, target / source.relative_to(folder), shallow=False):
                raise SystemExit(f"Installed file differs from the checked copy: {source.name}")
    print(f"Built and checked {target / launcher}")


if __name__ == "__main__":
    main()
