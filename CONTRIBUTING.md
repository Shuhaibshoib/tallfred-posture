# Contributing

Thank you. The most useful thing you can send doesn't need any code: **tell us how Tallfred does at your desk.** Open a *Desk report* issue with where your camera and screens are, and what Tallfred got right and wrong. Please don't post pictures of yourself.

## Building

You need Windows 11, the [.NET 10 SDK](https://dotnet.microsoft.com/download), and [NSIS](https://nsis.sourceforge.io) for the installer. Visual Studio isn't needed.

```powershell
dotnet test --project test\Tallfred.Tests      # tests
.\build.ps1                      # app and installer
```

Output goes to `%LOCALAPPDATA%\tallfred-build`.

## Trying a change without the camera

- `--data <folder>` uses a separate profile, so your own settings are safe
- `--frames <list.txt>` reads pictures instead of the camera: one `seconds file.png` on each line
- `TALLFRED_TEST` can hold `awake` (ignore keyboard idle time), `light`, `dark` or `three` (pretend there are three screens)

## Where things are

- `src/Tallfred.Core`: posture maths, the working day, the puppet, the 3D figure and guides, storage
- `src/Tallfred`: the resident part (`Host`, `Overlay`, `Watcher`) and the window (`App`, `MainWindow`)
- `test/Tallfred.Tests`: tests for all of `Tallfred.Core`

## What fits

- Keep it light. No new library without a strong reason, and nothing that runs while Tallfred stands still.
- Keep it private. No networking.
- Never word anything as "face the camera", and never judge anyone against an ideal posture. People's desks and bodies differ.
- Posture rules need a test, and changes to a movement should say where the advice comes from.

If you are a physiotherapist or occupational therapist, a review of the movements in `Guides.cs` would be especially welcome.
