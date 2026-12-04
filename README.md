# In of Bounds

*Remember not to go out of bounds!*

A Dalamud plugin for FFXIV (XIVLauncher) with an 8-bit Christmas look.

## Install

1. In game, type `/xlsettings` → **Experimental**.
2. Under **Custom Plugin Repositories**, add this link, tick **Enabled**, and click **Save**:

   ```
   https://raw.githubusercontent.com/upvoter22/InOfBounds/main/repo.json
   ```

3. Type `/xlplugins`, search for **In of Bounds**, and click **Install**.

Updates show up in the plugin installer like any other plugin.

## Commands

| Command | What it does |
| --- | --- |
| `/iob` | Open the window |
| `/noclip` | Walk through walls and barriers |
| `/ghost` | Freeze your character for other players |
| `/swim` | Swim through the air like a fish |
| `/spot save [name]` | Save where you are standing |
| `/spot [number]` | Go back to a saved spot |
| `/nudge <up/down/forward/back/left/right> [distance]` | Shift a set distance (defaults to the window value) |
| `/citymount` | Ride and fly a mount in cities (only you see it) |
| `/dismount` | Dismount anywhere |

Click to teleport is turned on in the window (Teleport page).

## Building

Requires the .NET 10 SDK and a Dalamud dev environment.

```
dotnet build -c Release
```

The packaged plugin is `bin/Release/InOfBounds/latest.zip`.

## Disclaimer

Third-party tools are against the FFXIV Terms of Service. Use at your own risk, and use wisely.
