# YarnCat

A free desktop pet for Windows 10/11. Your cursor becomes a toy, and up to four little animals chase it around your screen, including inside the games you choose.

YarnCat is an overlay only. It draws on top of your screen and never reads, modifies or injects into any game.

![Four pets chasing a ball of yarn](docs/demo.gif)

## Download

Get `YarnCat.exe` from the [Releases](../../releases) page and run it. There is nothing to install: it is one small exe that uses the .NET Framework already built into Windows 10 and 11.

Windows SmartScreen may warn about an unrecognized app, because the exe is not code signed. Choose **More info > Run anyway** if you trust it, or build it yourself from this source (see below).

## What it does

- **Pets:** cats, foxes, dogs and bunnies, with several coats each, plus hats and other accessories. A **Random look** button rolls a new one.
- **Toys:** your cursor turns into a ball of yarn (five colors), a fish, a carrot or a laser dot, and the pets chase it.
- **They react to you:** their eyes follow the toy, they pounce on it, bat at it when you wiggle it, and nap when you stop. Rest the cursor on a pet to pet it, or click it for a happy hop.
- **Two behaviours:** follow the toy everywhere, or free roam, where they wander along the bottom of the screen and only pounce when the toy comes close.
- **In games:** in the apps you list, the toy is drawn over the game's own cursor. World of Warcraft, Final Fantasy XIV and Path of Exile 1 & 2 are listed by default, and you can add any running app.

![All the pets and coats](docs/pets.png)

![Accessories and toys](docs/extras.png)

*Images are rendered from the app's own drawing and behaviour code on a plain background.*

## Using it

- **Settings:** double-click the yarn ball in the system tray.
- **Show / hide the pets:** `Ctrl+Alt+Y`, or right-click the tray icon.
- **Quit:** right-click the tray icon and choose Exit. Your normal cursor comes back.

## Games and anti-cheat

YarnCat works in windowed and borderless modes. Exclusive fullscreen is not supported.

Because it is only an overlay window, it does not touch game memory or files. Even so, every game has its own rules about overlays, and YarnCat has no relationship with any game's publisher or anti-cheat vendor. Check a game's terms before using it there; you use it at your own risk.

In a game, YarnCat learns which cursor is the normal pointer during the first minute or so and covers only that one, so special cursors (attack, loot, resize) still show. The laser dot is too small to hide a game's cursor.

## Known limits

- Not tested on setups where monitors use different display scaling.
- If YarnCat is force-closed, the toy cursor can stay until you sign out or re-apply your pointer scheme in Windows mouse settings.

## Uninstall

Turn off "Start YarnCat with Windows" in Settings > General if you enabled it, exit YarnCat, then delete `YarnCat.exe`. Settings are stored in `%AppData%\YarnCat`; delete that folder too if you want no trace left.

## Build from source

Double-click `build.bat`. It compiles everything in `src\` with the C# compiler that ships with Windows and produces `YarnCat.exe`. No SDK is needed. Errors go to `build.log`.

`YarnCat.csproj` is optional, for opening the project in an IDE. Keep the code C# 5 compatible so `build.bat` keeps working.

| File | What it holds |
| --- | --- |
| `src/Program.cs` | Entry point, version info |
| `src/CatForm.cs` | App host (frame timer, tray, toy cursor, in-game overlay) and the `Pet` class (one window + behaviour per pet) |
| `src/CatRenderer.cs` | Pet artwork: one rig drawn as cat, fox, dog or bunny |
| `src/YarnArt.cs` | Toy artwork and the app icon |
| `src/SettingsForm.cs` | Settings window and the "add running app" picker |
| `src/Config.cs` | Settings file and per-app profiles |
| `src/Palette.cs` | Pet looks (animal, colors, pattern) and the accessory list |
| `src/Native.cs` | Win32 imports |

## License

MIT. See [LICENSE](LICENSE).
