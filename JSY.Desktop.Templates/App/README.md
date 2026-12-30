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
