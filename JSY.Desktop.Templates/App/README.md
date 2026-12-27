# JSY Desktop Gallery

Say in one sentence what the application does for a person.

## Use it

1. Unpack the ZIP into a folder of your own.
2. Start `JSY Desktop Gallery.exe`. Nothing is installed.

Settings and data are in the folder `Data` beside the program. To move the application, move the whole folder.

## Build it

The .NET SDK named in `global.json` builds it on Windows.

```sh
dotnet run --project JsyApp
dotnet run --project JsyApp.Tests
dotnet run --project JsyApp.Tests -- pictures artifacts/pictures
```

The tests use the keyboard and the pointer. Run them in a virtual machine or on a computer that nobody needs meanwhile.
