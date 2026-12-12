# MeddlingIdiot.Hourglass

An hourglass on the desktop that is also a pomodoro timer. Twenty-five minutes of sand by default.

The sand *is* the timer — there is no separate countdown — so it behaves like the real thing:
turn it over part-way and you get back exactly the time that had run.

| Do this | And it |
| --- | --- |
| Click | starts, or pauses |
| Double-click | turns over |
| Click when it has run out | turns over and starts again |
| Drag | moves — the glass swings and the sand sloshes |
| Let go while moving | is thrown, and bounces off the edges of the screen |
| Shake | puts all the sand back, and stops |
| Mouse wheel | a minute longer or shorter (Shift: five) |

Everything else — how long, how big, how solid, the time underneath, the chime, starting with
Windows — is on the tray icon. Colors are in `%AppData%\MeddlingIdiot.Hourglass\hourglass.json`.

## Layout

- `Hourglass/GlassScene.cs` — the hourglass: sand, time, swing, slosh, shake. No Avalonia, so it is tested.
- `Hourglass/GlassShape.cs` — the outline of the glass, and the scatter of points the sand is levelled with.
- `Hourglass/GlassCanvas.cs` — draws it.
- `Hourglass/GlassWindow.cs` — the hand on it: click, drag, throw, wheel, and the window region.
- `Hourglass/GlassTray.cs`, `GlassConfig.cs`, `WindowsStartup.cs`, `GlassNative.cs` — the furniture.

## Build

    dotnet test Hourglass.slnx
    dotnet run --project Hourglass

The release build is Fallout's, in `build/Build.cs`. GitHub Actions runs it on every push to `main`,
`feature/**` and `bugfix/**`: it tests, then packs and uploads a Velopack installer. From `main` that
is the stable one, and the version is tagged and released on GitHub too. Other branches make
prereleases.
