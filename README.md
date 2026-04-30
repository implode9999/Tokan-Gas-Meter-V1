# Tokan Gas Meter V1

A small Windows 11 desktop companion for Codex. It watches local Codex session logs and displays:

- current context token use from the latest Codex `token_count` event
- context limit
- estimated thinking time remaining under the configured reasoning effort
- 5-hour and weekly Codex rate limits remaining
- recent token pace history
- last poll timestamp

The app polls once every 30 seconds while Codex is running. It reads files under `%USERPROFILE%\.codex`.

## Install

For the easiest install, download `dist/Tokan-Gas-Meter-V1.zip` from GitHub, unzip it, then run:

```powershell
.\install-codex-launch.ps1
```

This adds a Windows Startup shortcut and launches the app immediately. Codex does not currently expose a dedicated public per-launch hook, so the package uses Windows Startup and then follows Codex once Codex is running and writing session events.

## Run Without Installing

If you downloaded the release zip:

```powershell
.\bin\TokenWatch.exe
```

If you cloned the source, run `.\build.ps1` first to create `bin\TokenWatch.exe`.

## Uninstall

```powershell
.\uninstall-codex-launch.ps1
```

You can delete the package folder afterward if you no longer want the app.

## Visual Asset

The interface direction was generated with the local `imagegen` skill and saved at:

```text
assets\token-watch-interface.png
```
