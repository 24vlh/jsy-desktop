# Releasing JSY Desktop

Every GitHub release includes seven assets with matching versions.

| Asset | Purpose |
| --- | --- |
| `JSY.Desktop.Wpf.<version>.nupkg` | Controls and resources for .NET WPF applications |
| `JSY.Desktop.Administrator.<version>.nupkg` | The part for work with the rights of an administrator |
| `JSY.Desktop.Testing.<version>.nupkg` | Tests and pictures for those applications |
| `JSY.Desktop.Templates.<version>.nupkg` | A new application with `dotnet new jsy-desktop` |
| `JSY-Desktop-Gallery-<version>-win-x64.zip` | The Gallery for x64 in the folder `jsy-desktop-gallery`: the program, `App` with .NET and the licences, and an empty `Data` |
| `JSY-Desktop-Gallery-<version>-win-arm64.zip` | The same for ARM64 |
| `SHA256SUMS.txt` | SHA-256 digests of the six downloads |

1. Update the version in `Directory.Build.props` and in the README. `release.py` stops when they differ. Use a new version for any replacement of published binaries.
2. Run `python3 -B tests/values.py`. It names every colour and size in the controls that differs from `Values.json`. After a change of that file add `--write`, which puts the new values into the controls. Run `python3 -B tests/guide.py FOLDER` in a copy of the repository. It compiles every example of `Guide.md`. Run `python3 -B tests/outside.py`. It stops when a part of the library reaches outside its window, or begins work whose error nobody would hear, and is not known for it.
3. Run the locked restore, pack and publish commands in the [build instructions](README.md#build) from a clean checkout. Use separate output folders for different versions.
4. Run `python3 -B release.py` from the repository root. This packages both Galleries and writes the checksum list under `artifacts`. Keep the exact package used by consumers that pin its digest.
5. Run the complete test below and verify the package in a consuming application. Extract the ZIP and open the Gallery on Windows. Check the changed controls, keyboard interaction, theme, density and licence display.
6. Create a draft for the reviewed commit. Attach all seven files. Take the text from [CHANGELOG.md](CHANGELOG.md) and mark a release candidate as a pre-release. Run **Release files** under **Actions** with the tag. It downloads the draft, compares all files and starts the Gallery on x64 and on ARM64. Publish only when it passes, because a published release cannot be changed any more. Then download it once more as a visitor and run `sha256sum -c SHA256SUMS.txt`.

## Release candidates

Every build before a release has a number of its own, such as `1.0.0-rc.1.build.7`, also one that is only tried out. Restore first and then set it for the pack commands and for `release.py`:

```sh
export JsyBuild=rc.1.build.7
```

The number stands in the names of the files and in what the packages say about each other. The library itself does not have it. An application names the one build that it takes, with `Version="[1.0.0-rc.1.build.7]"`, and NuGet refuses every other one. The packages name each other in the same way. When a project has packages of two builds, NuGet or the library stops it.

The release is built from the source of the tested build without `JsyBuild`. `python3 -B release.py --like FOLDER`, with the folder of the tested build, stops unless every file in the packages and ZIPs is the tested one.

## The build on GitHub

`.github/workflows/windows.yml` builds x64 and ARM64 at the same time and checks what is inside the ZIPs. It then starts the ARM64 Gallery three times, measures start time and memory, and runs the live and speed tests on ARM64. It doesn't start the x64 Gallery. Test that one on an x64 Windows computer.

In a public repository it runs after every push to `master` and by hand under **Actions**. In a private repository a push starts nothing, because the minutes there count against the account. Start it by hand, once for a finished candidate.

A run that passes keeps the four packages, both ZIPs and their SHA-256 for 30 days. It never publishes, tags or commits.

| File | What it decides |
| --- | --- |
| `.github/workflows/windows.yml` | The steps, the processors and the limits. Its first lines explain how to use it in another application |
| `.github/build.ps1` | How the application is built and which files are kept |
| `.github/check.ps1` | The application's own checks. It names each failed one beside the result of the run |
| `.github/desktop.ps1` | Makes the test computer ready before the live checks: a screen of 1920 by 1080, nothing in front, and no terminal that asks for an update of WSL, because it takes the keyboard from a check. An application made with the template gets the same file |
| `.github/quiet.ps1` | Keeps the setup page of Windows and OneDrive away from the checks of this repository on GitHub's Windows 11. The template doesn't have it |
| `release.py` | What is inside the ZIP: one folder with the program at its top, `App` with everything else that `dotnet publish` wrote and the licences, and an empty `Data`. It stops when anything else lies at the top or `Data` holds something |
| `.github/workflows/complete.yml` | The complete test below on GitHub, before the source reaches `master` |
| `.github/workflows/release.yml`, `.github/start.ps1` | A check of the finished files. It downloads the draft of a release, compares every file with `SHA256SUMS.txt` and starts the Gallery on x64 and on ARM64 |

### The complete test on GitHub

Push the source to a branch such as `test/1.0.0`. `.github/workflows/complete.yml` then makes the finished files and the kit on an empty computer and runs the parts of the complete test side by side, each on a computer of its own. It keeps the files, what each part said and all pictures with the run. Everything on such a branch is public at once.

| Computer | What it shows | What it doesn't show |
| --- | --- | --- |
| `windows-11-arm`, a Windows 11 on ARM64 | All live checks, every screen in every size, look, language and scale, the terminal, and the folder of the Gallery as an account without any rights of an administrator | A helper that Windows starts with the rights of an administrator, because every program has them there. The speed, because others work on the same computer |
| `windows-latest`, a Windows Server on x64 | The live checks, the template and the folder of the Gallery on x64 | A Windows 11 on x64. Test that one yourself |

The build runs in the folder `/tmp/jsy-desktop`. The compiler writes a digest of the path of a source file into some names, so a build in the same folder on another computer has the same files. Compare them with `python3 -B release.py --like FOLDER`, or look at each file inside both packages. A difference is a damaged file or another source.

## The project template

`JSY.Desktop.Templates` holds a complete small application. Its workflow, manifest, icon and SDK version are the ones of this repository, taken when it is packed. After a change make an application from it in an empty folder, build it with the new packages and run its checks.

## The complete test

`tests/kit.py` makes what a test computer needs from the finished files in `artifacts`, and nothing from the source beside it: `python3 -B tests/kit.py artifacts KIT`. Unpack `kit.zip` and `review.zip` into one folder on a computer with Windows x64 that is only there for tests, with the .NET 10 desktop runtime. For a computer with ARM64 add `--arm64`. Then run `complete.ps1` in that folder and leave the mouse alone. It runs every part, also after a failure, and puts what the parts said and all pictures into the folder `out`. With the names of parts, such as `complete.ps1 speed live1`, it runs only these. Each part is meant to end within five minutes, and a part that takes more than four says so: divide it then.

Two parts start a real helper through Windows. For `rights` Windows has to give the rights without a question, because no program can answer it. Set `ConsentPromptBehaviorAdmin` under `HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System` to 0 before it, on the test computer only, and put the old value back afterwards. The part shows that both programs find each other across the border of the rights, that the work can be stopped and that the helper ends. `question` runs only when it is named, with the old value. Windows then asks, and somebody has to answer **No** within a minute.

`terminal` also runs only when it is named. It needs the rights of an administrator, which `portable` must not have. It lets `.github/desktop.ps1` of the template keep `wsl.exe` away as on GitHub, looks whether that works, and puts everything back.

The part `portable` carries the folder of the Gallery along: a first start with a list of every file that was written, another drive with the start with Windows and "Open with" turned on before, a new program and a new `App` beside the same `Data`, a folder without write access, and the program alone as somebody opens it inside the ZIP. Name a folder on a second drive in the environment variable `OTHER_DRIVE`. Run it as an account without any rights of an administrator too: `ordinary.ps1` makes such an account and a second drive, and starts it there.

The part `otherscale` changes the scale of the screen while windows are open. Windows sends the same message when a window goes to a monitor with another scale, so this shows what happens there without a second monitor. Dragging a window between two real monitors is still a check for a person.

To see what changed since an earlier version, compare the pictures of both: `dotnet run --project tests/Compare -c Release -- BEFORE AFTER OUT`. The sections below explain the single parts.

`tests/Review` holds a complete example application, which is a test only, and takes the pictures of the Gallery that a reviewer judges. Both speak English and Romanian. The parts `example1` to `example3` and `shots1` to `shots8` photograph every screen in each look and language with the places of its buttons, three of them also in every colour, and each picture names the parts of the library that are in sight.

## Live checks

Run `dotnet run --project tests/Live -c Release` on an interactive Windows desktop with .NET 10. It checks that controls change in place without losing focus, position or elements, and reads names and announcements through UI Automation. On a test computer add `-- --change-windows-theme`. That run switches Windows between light, dark and contrast, then restores the settings. Some checks move the pointer, so leave the mouse alone meanwhile. Words of a check's name run only the checks that contain one, such as `-- panel`.

In the extracted Gallery, go through all pages with the pointer and then with the keyboard. No unrelated action should gain focus or show a keyboard outline. Tab and Shift+Tab should show one outline on the intended target. In **Lists and panels** check the search, the arrow keys, Enter, the panel and Escape. In **Long tasks** let the task finish, stop and fail. Repeat with dark and contrast themes. Respect the Windows setting to always show focus cues.

## Pictures

Run `dotnet run --project tests/Pictures -c Release -- FOLDER` on the same kind of computer. It photographs every screen of the Gallery in light, dark and contrast, narrow and with large text, in English and Romanian. It fails when words are cut off, when a control has no name for a screen reader or when a language lacks a word. Add `1/3`, `2/3` or `3/3` to share the work between three computers, then the languages, such as `ro`, then the looks, such as `"Light, Dark"`, then the sizes, such as `"Wide, Narrow"`. With `tour` in place of the looks it goes through every screen with Tab and names controls that Tab never reaches, that show no ring or stay out of view. Look at the pictures: a program cannot see whether a screen is good.

## Speed

Run `dotnet run --project tests/Speed -c Release` on a computer that does nothing else. It measures a window, a list with 1,000 rows, 10,000 lines of output and an idle window, and it fails when a limit in `tests/Speed/Program.cs` is broken. The first row is an empty window of WPF, for comparison. When it takes much longer than on other days, the computer is busy, so measure again later. The middle run counts for the limits. The best one shows what the library needs by itself, because load only adds time. Then run it with the path of the Gallery from the ZIP: `dotnet run --project tests/Speed -c Release -- "JSY Desktop Gallery.exe"`. From the second start on its window has to show within 1 second, and its first picture too. Windows reports a window before anything is drawn in it, so the second time comes from the log of the program. The first start is only shown, because it depends on what Windows checks. The program must not use the processor while nobody uses it. Do both on x64 and on ARM64.
