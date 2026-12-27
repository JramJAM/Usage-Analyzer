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
