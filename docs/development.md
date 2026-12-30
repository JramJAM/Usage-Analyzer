# Build and test JAM Usage Analyzer

Use an x64 Windows or Linux environment with the .NET 10 SDK and Python 3.10
or later on your PATH. The build script uses only the Python standard library.
The first restore and publish need access to NuGet. Run the commands from the
repository root.

## Run the tests

```sh
dotnet restore tests/UsageAnalyzer.Tests.csproj --locked-mode
dotnet run --project tests/UsageAnalyzer.Tests.csproj -c Release --no-restore
```

The console runner uses a temporary Codex home with synthetic records.
For a native desktop check in a graphical session, append `-- --native`
to the test command. On a Linux test machine without a display, use
`env -u WAYLAND_DISPLAY xvfb-run -a dotnet run --project tests/UsageAnalyzer.Tests.csproj -c Release --no-restore -- --native`
with Xvfb and xauth installed. On a compatible Wayland desktop, unset
`DISPLAY` to check that the Wayland backend works without X11.

For manual screenshots, append `-- --capture build/screens` instead.
Use a new folder, inspect each image for privacy and layout, then copy
only the dark-mode images referenced in the manual into `docs/screenshots/`.
To open the desktop app from source, run
`dotnet run --project src/UsageAnalyzer.csproj` in a graphical session.

## Check appearance and theme files

Both platforms load only `app/JAM Themes.json` beside the launcher. The
project copies `assets/JAM Themes.json` into the development output and the
packaging script puts it at the same relative path in each distribution.
Startup and opening the picker append unseen IDs to an independent collection under
`JAM Usage Analyzer/appearance-v2/` in local application data on Windows
or the XDG configuration directory on Linux. The versioned directory
isolates older catalogs. Only a legacy built-in mode can carry over.
Keep this directory name stable across upgrades.

The private `jamDefaultThemes` array tracks all offered IDs, including
collisions and removed variants. Unmarked existing libraries use
`jamLegacyDefaults` and a fixed set of original ID fingerprints so a later
bundle cannot restore deleted originals. These markers stay out of exports.
A missing or invalid bundle leaves the personal library usable. If the
library itself is invalid, writes are blocked until the user repairs it.

The suite checks a first upgrade, a second launch, removal, custom records,
preview sorting, metadata, conflicts, validation and each export format.
For an interoperability check, open the exported JSON files in Theme Builder.
A combined pair should open light first. Import the split files into a
separate empty collection and check that the pair links again.

## Build a portable copy

On Windows, run the following command in PowerShell.

```powershell
py -3 scripts/build.py windows
```

If Python is installed without the Windows launcher, use
`python scripts/build.py windows`. The output is
`dist/windows/JAM Usage Analyzer/JAM Usage Analyzer.exe`.

On Linux, including an x64 WSL 2 distribution with its own Linux SDK, run
the following command in a graphical session. In a headless environment,
prefix the command with `env -u WAYLAND_DISPLAY xvfb-run -a`.

```sh
python3 scripts/build.py linux
```

The output is `dist/linux/JAM Usage Analyzer/JAM Usage Analyzer`. Use a
filesystem that preserves executable permissions. Run Windows and Linux
builds separately. The shared source tree keeps their intermediate files
in separate folders under `build/`.

Each build checks the source project lock file, publishes a self-contained
launcher with the .NET runtime and native libraries, and runs
`--check-install` on a temporary copy from a separate working directory.
This check does not exercise the graphical desktop. For a manual check,
open the launcher in a desktop session and confirm the main window loads.

Keep the adjacent `app/` folder with the launcher. It contains the manual,
its screenshots, the license and third-party notices. Close the running
copy before rebuilding. The script replaces files it generates and leaves
other files in place, including any old screenshots that have since been
removed from the source. Use a clean checkout for a fresh distribution.

## Run the automation locally

Disable Actions before making the repository private or internal. Keep
Actions disabled if visibility is uncertain. Dependabot alerts use the
dependency graph. Runner-based Dependabot updates cannot use the same
job visibility checks, so the weekly workflow reports updates instead.
To check both platforms, run each command in its own native environment
at the same revision. Use a Windows desktop session and Linux with Xvfb.

```powershell
py -3 scripts/verify.py
```

```sh
env -u WAYLAND_DISPLAY xvfb-run -a python3 scripts/verify.py
```

The script audits direct and transitive NuGet packages during locked
restore, treats build warnings as errors, runs headless and native tests,
and packages a fresh build. It checks the extracted files, executable
permissions, startup and a simulated upgrade with a user file. Find the
development archives in `dist/packages/` and SHA-256 values in the log.
The installed copy in `dist/windows/` or `dist/linux/` stays untouched.

For dependency maintenance, run `dotnet list tests/UsageAnalyzer.Tests.csproj
package --outdated` and repeat for `src/UsageAnalyzer.csproj`. Keep Avalonia
packages aligned. Refresh both lock files with a test project restore using
`--force-evaluate` and review their changes before running the checks again.

## GitHub automation

Every job requires the original repository and explicit public visibility.
Use standard hosted runners, read-only default permissions and full commit
pins for GitHub-owned actions. Desktop checks cover main pushes, pull requests,
manual development builds and weekly audits. Weekly and manual runs report
NuGet and pinned action updates. Development packages expire with the runner.
There are no Actions artifact uploads or dependency caches.

Security checks run CodeQL on C#, Python and Actions workflows on main
pushes, pull requests, manual requests and a weekly schedule. The C# scan
builds the test project and application with the committed lock files.
Pull requests also check newly introduced dependencies for vulnerabilities.
Review alerts under Security. Secret scanning and push protection are
repository settings independent of the workflow files.

Only a newly pushed YYYYMMDD tag at the tip of main starts publication.
Never push a tag for testing. The workflow uploads both verified packages
directly to a new draft, compares downloads, includes checksums in the
notes, publishes and checks downloads again. GitHub asset names use dots
for spaces. A failure before publication can leave a draft. Inspect it
before recovery. Existing releases and same-day replacements require
manual review to protect other assets. A failed post-publication check
requires investigation because the release is already visible.
