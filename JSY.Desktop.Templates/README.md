# JSY.Desktop.Templates

A new Windows application made with JSY Desktop. It runs at once and has what every application needs: a window with a list and details, a form, removing with a question, long work with progress, settings, help, two languages, tests, pictures of every screen and a build on GitHub.

```sh
dotnet new install JSY.Desktop.Templates
dotnet new jsy-desktop -n FolderGuard --title "Folder Guard"
```

`-n` is the name in code, without spaces. `--title` is the name that people see. `--accent` is the colour of the application.

| File | What to change |
| --- | --- |
| `FolderGuard/MainWindow.cs` | Your records, commands and work |
| `FolderGuard/Words/App.json` | Every text in both languages |
| `FolderGuard/Help` | One file for each subject and language |
| `FolderGuard/App.ico` | The icon of your application |
| `FolderGuard.Tests/Program.cs` | What has to work, and every screen that is photographed |
| `.github/workflows/windows.yml` | Only the values at its beginning |
