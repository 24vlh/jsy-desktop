# JSY Desktop Gallery

Say in one sentence what the application does for a person.

## Use it

1. Unpack the ZIP. It holds one folder, which can lie wherever you may write.
2. Start `JSY Desktop Gallery.exe` in it. Nothing is installed.

| In the folder | What it is |
| --- | --- |
| `JSY Desktop Gallery.exe` | The program |
| `App` | Every other file of the application |
| `Data` | Your settings and what the application keeps for you |

To move the application, move the whole folder. For a new version, close the program, replace it and `App`, and leave `Data` as it is.

## Build it

The .NET SDK named in `global.json` builds it on Windows.

```sh
dotnet run --project JsyApp
dotnet run --project JsyApp.Tests
dotnet run --project JsyApp.Tests -- pictures artifacts/pictures
```

The tests use the keyboard and the pointer. Run them in a virtual machine or on a computer that nobody needs meanwhile.

On the Windows 11 of GitHub, OneDrive and the setup page of Windows open by themselves and take the keyboard. A check that asks where the keyboard is fails then. An application with such checks keeps them away with a script before its tests, such as [quiet.ps1 of JSY Desktop](https://github.com/24vlh/jsy-desktop/blob/master/.github/quiet.ps1). It changes settings of Windows, so let it run only there.
