"""Run the native test suite and verify a fresh portable archive."""
import argparse
from datetime import date
import filecmp
import hashlib
import json
import os
import platform
import re
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory
from pathlib import Path
from uuid import uuid4

from build import NAME, ROOT, assemble, install


def run(*args):
    subprocess.run(args, cwd=ROOT, check=True)


def check_external_catalog(path, command, profile, env):
    original = path.read_bytes()
    collection = json.loads(original)
    themes = collection["themes"]
    if themes:
        extra = dict(themes[0], id=str(uuid4()), name="Package test")
        extra.pop("pairedThemeId", None)
        extra.pop("sourceOrder", None)
        themes.append(extra)
    try:
        path.write_text(json.dumps(collection, ensure_ascii=False), encoding="utf-8")
        subprocess.run(command, cwd=profile, env=env, timeout=60, check=True)
        path.write_bytes(b'{"themes":[]}')
        subprocess.run(command, cwd=profile, env=env, timeout=60, check=True)
        for state in ("malformed", "missing"):
            if state == "malformed":
                path.write_bytes(b'{"themes":[')
            else:
                path.unlink()
            if subprocess.run(command, cwd=profile, env=env, timeout=60).returncode != 1:
                raise SystemExit(f"Unexpected installation check result for {state} catalog")
    finally:
        path.write_bytes(original)


def check_package(work, system, version):
    folder, launcher = assemble(system, work)
    windows = system == "windows"
    stem = f"{NAME}-{'Windows' if windows else 'Linux'}-{version}"
    archive = Path(shutil.make_archive(str(work / stem), "zip" if windows else "gztar",
                                       root_dir=work, base_dir=NAME))
    extracted = work / "unpacked"
    # Only unpack the archive just created from assemble's allowlist.
    shutil.unpack_archive(archive, extracted)
    copy = extracted / NAME
    themes = Path("app/assets/JAM Themes.json")
    if (copy / themes).read_bytes() != (ROOT / "assets" / themes.name).read_bytes():
        raise SystemExit("Packaged themes differ from the source collection")
    expected = {p.relative_to(folder) for p in folder.rglob("*") if p.is_file()}
    actual = {p.relative_to(copy) for p in extracted.rglob("*") if p.is_file()}
    if list(copy.rglob(themes.name)) != [copy / themes]:
        raise SystemExit("The package must have only one default collection")
    if actual != expected or not windows and not os.access(copy / launcher, os.X_OK):
        raise SystemExit("Archive layout or executable permissions changed")
    profile = work / "profile"
    profile.mkdir()
    env = dict(os.environ, HOME=str(profile), USERPROFILE=str(profile),
               CODEX_HOME=str(profile / ".codex"), APPDATA=str(profile),
               LOCALAPPDATA=str(profile), XDG_CONFIG_HOME=str(profile),
               DOTNET_BUNDLE_EXTRACT_BASE_DIR=str(profile / "bundle"))
    for target in (copy, work / "upgrade" / NAME):
        if target != copy:
            target.mkdir(parents=True)
            (target / launcher).write_bytes(b"old")
            (target / themes).parent.mkdir(parents=True)
            sentinels = (target / "preserve.txt", target / "app" / "personal.json", target / "app" / themes.name)
            for sentinel in sentinels:
                sentinel.write_bytes(b"keep")
            install(copy, launcher, target)
            if any(sentinel.read_bytes() != b"keep" for sentinel in sentinels):
                raise SystemExit("Upgrade changed user files")
        for relative in expected:
            if not filecmp.cmp(folder / relative, target / relative, shallow=False):
                raise SystemExit(f"File mismatch: {relative}")
        command = [str(target / launcher), "--check-install"]
        if target == copy:
            check_external_catalog(target / themes, command, profile, env)
        subprocess.run(command, env=env, cwd=profile, timeout=60, check=True)
        if target != copy:
            custom = b'{"themes":[],"note":"keep"}'
            (target / themes).write_bytes(custom)
            install(copy, launcher, target)
            if (target / themes).read_bytes() != custom:
                raise SystemExit("Local rebuild overwrote customized defaults")
    output = ROOT / "dist/packages" / archive.name
    output.parent.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(dir=output.parent) as stage:
        staged = Path(stage) / archive.name
        shutil.copyfile(archive, staged)
        staged.replace(output)
    digest = hashlib.sha256()
    with output.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    print(f"{digest.hexdigest()}  {output.name}")
    if os.getenv("GITHUB_OUTPUT"):
        with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as stream:
            print(f"package={output.relative_to(ROOT).as_posix()}", file=stream)
            print(f"sha256={digest.hexdigest()}", file=stream)


def validate_tag(tag):
    if not re.fullmatch("[0-9]{8}", tag):
        raise ValueError("Expected YYYYMMDD")
    date(int(tag[:4]), int(tag[4:6]), int(tag[6:]))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--tag")
    args = parser.parse_args()
    if args.tag is not None:
        validate_tag(args.tag)
    system = {"win32": "windows", "linux": "linux"}.get(sys.platform)
    if not system or platform.machine().lower() not in ("amd64", "x86_64"):
        parser.error("Use x64 Windows or Linux")
    tests = "tests/UsageAnalyzer.Tests.csproj"
    run("dotnet", "restore", tests, "--locked-mode", "-p:NuGetAudit=true",
        "-p:NuGetAuditMode=all", "-warnaserror")
    run("dotnet", "build", tests, "-c", "Release", "--no-restore", "-warnaserror",
        "-p:EnableNETAnalyzers=true", "-p:AnalysisLevel=latest")
    command = ("dotnet", "run", "--project", tests, "-c", "Release", "--no-build")
    run(*command)
    run(*command, "--", "--native")
    with TemporaryDirectory() as temp:
        check_package(Path(temp).resolve(), system, args.tag or "dev")


if __name__ == "__main__":
    main()
