# Small Apps

One place to get my small Windows apps. Install, open, update or remove each one, and choose which start with Windows.

**[Download SmallApps.exe](https://github.com/masterbatesai/small-apps/releases/latest/download/SmallApps.exe)** (Windows 10 or 11, nothing else to install)

| App | What it does |
|---|---|
| [TaskbarETA](apps/taskbar-eta) | Shows your Wolt, Bolt Food or Yango countdown on the taskbar |
| [Taskbar Volume](apps/taskbar-volume) | Scroll over an app's taskbar button to change just that app's volume |

Windows may say it "protected your PC" because the app isn't signed. Choose **More info**, then **Run anyway**.

## How it works

- The hub reads `catalog.json` from the latest release here, and checks each download's SHA-256 against it before installing.
- Apps go in `%LOCALAPPDATA%\SmallApps\apps`. No administrator rights needed.
- If `catalog.json` and the app zips sit next to `SmallApps.exe`, it can install from them without the internet.

## Add an app

1. Put its source in `apps/<id>/`.
2. Add an entry to `catalog/catalog.source.json`. `runValue` is the name the app uses for its own "Start with Windows" entry, so both switches agree.
3. Optional: add a 708 x 348 picture at `catalog/previews/<id>.png`.
4. Add a build step to `.github/workflows/release.yml` that puts the finished files in `built/<id>/`.
5. Commit, then push a new tag such as `v1.1.0`.

People who already have the hub see the new app the next time they open it. They don't need a new SmallApps.exe.

## Update an app

Raise its `version` in `catalog/catalog.source.json`, commit, and push a new tag. The tag is only the release number; each app keeps its own version. To update the hub itself, change the version in `hub/Core.cs`, `hub/Program.cs` and `catalog.source.json`.

## Licence

MIT. Taskbar Volume is based on [TaskbarVolumeControl](https://github.com/srmrkN/TaskbarVolumeControl) by srmrkN; see its [notice](apps/taskbar-volume/NOTICE.txt).
