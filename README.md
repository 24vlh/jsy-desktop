# JSY Desktop

JSY Desktop provides Windows Presentation Foundation controls for .NET 10, with one look for light, dark and contrast. Controls change in place, so an application can show live state without building its page again. Lists open at once with thousands of records.

It speaks English and Romanian, works with the keyboard and a screen reader, and runs on x64 and ARM64.

> **This is 1.0.0-rc.2, a release candidate.** Everything planned for 1.0.0 is in it. Its files carry the number of the build that was tested, `1.0.0-rc.2.build.16`. What changed and what nobody has tried yet stands in the [changelog](CHANGELOG.md).

<picture>
  <source media="(prefers-color-scheme: dark)" srcset=".github/pictures/gallery-dark.png">
  <img src=".github/pictures/gallery-light.png" width="860" alt="The Gallery of JSY Desktop with a list of folders, the state of each backup and a button beside those that need one">
</picture>

## Open the gallery

Get `JSY-Desktop-Gallery-1.0.0-rc.2.build.16-win-x64.zip` from [GitHub Releases](https://github.com/24vlh/jsy-desktop/releases) or [build it](#build). Compare the download with `SHA256SUMS.txt`, extract the ZIP and open **JSY Desktop Gallery.exe** in the folder `jsy-desktop-gallery` as a normal user. On a computer with an ARM processor use the file that ends with `win-arm64.zip`. The program is unsigned. Every other file lies in `App` beside it, so keep the two together. Nothing is installed or unpacked elsewhere. At the first start Windows checks these files, which can take some seconds. A small window with the name of the program says that it is starting.

Each page shows one group of parts with sample data: lists with a side panel, details, plans, answers and guides, facts and logs, forms, choices, devices, and tasks with steps, output and one button that stops them. **Controls**, **Feedback**, **Icons** and **Typography** show every state and all 218 symbols. **Settings** changes appearance, app colour, text size, spacing and language. Your choice and a log are kept in the folder `Data` beside the program. You can move the whole folder to another drive. For a new version replace the program and `App`, and leave `Data` as it is.

## Get the packages

Download the four packages from [GitHub Releases](https://github.com/24vlh/jsy-desktop/releases) into one folder, compare them with `SHA256SUMS.txt` and name the folder as a source for NuGet:

```sh
dotnet nuget add source C:\Packages\JSY --name jsy
```

| Package | What it is for |
| --- | --- |
| `JSY.Desktop.Templates.1.0.0-rc.2.build.16.nupkg` | Makes a complete new application |
| `JSY.Desktop.Wpf.1.0.0-rc.2.build.16.nupkg` | The library |
| `JSY.Desktop.Administrator.1.0.0-rc.2.build.16.nupkg` | Work with the rights of an administrator, for an application and for its helper program. The library brings it along |
| `JSY.Desktop.Testing.1.0.0-rc.2.build.16.nupkg` | Tests and pictures for an application that uses it |

## Start a new application

The template makes a small application with a list, a form, long work, settings, help in two languages, tests, pictures of every screen and a build on GitHub.

```sh
dotnet new install JSY.Desktop.Templates@1.0.0-rc.2.build.16
dotnet new jsy-desktop -n FolderGuard --title "Folder Guard"
dotnet run --project FolderGuard/FolderGuard
```

## Use it in an application that exists

Reference JSY.Desktop.Wpf from a WPF project for net10.0-windows, with `Version="[1.0.0-rc.2.build.16]"`. The brackets mean exactly this version. Take all packages in the same one. The shortest and fastest start is `AppStart.Run` without an App.xaml, as in [Guide.md](Guide.md). An application that keeps its App.xaml loads the shared resources there.

```xml
<Application.Resources>
  <ResourceDictionary Source="/JSY.Desktop.Wpf;component/Controls.xaml"/>
</Application.Resources>
```

On your Window, use `Style="{StaticResource JsyWindow}"`. Add `xmlns:j="clr-namespace:Jsy.Desktop;assembly=JSY.Desktop.Wpf"` to the root element. This example uses a standard Button and a JSY status message.

```xml
<j:Stack Margin="24">
  <TextBlock Style="{StaticResource TitleText}" Text="Backups"/>
  <j:Notice Outcome="Warning" Message="One archive could not be read."/>
  <Button Style="{StaticResource Primary}" Content="Review backup"/>
</j:Stack>
```

## Read more

| Page | What is in it |
| --- | --- |
| [Guide.md](Guide.md) | What each part is for, with examples: windows, lists, panels, forms, running work, help, logs, the look |
| [Names.md](Names.md) | Every part and its members on one page |
| [JSY.Desktop.Testing](JSY.Desktop.Testing/README.md) | How to test an application and photograph its screens |
| [JSY.Desktop.Administrator](JSY.Desktop.Administrator/README.md) | How a helper program does work with the rights of an administrator |
| [CHANGELOG.md](CHANGELOG.md) | What each version brought, how it was tested and what is not tried |
| [RELEASING.md](RELEASING.md) | The checks and steps of a release |

## Build

Open JSY.Desktop.slnx with the .NET desktop development workload or use the .NET SDK. `global.json` names the exact version.

```sh
dotnet restore JSY.Desktop.slnx --locked-mode
dotnet pack JSY.Desktop.Administrator -c Release --no-restore -o artifacts
dotnet pack JSY.Desktop.Wpf -c Release --no-restore -o artifacts
dotnet pack JSY.Desktop.Testing -c Release --no-restore -o artifacts
dotnet pack JSY.Desktop.Templates -c Release --no-restore -o artifacts
dotnet publish JSY.Desktop.Gallery -c Release --no-restore -r win-x64 -o artifacts/win-x64
dotnet publish JSY.Desktop.Gallery -c Release --no-restore -r win-arm64 -o artifacts/win-arm64
```

The library package runs on x64 and ARM64. The Gallery is a program, so each processor needs its own build.

## Questions and faults

Open an [issue](https://github.com/24vlh/jsy-desktop/issues). Report a weakness that somebody could abuse [privately](SECURITY.md) instead.

## Licence

JSY Desktop has the [MIT licence](LICENSE). The IBM Plex Sans fonts come under the [SIL Open Font License](JSY.Desktop.Wpf/Fonts/OFL.txt). Keep both notices when you pass the files on.
