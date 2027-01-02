# Guide to JSY Desktop

What each part is for and how to use it, with examples that you can copy. The [README](README.md) says how to get the library and start an application. [Names.md](Names.md) lists every part with its members on one page. The Gallery shows all of them in use.

## An application in one file

`AppStart` starts an application, and `AppShell` is its window. Both do what every application needs, so an application writes only its records, its commands and its work. For a project of your own, create a WPF project for net10.0-windows without an App.xaml, set `OutputType` to `WinExe`, add the package and this file. Leave `InvariantGlobalization` off, because WPF loads no fonts with it. For a fast start, publish with `PublishSingleFile` and `PublishReadyToRun`, and with `TieredPGO` and `EventSourceSupport` off. A start that takes longer than two seconds shows a small window with the icon and the name. The template has all of that.

`<JsyPortable>true</JsyPortable>` publishes a folder that a person can carry along and use without installing anything:

| In the folder | What it is |
| --- | --- |
| The program | The only file at the top |
| `App` | Every other file: .NET in `App/runtime`, native parts, documents, scripts and helpers |
| `Data` | Empty. Settings, the log and all that the application keeps go there from the first start on |

An update replaces the program and `App` and leaves `Data` alone. Write `<SelfContained>false</SelfContained>` and `<PublishSingleFile>true</PublishSingleFile>` beside it. Without the first line the SDK puts .NET into the program as well, and Windows searches one large unsigned file for half a minute before its first start. It knows the files in `App/runtime` as those of Microsoft. Files with `CopyToPublishDirectory` go into `App` by themselves. The application finds them in `AppData.AppFolder`, which is also right in a build that nobody published. Publishing stops when something else lies at the top. What you copy afterwards, such as a licence or a helper that is a program of its own, belongs in `App` too. An archive has to name the empty `Data` as well. `<JsyDotNetFolder>runtime</JsyDotNetFolder>` alone still puts only .NET into a folder beside the program and leaves the rest where it is.

```csharp
using Jsy.Desktop;

public static class Program
{
    [STAThread]
    private static int Main(string[] arguments) => AppStart.Run(new AppOptions("Folders") { Accent = Accent.Blue }, arguments, app => new FoldersWindow(app));
}

public sealed record Folder(string Id, string Name, string Place, long Bytes);

public sealed class FoldersWindow : AppShell
{
    private readonly List<Folder> folders = [new("1", "Letters", @"D:\Letters", 42_000_000), new("2", "Photos", @"D:\Photos", 9_100_000_000)];
    private readonly RecordList<Folder> list = new("Folders", folder => folder.Id, folder => folder.Name) { CanTick = true };
    private readonly SearchField search = new("Search folders");
    private readonly Fact place = new("Place") { CanCopy = true }, size = new("Size");
    private readonly SidePanel details;
    private Folder? shown;

    public FoldersWindow(AppStarted app) : base("Folders")
    {
        list.AddColumn("Folder", _ => new RecordTitle("folder"), (cell, folder) => (cell.Title, cell.Detail) = (folder.Name, folder.Place)).SortBy(folder => folder.Name).Width = 2;
        list.AddNumber("Size", folder => Lang.Size(folder.Bytes)).SortBy(folder => folder.Bytes);
        list.AddColumn("Backup", _ => new RowState(), (cell, folder) =>
        {
            (cell.State, cell.Label) = Jobs.Find(folder.Id)?.State == JobState.Done ? (State.Active, "Saved") : (State.Inactive, "Not saved");
            cell.Follow(Jobs.Find(folder.Id), "Saving");
        });
        list.AddMenu(folder => "More for " + folder.Name, folder =>
        [
            new("Save now", () => Save(folder), "backup", "Ctrl+S"),
            null,
            new("Remove…", () => Remove(folder), "delete", "Delete") { IsDanger = true }
        ]);

        var add = new Command("Add a folder", () => { }, "newFolder", "Ctrl+N");
        details = new SidePanel { Body = new Stack(place, size) };
        details.SetCommands(new Command("Save now", () => Save(shown!)));
        list.Chosen += folder => { if (Show(details)) Fill(folder); };
        list.Activated += folder => { if (Open(details)) Fill(folder); };
        list.Empty = new EmptyPage("search", "No folder has this name");
        search.TextChanged += (_, _) => Refresh();

        var page = AddPage("Folders", () => new ListPage(list) { Tools = new Ends(search, add.Button(Look.Main)) });
        page.Commands.Add(add);
        page.Refresh = new Command("Refresh", Refresh);
        AddPage("History", () => new EmptyPage("runHistory", "Nothing yet", "Every backup will be listed here."));
        SetCommands(() => new SidePanel { Title = "Settings", Body = new SettingsPage(app).AddAppearance().Add("Folders", SettingsPage.Kept(app), SettingsPage.About(app)) });
        Jobs.StateChanged += Refresh;
        Refresh();
    }

    private void Refresh() => list.SetItems(folders, folder => folder.Name.Contains(search.Text, StringComparison.CurrentCultureIgnoreCase));

    private void Fill(Folder folder) => (shown, details.Title, place.Value, size.Value) = (folder, folder.Name, folder.Place, Lang.Size(folder.Bytes));

    private void Save(Folder folder) => Jobs.Start(new Job("Save " + folder.Name, async (job, stop) =>
    {
        for (int part = 0; part <= 100; part++)
        {
            job.Report(folder.Bytes * part / 100d, folder.Bytes); // Your own work goes here.
            await Task.Delay(100, stop);
        }
    }) { Records = [folder.Id], StopWords = "Stop saving" });

    private async Task Remove(Folder folder)
    {
        var question = new ConfirmPanel($"Remove {folder.Name}?", "Remove the folder", "It leaves the list for good.").Stays($"The folder {folder.Place}");
        if (!await Ask(question)) return;
        folders.RemoveAll(other => other.Id == folder.Id);
        Refresh();
        Tell(Outcome.Verified, folder.Name + " was removed.");
    }
}
```

### Which part for which task

| The person wants to | Use |
| --- | --- |
| Move between parts of the application | `AppShell.AddPage`. A page is made when it opens. One page alone shows no tabs, and tabs without room are in a menu. Each page keeps its open panel and everything typed in it |
| See many records and act on them | `RecordList` in a `ListPage`, its commands in `AddMenu`, joint actions in `Selection` |
| See or change one record | A `SidePanel`: `Show` for a chosen row, `Open` for a form |
| Do the next thing that a record needs | `RecordList.AddStep`: one button in the row that changes with the record |
| Do the same small thing with many records | `RecordList.AddActions`: symbols at the same place in every row, one press each |
| Answer the same question for each of many records | `RecordList.AddChoice`: a drop-down in every row, with one answer for all as a command above the list |
| Do the usual thing, or another way of it | A `SplitButton`: one press on the words does it, the arrow has the others |
| Begin in one of a few ways of the same rank | `ActionCards`: one press on a card begins, without a choice before it |
| See what is true now, while it changes outside | A `Refresher`. It looks again after an event, a time, a new device or when the person comes back |
| See only what matters after an earlier choice | `Shown`: every part says when it shows |
| Go on in Explorer, the browser, the mail program, a terminal or the Windows settings | `Outside`. It says in the window when that did not work |
| Do one thing before anything else, such as unlocking | `AppShell.Front` with a `TaskPage` |
| Do something | A `Command`. It gives buttons, menu items and the shortcut, says why it is off, and brings an error to the place where the person is |
| Wait for something longer than two seconds | A `Job` in `AppShell.Jobs`. `RowState.Follow` shows it in a row and `JobView` in a panel. The taskbar and the question at closing time follow by themselves |
| Undo | Do it at once and use `Tell` with an Undo command |
| Decide about something that cannot be undone | `AppShell.Ask` with a `ConfirmPanel`: what goes, what stays, the last backup, one button with a verb. `CancelText` names the other one where "Cancel" could be misread, for example "Keep writing". It takes no password, because that would be wiped with the answer. Ask for one with a `Form` in a `SidePanel` |
| Know how it ended | `AppShell.Tell` in the page or `SidePanel.Notices` in the panel. A failure stays, says what to do and has the exact message under Show details |
| Begin with nothing | An `EmptyPage` that says why and offers the first step |

### What the window does by itself

- **Title bar.** The header is in it: the name, what is open, and your buttons from `SetCommands`. Settings and Help stand at its end with the same words, symbols and keys in every application. `SetCommands(() => settingsPanel, unlock)` puts your own before them. The function is asked at each opening, so the panel shows what counts then. Something that was opened from the settings and still stands above them on another page is asked first, so nothing typed there is lost. While `Front` covers the pages, both are gone. The window moves, snaps and maximises like every Windows 11 window.
- **Look.** It follows Windows between light, dark and contrast, and the text size of Windows up to 225 %. `AppStarted.Look`, `Accent`, `Compact`, `TextSize` and `LanguageCode` hold the choice of the person: setting one applies and saves it.
- **Place.** It opens where it was, or in the middle when that screen is gone. On a screen that is smaller than its usual size, it takes the room beside the taskbar. `SettingsPage.Place(app)` is the switch for somebody who wants it at the usual place on every start, and `AppOptions.RemembersPlace` says how the application begins. Turned off, what was kept about the window is removed at once. The width of the side panel stays.
- **Keys.** Ctrl+K or Ctrl+F leads to the search of the page, F5 runs `AppPage.Refresh`, F6 goes through header, page and panel, F1 opens the help at the subject of the open panel or page, Ctrl+Shift+P finds a command, Ctrl+1 to Ctrl+9 open a page, Page up and Page down move what does not fit, also where there are only words, Escape leaves a panel, and Enter in a field presses the last button of a panel unless it is red.
- **Beside the clock.** An application that goes on working without its window sets `Sign = new TraySign(…)`. Closing then only hides the window, and `Quit` ends the application. Set it where the window is made: a program that Windows started with the argument `AppStart.Quietly` then shows only the sign, until the person presses it or starts the program by hand. `new Question("Git wants to use the key GitHub", "", "Deny", "Allow once").Ask()` shows a small window in front of everything, one after the other, and gives the safe answer when the time is over. The program that the person works in keeps the keyboard, the question flashes in the taskbar, and what they type or click before a short pause answers nothing. With `Secret` and `Check` an answer needs a password.
- **Start with Windows.** `SettingsPage.StartsWithWindows(app, "It waits beside the clock, so your keys are there from the start.")` is the switch for it, off at first. What counts is what stands in Windows, so keep no copy of it in your settings, and never put the entry back by yourself: who took it out in the Task Manager meant it. After the folder was moved, the application corrects the entry at its next start and leaves that No alone. While it leads to another copy or to a drive that is missing, the line says so.
- **Locked keys.** `Header.Keys = new KeyButton(keys, unlock)` shows a padlock with "Locked" or "Keys open until 18:30", while every page stays readable. For an application that shows nothing while it is locked, call `ClosePanels()` and set `Front`. It closes the panels of every page, also of those that don't show, and empties their password fields.
- **Files.** `TakeFiles` accepts files that are dropped anywhere. `TakeContent` does the same with a name and the content, so it takes attachments from a mail program, files from a browser and files out of a ZIP folder too. They have no path and stay in memory. A second start of the program hands its files to the first one in `AppStarted.Opened`.
- **Work.** The taskbar shows progress, flashes when long work ends behind other windows, and the PC stays awake. Closing the window asks once: keep it open, close it when the work is done, or stop the work and close. The last button uses the `StopWords` of the job, for example "Stop copying and close".
- **Data.** Settings and a log are in the folder `Data` beside the program. A damaged file gives the usual settings and a notice. `start.cache` there holds the names of the parts of the program that the first window needed, so the next start gets them ready on a second processor core. It holds nothing of the person, can be deleted at any time and belongs in no backup. Begin work on a thread of its own when the window is made or later, never in `Main` before `AppStart.Run`: WPF first makes its lists of the parts of the program, and a part that another thread loads in that moment can end the program.
- **Languages.** The parts speak English and Romanian, and only the languages in which your application has words of its own. Add your own words as embedded files whose names begin with `Words/`, with `AppOptions.Words` or with `Lang.Add`, and ask for them with `Lang.Say` and `Lang.Count`, which knows the plural forms. In XAML that is `Text="{jsy:Say 'Save now'}"`. Take the words where the window is made and not in a static field: after a change of language the window is made again. The English words themselves can be the key, as in the Gallery. `Lang.Size`, `Date`, `When`, `Duration` and `FromNow` write the rest. In a test, set `AppOptions.From` to the assembly of the application, because the program that runs is the test. `Lang.Differences()` and `Lang.Unknown` then find missing words. A word of yours with the name of one in the library takes its place everywhere, and `Lang.Replaced` names those, so a test finds the ones that you didn't mean. `Lang.Size` and `Lang.Percent` join the number and its unit, and `Date` and `When` the day and its month, with a space that never parts them at the end of a line.

## Lists and side panels

Five parts work together, as in [the example above](#an-application-in-one-file). `RecordList` shows the records, `SelectionBar` says how many are ticked and what can be done with them, `ListPage` puts both on the page, and `SidePanel` holds the details or a form. `AppShell` puts the panel beside the page. In a window of your own `PanelLayout` does that. Open Gallery → **Lists and panels** to see them together, also with 1,000 records.

### The list

- **Give it all records and say which ones show**, with `SetItems(folders, folder => fits)`, also after a search, a filter or another order. `SetItems(folders)` shows all that it gets. Use C# records. The list compares them and changes only the rows that differ. The chosen row, the ticks, the keyboard and the scroll position stay. `Update(record)` changes one record.
- **Columns** are added before the first records. `AddText` shows a text, `AddNumber` an amount such as a size. Amounts end at the right edge with the name of the column above, so they can be compared at a glance. `AddColumn` makes a cell of your own. The list places it: margins of a cell are left out, and a `Button` keeps its own width. Give it an `update` when the cell has a button, a menu or progress, so that it stays while its record changes. `AddMenu` adds a "⋯" button whose menu is made when it opens.
- **Widths** are shares through `Width`. `FitTo` makes a column as wide as its longest text, for example `FitTo("1,024.5 GB")`, or as an element that you give it. A column with `HideBelow` is left out while the list is narrower than that. When only the first column is left, its name goes away too.
- **The next step of a row** comes from `AddStep`. Say for each record what the person most likely wants to do now, or null when there is nothing. Null is right for a list that only shows what is due. Where every row offers something at any time, such as "Back up", give the rows in order the same step with `Look = Look.Quiet`, otherwise a person finds no way to do it. Name all words that can stand there, because they give the column its width. The button shows the work while it runs and does not choose the row. In a narrow list the step moves into the menu of the row, so give such a list an `AddMenu`. `list.Step(record)` is the same command for Enter, a double click or the panel.
- **Symbols in the row** come from `AddActions`, for two or three things that people do again and again and whose symbols they know, such as "Open the folder". Each has the same place in every row, so the eye finds it in the next one too. The press does not choose the row. `Off` says why it is not possible for a record, and `Shows` leaves the place empty. Below `HideBelow` they are in the menu of the row, with words, so this list needs an `AddMenu` too.
- **An answer for every record** comes from `AddChoice`, for example what to do with each file whose name is already there. `get` says which answer a record has and `set` takes the new one. Name every answer in words of two or three, because the longest gives the column its width. The drop-down says whose answer it is, neither chooses nor ticks its row, and the wheel scrolls the list and changes nothing. When `set` leaves the old answer, for example because it is not possible, the row goes back to it. Begin with the answer by which nothing is lost. For many records put one answer for all above the list and call `Update` for each. Give it `StackBelow` in a panel, because an answer must not go away without room, and the panel `FillsHeight` with a `ListPage`, so many files show at once.
- **A value that must stay readable in a narrow window** gets `StackBelow` in place of `HideBelow`. Below that width it moves out of its column into a line of its own in the row, with the name of the column before it. The row gets higher, so use it for one or two values that decide something, such as the end of a certificate. With both, the value goes below first and away later. Say with `FitTo` how long the value usually is. Then it begins at one place in every row and can be compared there too. A longer one still shows in full.
- **`Hint`** is for a few more words about a record that its row has no room for, such as the whole path. They come with the pointer and the keyboard, and a screen reader reads them after the row.
- **The menu of a row** begins with the name of its record, because it covers the row that it belongs to.
- **`Chosen`** tells you that the person moved to a row or pressed it. While an arrow key is held down it waits for the row where the movement ends. **`Activated`** follows Enter or a double click. A record that the search or a filter hides stays chosen, and its row is marked again when it shows. Setting `ChosenId` raises neither. The keyboard moves along when it is on another row, so set it only when your program really wants another row.
- **Ticks** need `CanTick`. The box in the header and Ctrl+A tick all rows that show, Space ticks one. A record that a search hides keeps its tick, so somebody can tick one, look for the next and tick that too. A record that you no longer give loses it.
- **Say what is ticked and what can be done** with `page.Selection = list.SelectionBar(count => $"{count} folders selected", backUp, remove)`. The line is there only while something is ticked and stands below the page, so nothing moves. With the largest text in a low window it can need the whole page, and then it comes after the last row. It says how many of the ticked records are hidden, shows only the ticked ones on a press and clears them. Of more than three commands the first two are buttons and the others stand in a menu. Your command works on `list.Ticked`, which has the hidden ones too. The number of hidden ones is a warning with its sign, because the command reaches them as well. Before you remove or delete with hidden ones among them, ask with both numbers: `new ConfirmPanel("Remove 3 folders?", "Remove", "Their backups stay.").NotShown(list.TickedAway, list.Ticked.Count)`. It adds the warning "1 of them is not shown now." and nothing when all of them show. Take the records and the two numbers before you ask, so the answer reaches exactly what the question named. Clear the ticks with `SetTicked([])` when the work is done.
- **`Empty`** shows in place of the list without records, for example an `EmptyPage`. Say why it is empty and what to do.
- **A name is never cut.** A long one goes on in the next line, in a `RecordTitle` and in `AddText`. A text that begins like a path (`C:\`, `\\server`, `/`, `~/`) stays in one line. Without room, folders in its middle give way to dots. The pointer and a screen reader get all of it.
- **`RecordTitle`** is the usual first cell: a symbol, a name, a small `Mark` beside it such as "Default", and a second line with a muted `Detail`, an element of yours such as a `RowState`, or both. `SetLink(text, pressed)` puts a link at the start of that line. A press on it does not choose the row.
- **A page whose work has no room for three rows scrolls as a whole.** That happens by itself, with large text or in a small window. A list of at most 50 rows then shows whole, a longer one is as high as the page. A new message comes into view.
- **`ListPage`** has places for `Tools`, `Filters`, its `Notices`, the content, the `Selection`, words at the `Foot` and a `FootAction`. All of them begin at the same place, and a `SearchField` in the tools gets a width that fits. Set `Content` to an `EmptyPage` while there is no list. A `Stack` as content scrolls.

```csharp
(string Name, int Days)[] certificates = [("files.example", 9), ("mail.example", 80)];
var ends = new RecordList<(string Name, int Days)>("Certificates", one => one.Name, one => one.Name);
ends.AddText("Name", one => one.Name);
ends.AddNumber("Days left", one => one.Days.ToString()).StackBelow = 560;
ends.AddActions(new RowAction<(string Name, int Days)>("folder", "Open the folder", one => Outside.Folder(@"C:\Certificates"))).HideBelow = 480;
ends.AddStep(one => one.Days < 30 ? new NextStep("Renew", () => Task.Delay(1000)) : null, "Renew").HideBelow = 480;
ends.AddMenu(one => "More for " + one.Name, one => [new Command("Copy the name", () => Command.Copy(one.Name, "The name is copied."), "copy")]);
ends.Hint = one => $"It ends in {one.Days} days.";
ends.Activated += one => _ = ends.Step(one)?.Run();
ends.SetItems(certificates);
```

Tab goes from the row to its buttons and then out of the list. The arrow keys, Home, End, Page Up, Page Down and the first letters of a name move through the rows.

### The panel

- `Open` moves the keyboard to the first field of the panel. A panel without a field takes the keyboard itself, never one of its buttons, so a second Enter presses nothing. The same happens when you set another `Body` or other buttons while the panel has the keyboard.
- `Show` is for a chosen row and leaves the keyboard in the list. The arrow keys go on through the details of an open panel. They never open one or take the place of a form. `Show` then returns false.
- The panel is 400 wide. Below a width of 900 it covers the list and has an arrow back. Change both with `PanelWidth` and `NarrowBelow`. `IsWide` makes one panel cover the list in every window. Its title, content and buttons then become no wider than `ContentWidth`, which is 760.
- Escape, the button in the header and the arrow raise `Closing`, where you can refuse, and then `Closed`. When another panel would take the place, every panel that would leave is asked, also one that waits behind the open one. The keyboard returns to where it was. If that is gone, or a tab was changed meanwhile, it goes to the list that is visible. `Close()` is for your own code and does not ask.
- To keep a form, keep its `SidePanel` object. Opened again, it goes on in the field, tick box or radio button where the person stopped. Clear passwords in `Closed`.
- `Previous` leads from a panel back to the one it was opened from.
- `Status` shows the state of the thing beside the title, and `Menu` a `MenuButton` in the header. `FillsHeight` gives the whole height to one part that scrolls itself, such as a list with thousands of lines.
- Closing a panel never stops work. A button that stops work says what it stops, for example "Stop copying". Use Cancel only for leaving a form.

### Files, menus and states

- `DropArea(title, detail, button)` takes files that are dragged from Windows. `Accepts` decides which, `Dropped` gives their paths. `Taken` gives the name and the content of each, and only with it the area takes what a mail program holds. Look at `Problem` first, because the other program can refuse a file. `Surface` makes a whole page or window take them, and `Cover` shows the area only while files are held over it. Always offer a button that does the same.
- `MenuButton(name, items)` is the "⋯" button outside a list. With `Content = "Add"` it shows that word and an arrow. `MenuButton.Item` takes a symbol, words and an action. Give `off` a reason and the item is switched off and says why. `MenuButton.Heading` puts a heading between the items, with an optional second line and a `State` for its colour. The menu closes with the press, so while a chosen `Command` works the button shows a turning ring, also the one in a row of a `RecordList`. It still opens its menu.
- `SplitButton(main, others)` has the usual action on its words and the other ways of doing the same behind its arrow, for example "Save" with "Save a copy" and "Save as ZIP". One press does the usual thing, and nobody opens a menu for it. F4 opens the menu from the words too. `SplitButton.Pair(open, folder)` has one other action in place of the menu, with its symbol. What has nothing to do with the main action gets a button of its own.
- `RowState` shows a word and a symbol, or progress with a button to stop it. After a press it shows that it is stopping until you set the result. `Detail` is a second line, for example the reason, with a `DetailState` for its colour. It stays quiet for screen readers unless you set [a live setting](#announcements). `State.Inactive` has a dashed ring: something is off, unknown or never happened.

## What stands in a panel

These parts have their distances, sizes and colours from the library. An application gives them words and puts them in a `Stack`. Open Gallery → **Details** to see them.

```csharp
var fingerprint = new Fact("Fingerprint", "SHA256:uW1x0mVd3Yb8q5nJp7Zr2sTk9LcAeHf4GiQoBvCwXyU") { CanCopy = true };
var lastUse = new Fact("Last used", "Never");
lastUse.SetButtons(tryKey);
var check = Choice.Tick("Check the copy", "Reads every file again.");
details.Body = new Stack(
    Words.Section("A key"), fingerprint, lastUse,
    Words.Section("Used by"), new PanelLine("server", "Build server", "builds.example", unload),
    Words.Section("Copy"), check);
```

| Part | For |
| --- | --- |
| `Stack` | Parts below each other with an even room between them. Headings get more room above them, lines such as `Fact` stand directly below each other, and margins of the parts are left out. `Gap` is `Tight`, `Usual` or `Wide` |
| `Cluster` | Buttons or small parts beside each other. What does not fit goes to the next line |
| `Ends(start, end)` | The two ends of a row. In a narrow place the end goes below the start |
| `Words` | Text: `Title`, `Heading`, `Section`, `Lead`, `Body` and `Small`. The first three are headings for a screen reader too. A Windows path in them goes on in the next line only after its slash. `Font` is the font, for a drawing of your own |
| `Fact(name, value)` | A name and its value, which is a text or an element such as `RowState`. `CanCopy` adds a button that copies the value and says so. `SetButtons` adds small buttons of yours |
| `FactGrid(facts)` | Short facts beside each other in columns of one width, as many as fit, for example the state, the size and the last backup of a disk at the top of a page. In a narrow place they stand below each other. A long text or a path needs a whole line, so it stays below the grid. `Least` is the narrowest column |
| `PanelLine(symbol, title, detail, end)` | A line with a symbol, a second line and something at its end: words, a button or a `RowState`. With `DetailState` the second line says a state with its sign. `new PanelLine(tick, end, field)` begins with a tick box, and the optional field below it shows only while the box is ticked. `IsBoxed` puts the line in a box, for the one thing that a form is about |
| `LineButton(symbol, title, detail, end)` | The same line as one button over its whole width, for example to open the next panel. A screen reader reads the words at its end after the title. `new LineButton(command, detail)` does what a `Command` does, with its words and symbol: a ring turns while it works, an error is said in the panel, and while the command is off the second line says why |
| `Choice.Tick`, `Choice.Switch` and `Choice.Pick` | A tick box, a switch or a radio button with a second line that explains it and is read with it. `Choice.With` adds a field that shows only while it is chosen, `Choice.Group` a label for all choices. Give a tick box or a switch your `changed`, or `get` and `set` for a value that is kept somewhere. A `set` that returns a `Task` may take a moment and may refuse: the choice then goes back and says why. Never hear `Click`, because a screen reader changes the choice without one |
| `Choice.Cards` | A choice between a few ways that differ much, as cards with a symbol, made with `Choice.Card`. They have a ring, because a press only chooses and another button begins |
| `ActionCards(ways)` | A few ways of the same rank that begin at once, as cards of one size: "Open a disk", "Create a disk", "Restore a backup". Make each from a command: `new LineButton(open, "One or several files that exist")`. An arrow shows that the press begins. Use them where a person starts, and a button where one way is the usual one |
| `Disclosure(show, hide, content)` | Content that shows on request, for example a log |
| `LineDisclosure(symbol, title, detail, content)` | A line whose explanation unfolds below it, in place of a panel of its own |
| `Summary(title, words, fields)` | The values that hold now in one line, and Change, which opens the fields in the same place. `Summary.Reveal` opens it for a field that is wrong |
| `Meter(share, text)` | How full something is. `More` adds what is about to come, or below zero what can be freed, and says when there is not enough room. Without a text it says "42 % full". From `WarnAt` on, which is 0.9, it has the colour of a warning |
| `Route(from, to)` | From here to there, with the state between both ends: connected, running, stopped. `Follow` shows a `Job`. For connecting, copying, moving, exporting and restoring |
| `Timeline(points)` | What happened and what comes, joined by a line, with the time above each title. An ordinary point has a ring, a state has its sign. For running work use a `Job` |
| The style `Link` | A button that looks like a link, in line with the text around it |

A long text wraps and a button that does not fit goes below it, so a panel needs no widths.

### Show only when

`Shown` decides which parts show. Every part is made once and says when it shows, and one call asks all of them again, so none is forgotten. A part that comes back still has what was typed, and a `Form` checks only fields that show. `Place` is one place whose content depends on a value, for example on the device that was found. When a condition fails, the place keeps its old content, and the next call tries again.

```csharp
var where = Choice.Switch("Copy to a server", "Otherwise the copy stays on this computer.");
var host = new TextBox();
var shown = new Shown();
details.Body = new Stack(where, shown.When(new Field("_Address", host), () => where.IsChecked == true));
shown.Follows(where);
```

### Up to date while it is open

A `Refresher` keeps a window, a panel or a page up to date for as long as it is open. Give it one function that looks at how things are and shows it. Then say what calls for another look. Two looks never run at once, and when the part closes everything ends by itself. A look that fails says so once, and the message goes when a later one succeeds. While nobody can see the part, because its page, its panel or the window is out of sight or `Front` covers it, the clock waits, and it looks once when the part shows again. The look only reads. Running work belongs in a `Job`.

```csharp
var drives = new Fact("Drives");
var part = new Stack(drives);
new Refresher(part, async stop => drives.Value = string.Join(", ", await Task.Run(() => DriveInfo.GetDrives().Select(drive => drive.Name), stop)))
    .WhenDevicesChange()
    .WhenActivated()
    .Every(TimeSpan.FromMinutes(1));
```

An event of your own is `.When(again => engine.Changed += again, again => engine.Changed -= again)`. It can come from any thread, and as often as it likes.

When your own code has to do something a moment later in the thread of the window, use `Dispatcher.BeginInvoke`. An error there reaches the person and the log. `Dispatcher.InvokeAsync` keeps it in a task, and when nobody waits for that task the error comes late or never.

### Outside the window

`Outside` opens what belongs to Windows: `Folder`, `Mark` for a file in its folder, `Document`, `Web`, `Mail`, `WindowsPage`, `Program` and `Terminal`. Use it in a `Command`, which says why it did not work. A document opens only when Windows does not run its kind of file, a page only with https, and a program only with its whole path. The terminal stays open when its program has ended.

```csharp
var folder = new Command("Open the folder", () => Outside.Folder(@"D:\Photos"), "openFolder");
var ways = new Stack(new LineButton(folder, @"D:\Photos"), new LineButton(new Command("Turn off sleep", () => Outside.WindowsPage("ms-settings:powersleep"), "adjustments"), "Opens the settings of Windows"));
```

`Command.Copy(text, "The address is copied.")` copies from inside a command and says so where the person is. `Command.Tell` says any other result there.

## Pages

`AppShell` puts its pages below the header. What a page is made of depends on what the person does there.

| Page | For |
| --- | --- |
| `ListPage(list)` | Many records, with tools above them and a line at the foot |
| `ContentPage(main, aside)` | One thing with its sections, for example a state, facts and what can be done. A wide window shows the second part beside the first, a narrow one below it. In a very wide one both grow for lists and answers. Words and fields in a `Stack` never get longer than 760. `FillsWidth` gives the first part all the room of a wide window, for two files to compare, a wide table or a drawing |
| `TaskPage(content)` | One thing to do before anything else, in the middle of the window. `PageTitle(title, lead)` begins it with the icon of the application |
| `EmptyPage(symbol, title, text, buttons)` | Nothing there yet. It says why and offers the first step. While you look for something, `IsRunning` shows a turning ring |

`Header.Context` shows what is open now, for example a vault or a document, and can be a `MenuButton` that opens another one. When the window gets too narrow, the buttons of the header first keep only their symbols and show their words to the pointer and a screen reader. Then what is open moves from the title bar into a row of its own above the pages, whole, on several lines when it is long, with the same menu. At last the last buttons go into a menu, but never the padlock. The name of the application stays whole. An application does nothing for all this. A window of your own can use `AppHeader` alone, with a `TabControl` in the style `PageTabs` below it.

```csharp
var file = new PanelLine("vault", "Personal", @"D:\Vaults\Personal.vault", new MenuButton("Other vaults", Vaults) { Content = "Other vaults" }) { IsBoxed = true };
var start = new TaskPage(new Stack(new PageTitle("Open your vault", "Your keys stay in one encrypted file."), file, new Field("_Password", password), open));
```

## Answers, guides, settings and help

| Part | For |
| --- | --- |
| `ResultHeader` | The answer of a check on top of a page: sign, sentence, reason and the next step. `Run` keeps the answer before it in view, muted. `IsSmall` makes one line above a list. Up to three `Facts` stand between the sentence and the buttons when the parts of an answer must not be mixed up, for example "Known" and "Not known". An ordinary failure needs none |
| `Instructions` | Numbered steps for something that a person does elsewhere, each with an optional line to copy. Work of the application itself is a `StepList` |
| `Guide` | Creating or installing in steps. Next checks a step, a summary comes before the end, and the last button says what it does. Keep the guide, and it opens again as it was left. `NoReturn` warns before the step without a way back, such as writing a card, and closes the steps before it. For work that a person follows, `StepsAbove` puts the steps into one line, and with `HasSummary = false` the last page is the result. `IsDanger` makes the button of one step red, and with `IsDeliberate` Enter in a field does not go on. A step with `GoesOnByItself` works or waits, for example until a card is written, a server answers or Windows has restarted. It says so, shows neither Next nor Back, can have one `Command` such as "Stop writing", and `GoOn()` leads on. After a new start of the application set `Step` |
| `SettingsPage` | Settings in sections. A change applies at once, and Reset can be undone. `AddAppearance()` is the section with look, colour, text size and language that every application has. One with words in a single language gets no line for the language |
| `OpenWith` | A portable application in the menu "Open with" of Windows, for the person who uses this computer and without administrator rights. `SettingsPage.OpenWith(app, "pdf", "p7s")` is the switch for it, off at first. It never becomes the usual program, and nothing stays behind when it is turned off. After the folder was moved, the application corrects the entry at its next start. While it leads to another copy or to a drive that is missing, the line says so. The files arrive in `AppStarted.Files` and `Opened` |
| `WindowsMessages` | A message of Windows for work without a window, for example a backup that has failed for days: `new WindowsMessages("My app").Show(new WindowsMessage("backup", "Letters has no new backup", "The drive D: is missing.", "A backup needs you.", "backup/Letters"))`. The fourth text shows while the PC is locked, so it holds no names. `SettingsPage.Messages(app, "…")` is the switch, off at first. A press opens the application, also after it was closed, and the last text arrives in `AppStarted.Destination`, or in `DestinationAsked` when it is open. After the folder was moved, the application corrects the entry at its next start. Only show that place, because a link in a browser can bring the same words. `TakeBack("backup")` removes the message when the trouble is over. Say it in the open window too |
| `HelpSubjects` | Help beside the work: `shell.Help` holds the texts, and F1 opens the subject of the open panel or page. The page with the shortcuts is made from the commands |
| `AboutPage` | Version, processor, Windows, .NET and parts, to copy at once, and the licences from the packages. `SettingsPage.About(app)` is the line that opens it, always the last one of the settings and never a button in the title bar |
| `CommandSearch` | Ctrl+Shift+P finds every command of the page and the window |
| `Motion` | `Slide` for a panel, `Fade` for the rest. Off when Windows shows no animations, over remote desktop and without a graphics card. Give an endless animation of your own `Timeline.DesiredFrameRate="30"`, or a slow computer has time for nothing else |

```csharp
var answer = new ResultHeader();
answer.Show(Answer.NeedsYou, "2 of 8 certificates need you", "They end within 14 days.", new Command("Renew them", () => { }, "renew"), note: "Checked today at 14:02");

var name = new TextBox();
var field = new Field("_Name", name);
var guide = new Guide(new Command("Create the plan", () => { })) { Later = () => shell.ClosePanel() };
guide.AddStep("Name", new Stack(field), () => field.Error = name.Text.Length > 0 ? "" : "Give the plan a name.").Summary = () => name.Text;
var panel = new SidePanel { Title = "New plan", HelpSubject = "plans" };
guide.PutInto(panel);

var settings = new SettingsPage(app)
    .AddAppearance() // Look, colour, text size, and the language when the application has more than one.
    .Add("Folder Guard", SettingsPage.Kept(app), SettingsPage.About(app));

shell.Help = () => new HelpSubjects(); // F1 and shell.ShowHelp() open it.
```

A guide for work, for example a card that is written:

```csharp
var card = new Guide(new Command("Write another card", () => { })) { StepsAbove = true, HasSummary = false };
var erase = card.AddStep("Card", new Stack(new PanelLine("sdCard", "SanDisk Ultra, 64 GB", "F:, empty") { IsBoxed = true }));
(erase.IsDanger, erase.NextWords) = (true, "Erase and write");
var write = card.AddStep("Write", new Stack(Words.Body("Leave the card in the reader.")));
write.GoesOnByItself = true;
write.Opened += async () =>
{
    await Task.Delay(1000); // Your work, usually a Job.
    await card.GoOn();
};
card.AddStep("Done", new Stack(Words.Body("Put the card into the board.")));
```

A panel takes these as its `Body`. On a page they go into a `Stack`, for example `new ListPage(new Stack(answer, list))`.

The subjects of the help are files such as `Help/en/plans.md`, with a title, headings, steps, points, `` `Ctrl+N` `` for keys and `[Words](subject)` for links. The licences of other packages are files too. Both are embedded by the application, and those of .NET come by themselves when the application brings it along:

```xml
<EmbeddedResource Include="Help/**/*.md" LogicalName="Help/%(RecursiveDir)%(Filename)%(Extension)"/>
<PackageReference Include="Some.Package" Version="1.0.0" GeneratePathProperty="true"/>
<EmbeddedResource Include="$(PkgSome_Package)/LICENSE.txt" LogicalName="Licences/Some.Package.txt"/>
```

A long subject, such as a law with its history, has a few more signs:

| Sign | What it makes |
| --- | --- |
| `> [Law 214, art. 4](file:law-214.pdf)` | A quiet line below a paragraph, for its source |
| `* 18 July 2001 \| The first law \| Text with [links](subject)` | A point of a timeline. `*>` is one that is still ahead |
| `\| What you compare \| Simple \| Advanced \|` | A row of a table. The first row names the columns. In a narrow panel each value stands below the name of its column |
| Four headings or more | A list of them at the top of the subject. A press leads to one |

A link with `file:` opens a document that the application brings along. Name its folder with `new HelpSubjects { Files = Path.Combine(AppData.AppFolder, "Laws") }`. Only a PDF, a text or a picture directly in this folder opens, never a program, another path or a link. Without a program for it Windows can't open it, and the help offers to show the folder. In a wide window the person can open the help wide.

`HelpSubjects.Differences()` names subjects without a translation, links that lead nowhere and documents that are missing. A test of the application should find none.

## Running work

A `Job` is work that takes longer than a moment. Give it to the `Jobs` of the window and everything that belongs to it follows: the taskbar, the question when the window closes, and a PC that stays awake. The work runs beside the window, so it must not touch controls. It says what it does through the job, and the parts show it. Open Gallery → **Long tasks** to see it run, stop and fail.

```csharp
string[] files = [];
var copy = new Job("Copy the photos", async (job, stop) =>
{
    await job.AddStep("Read the list").Run(() => Task.Run(() => files = Directory.GetFiles(@"D:\Photos"), stop));
    await job.AddStep("Copy the files").Run(async () =>
    {
        for (int i = 0; i < files.Length; i++)
        {
            job.Say(Path.GetFileName(files[i]));
            job.Report(i + 1, files.Length, "files");
            job.Write("copied " + files[i]);
            await Task.Delay(300, stop); // Your own work goes here.
        }
    });
    job.DoneWords = $"{files.Length} photos were copied.";
}) { StopWords = "Stop copying", StoppedWords = "Stopped. What was copied stays.", Records = ["photos"] };
var view = new JobView(copy);
var panel = new SidePanel { Title = "Copy the photos", Body = view };
panel.SetButtons(view.StopButton());
if (AppShell.Current is { } shell && shell.Open(panel)) shell.Jobs.Start(copy);
```

- **`JobView`** shows a job in a panel or page: its steps, how much is done, the time left, the result, what to do after an error, and the log on request. **`RowState.Follow`** shows the same job in one row.
- **`Report`** takes an amount and its unit: bytes, files, folders or items. The time left appears once it can be known. Leave it out while the amount is unknown.
- **One button** stops the work and says what it stops, for example "Stop copying". Show it in one place only: in the open panel, otherwise in the row. A job without `StopWords` cannot be stopped. `StopEffect` says before the press what becomes of the part that runs, for example that a half copied disk is deleted again. Work that may be stopped only until it changes something calls `job.MustFinish("The disk is being changed. This has to finish, otherwise nobody can read it.")` directly before that step. The button goes and the reason stands in its place until the work ends, whatever `job.Say` tells meanwhile. The question before the window closes says it too. A press that came in time ends the work at that call, and a later one does nothing. Another attempt can be stopped again until it comes to the same step.
- **Two ways to stop** belong to work with several parts that each count for themselves, such as one disk after the other. `StopLaterWords` names the second way, for example "Stop after Photos", and `view.StopLaterButton()` shows it beside the first. The part that runs is finished then, and until that a second press takes the wish back. Call `job.StopHereIfAsked()` before each part. Empty the words in the last part, because nothing comes after it. Without `StoppedWords` the result names the steps that were finished and those that were not, so give each part a step.
- **`Jobs.Active`** is a new list at every read, and work ends in its own thread. Read it once and keep it: `var active = shell.Jobs.Active;`. Whoever asks for the number and then reads the first one again can meet an empty list.
- **`Records`** names what the work holds. A second job with the same record waits for the first one, and `Jobs.IsHeld` tells you whether something is in use.
- **`WaitFor`** waits for something outside the PC, for example until a device answers, and shows your hints when that takes longer than usual: `await job.WaitFor(Answers, stop, (30, "Not there yet. Is the cable in?"))`.
- **An error** ends the job as failed. The words come from the exception, so throw one that says what to do. `Retry` runs the job again and goes on with the step that failed. `EndAs` ends it with another result, such as partly done.
- **For a screen reader** a new state is read out, but not every step of the progress.

A step that the job never came to says "Not started" when the job has ended. `StepList` and `ProgressStep` show steps without a job, with `StepState.NotRun` for the same, for example those that another program reports. `OutputText` is for what a program printed. New lines stay in view until the person scrolls up or selects something.

## Forms

`Form` holds the fields of one task. It checks a field when the person leaves it after a change, and all of them on the main button, with the keyboard at the first wrong one. Enter in a field presses the main button. Where a press trusts somebody or cannot be taken back, such as "This is my server", set `IsDeliberate` of the command: the button looks the same, but the person has to go to it. A slow check shows a ring and never stops the typing, and an old answer never counts. What only informs, such as whether a server answers already, belongs into `TellLater`: its words stand below the field without a sign, and the main button never waits for it. When the panel closes early, passwords are cleared and the page says "Unfinished" with Continue and Dismiss.

```csharp
static SidePanel AddLogin(AppShell shell, KeyTime keys, Func<string, CancellationToken, Task<bool>> answers, Func<Secret, bool> unlock)
{
    var server = new TextBox();
    var address = new Field("_Server", server, "For example camera.example.net.");
    var until = new DateField("_Valid until") { Least = DateTime.Today };
    until.OfferYears(1, 2);
    var port = new NumberField("_Port", 1, 65535) { Value = 22 };
    var names = new ListEditor("_Other names", name => name.Contains(' ') ? "A name has no spaces." : null) { IsOptional = true };
    var password = new SecretField("_Master password") { Keys = keys };
    var form = new Form(address, port, names, password);

    form.Check(address, () => server.Text.Length == 0 ? "Enter the name of the server." : null);
    form.CheckLater(address, async stop => await answers(server.Text, stop) ? null : "No server answers at this address.", () => $"{server.Text} answers");
    form.Keep(shell.Page!);

    var panel = new SidePanel { Title = "Add login", Body = form };
    panel.SetCommands(form.Submit("Add login", () =>
    {
        if (!keys.IsOpen)
        {
            using var secret = password.Take();
            if (!unlock(secret))
            {
                password.Wrong();
                return;
            }
            keys.Open(TimeSpan.FromMinutes(10));
        }
        shell.ClosePanel();
    }));
    return panel;
}
```

| Part | When |
| --- | --- |
| `Field` | A label, an input and one line below it: `Help`, `Good` with a green sign, or `Error`. |
| `PathField` | In a form it checks itself with the main button. |
| `SecretField` | A password to enter, a `New` one with its strength and a button that makes a good one, or to `Repeat` it. `Wrong()` counts the tries and adds a pause. Call `Take()` before you close the panel. A panel that closes wipes every password in it, also one in an earlier step of a guide, and `Take()` afterwards throws, because an empty password would protect nothing and nobody would notice. |
| `KeyTime` | Keys that stay open for a while. `SecretField.Keys` then asks only while they are locked. |
| `IdleLock.Watch(window, time, keys.Lock)` | Locks after a time without use, when Windows locks and before it sleeps, also while the window is hidden. `Use = IdleUse.Computer` counts work in every program. `WindowsLocks` is for an application that only pauses while Windows is locked. |
| `SafeClipboard.Copy(text, time)` | Copies a secret past the clipboard history and takes it back after the time. |
| `NumberField` | A number with a unit and limits. |
| `DateField` | A date that is typed or picked, with offers below it such as "1 year", counted from today or from `Start`. It takes every usual way to write a date. Without a `help` of yours the line below says the day of the week and how far away it is, so a wrong month is noticed. `Least` and `Most` are its limits. |
| `ListEditor` | Several short values, or tick boxes for known values with explanations. |

Set `Error` of a field inside the main work when something is wrong there. The keyboard goes to it and nothing is lost. The button Cancel calls `form.Forget()` before it closes the panel.

## Fields

```csharp
var name = new TextBox();
var field = new Field("_Name", name, "Letters, numbers and hyphens.");
name.TextChanged += (_, _) => field.Error = name.Text.Contains(' ') ? "Leave out the spaces." : "";
```

- **`Field`** puts a label above an input and a line of help below it. `Error` takes the place of the help, marks the input and is read out. The underscore marks the letter that reaches the input with Alt.
- **`SearchField(hint)`** has a magnifier, a hint while it is empty and a cross that clears it. Escape clears the text first, and only the next Escape closes a side panel. `ClearText` is the name of the cross for a screen reader.
- **`PathField`** is for a path that can be typed or picked. Browse and F4 call the same picker. A cancelled pick keeps the text. Handle `TextChanged` for both ways and check the target again before you act. It has `Help` and `Error` like `Field`.
- **`FieldPair`** places two short fields beside each other that are read together, such as a server and its port: `new FieldPair(server, port, 320, 2)`. Below 320 they stand below each other, and the first is twice as wide as the second. Below a tick it asks for two values of one thing: `new PanelLine(tick, "48 GB", new FieldPair(linux, folder, 280))`. With several such lines the fields have the same names, so a screen reader hears each pair with the words of its tick. Give every other field a line of its own, because the eye goes down one edge.
- **Several lines** need only `AcceptsReturn = true` on a `TextBox`. It begins with room for three lines, grows to twelve and then scrolls. `MaxLines` takes another end, also one or two lines. A field that begins with more than twelve needs both, `MinLines` and a larger `MaxLines`.
- **`Fields`** is what a page does with its fields: `Fields.OnEnter(search, command)` for Enter in a field, for example to open the only record that a search found, `Fields.Focus(field, text)` to give a field the keyboard, and `Fields.BringIntoView(answer)` to scroll to an answer.
- **In a `Stack`** fields get their distances from it. In a panel of WPF they bring a small one along.

```csharp
var path = new TextBox();
var file = new PathField("Source file", path, current =>
{
    var dialog = new Microsoft.Win32.OpenFileDialog { FileName = current };
    return dialog.ShowDialog() == true ? dialog.FileName : null;
});
```

## Choosing: paths, filters, options and files in a backup

- **`PathField`** is for a path that can be typed, pasted, dropped or picked with Browse and F4. Say what it is for with `PathMode`: `File`, `Files`, `Folder` or `NewFile`. It says at once what is wrong: missing, already there, no right to write, too little room, another kind of file, or a drive that is gone. It looks away from the thread of the window and waits 5 seconds at most. Before the work begins call `await field.Check()`, because a drive can go at any time. With `TakesContent` a field for files also takes attachments from a mail program. Then `Values` is empty, and `Contents` has every file with its content, wherever it came from.
- **`KeepsEarlier`** of a `PathField` shows the choice before the present one below the field, with its path and "Bring back". So a person who took another file sees what they changed and has the first one again with one press. Use it where a mistake is easy or costly: a backup to restore, a disk to attach, a document to sign. What somebody typed on the way to a path is no choice. `Earlier` puts a choice from another day there, for example the place of the last backup.
- **`FileChoice`** opens the same windows without a field: `OpenFile`, `OpenFiles`, `OpenFolder` and `SaveFile`. Every purpose, a short word of yours, begins where the person was the last time. `SaveFile` with a list of `FileKind`s returns a `NewFile` with the path and the kind. Another kind changes the ending of the name, a name typed with the ending of another kind chooses that one, and the window begins with the kind of the last time.
- **`FilterBar`** stands below the tools of a `ListPage`. Each `Filter` has a count, and a state gives the number its sign and colour. Several can be on. `FilterBar.OneOf` is for one choice of a few. Call `Refresh` after every search and change.
- **`ListPage.Show`** says how the list is: `Ready`, `Loading`, `Checking`, `Empty`, `NothingFound`, `Failed` or `Offline`. Give the list its records first. Known ones stay visible, and the message goes above them.
- **`Picker<T>`** is a drop-down whose options have a symbol, a second line, a state or a reason why they are off. From ten options on it has a search. `Source` reads the options when it opens, and `Other` stands at the end. For a few plain words use a ComboBox. The wheel over a closed one moves the page and never changes the choice, so nobody changes an answer by scrolling on.
- **`ContentPicker`** looks into a backup, a folder or a store and ticks files and whole folders. It asks for a folder when that opens. `ContentPicker.ReadFolder` reads a real one. `Note` of a `ContentEntry` is a word that helps to decide, for example "Changed since", "Gone from the original" or "Link to Projects". It stands below the name, and the search finds it too, so "changed" leaves what changed. `Glyph` replaces the symbol of a file, for example for a link. The search looks into the open folder, and its words say so. In a panel turn on `FillsHeight`, so the list is as high as the window allows. What belongs to the choice, such as where the files go, stands in `Below`. With very large text all of it then scrolls together and nothing lies out of reach.

```csharp
(string Name, bool IsExpired)[] keys = [("studio", false), ("camera", true)];
var list = new RecordList<(string Name, bool IsExpired)>("Keys", key => key.Name, key => key.Name);
list.AddText("Name", key => key.Name);
var search = new SearchField("Find a key");
var expired = new Filter("Expired", () => keys.Count(key => search.Finds(key.Name) && key.IsExpired), State.Error);
var filters = new FilterBar(expired);
var page = new ListPage(list) { Tools = search, Filters = filters };
void Refresh()
{
    list.SetItems(keys, key => search.Finds(key.Name) && (!expired.IsOn || key.IsExpired));
    filters.Refresh();
    page.Show(keys.Length == 0 ? ListState.Empty : list.Items.Count == 0 ? ListState.NothingFound : ListState.Ready);
}
search.TextChanged += (_, _) => Refresh();
filters.Changed += Refresh;
Refresh();

var target = new PathField("_Backup folder", PathMode.Folder, "backup") { IsWritten = true, Needs = 42L << 30 };
var start = new Command("Back up", async () =>
{
    if (await target.Check()) page.Notices.Tell(Outcome.Information, $"The backup goes to {target.Value}.");
});
```

A folder that does not exist is an error. When the application makes it itself, for example the first place for backups that it proposes on a new computer, set `MayBeNew = true`. The field then says that the folder is new and will be made, and checks the right and the room in the folder above. With `PathMode.NewFile` it means the folder of the new file.

## A page without content

`EmptyPage(symbol, title, text, buttons)` says why there is nothing and offers the first thing to do. Use it as a page or as `Empty` of a list. While you look for something, `IsRunning` shows a turning ring in place of the symbol. A new `Title` is read out.

## Feedback

Create each control once and keep it. When something changes, set the property that changed. The page keeps its scroll position, the person keeps their keyboard focus, and a screen reader hears what is new.

### Notices

`Tell` of the window, or of a `NoticeBar`, says a result: the outcome, a sentence and what can be done now. Two messages show at once, the most important first, and the rest wait behind "2 more messages". A result with an action such as Undo leaves after a while. A warning or a failure stays until the person dismisses it. `Details` holds the exact words of an error and shows them on request.

```csharp
var undo = new Command("Undo", () => { });
AppShell.Current?.Tell(Outcome.Verified, "Photos was removed from the list.", undo);
```

Every `ListPage`, `ContentPage` and `SidePanel` has its own `Notices`. Your own kind of page can have one too, with `IHasNotices`. Tell a result where the person is: in the open panel for what was done there, otherwise in the page. A screen reader reads each result once, also the first one and one that you told before the page was there. A `Notice` can also stand alone in your page. Set `Outcome`, `Title` and `Message` together and it is announced once. `IsRunning` shows a turning ring for a short wait. A notice that is created together with its page stays quiet, so a screen reader does not read old results on every visit.

### Busy buttons

`BusyButton` is a button with an `IsBusy` property. While it is set, the button shows a spinner and ignores every press, from the pointer, the keyboard, the window's default button and assistive software. It stays enabled, because Windows takes keyboard focus away from a disabled button. Clear `IsBusy` in a `finally` block. Give the button a `MinWidth` if the controls beside it must not move.

With an asynchronous command, allow it to run concurrently, for example `[RelayCommand(AllowConcurrentExecutions = true)]`. The command would otherwise disable the button by itself. `IsBusy` prevents the second run.

### Announcements

`Notice`, `ProgressStep`, `Field` and `ConsentPanel` announce their changes. A `StateLabel` or `RowState` stays quiet unless you ask for it, because a page can have many of them.

```csharp
AutomationProperties.SetLiveSetting(state, AutomationLiveSetting.Polite);
```

Every control builds its accessible name from its visible text. Setting `AutomationProperties.Name` yourself replaces it.

## Comparisons

`ValueComparison` shows two values for each line and what they mean together. In Gallery → Controls, choose **Compare files** or **Review changes**. Each value can be selected and copied by itself and has its own row and column name for a screen reader. Below a width of 600 the values stack. Use the optional `minimumWideWidth` argument to adjust that point.

```csharp
var comparison = new ValueComparison("Before", "After saving");
comparison.Add("Frequency", "Monthly", "Weekly", "Changed");
comparison.Add("Reminder", "None", "Friday", "Added", State.Active);
comparison.Add("Owner", "Unavailable", "Studio", "Unknown", State.Inactive);
Details.Children.Add(comparison);
```

The caller decides which fields changed and labels each result. Show missing evidence explicitly: two unavailable values are no match.

## Logs, support files and permission

| Part | Use it for |
| --- | --- |
| `LogView` | The log of some work, also with 100,000 lines. Errors and warnings have a sign and a colour. The person can search, see only the problems, copy and save. It follows the end until somebody scrolls up. `new LogView(job)` shows the log of a `Job`. |
| `OutputText` | A few plain lines that a program printed. It keeps the last `LineLimit` lines. |
| `SupportFile` | A file for whoever helps. The person first sees everything in it. Names of the user and the computer, e-mail addresses, private keys and what you mark with `LeaveOut` are replaced. Nothing is sent. |
| `AdministratorStep` | One thing that needs the permission of Windows. `Run` starts a program of your application with the rights of an administrator, `Ask` is for a question that Windows asks by itself, such as trusting a root certificate. An answer No is a calm result, and the same button tries again. Your `done` gets the answer after the work. The bytes are wiped when it returns, so copy what you keep. When it fails, the step stays done, because another press would do the work twice, and the error is shown like every other one. |

`AdministratorProgram` compares the file with the SHA-256 that you built into the application, starts it, and talks to it through a connection with a random name that is open only to this user and to administrators. Requests and answers are bytes, for example JSON. They are on no command line and in no log, and they are wiped after the work. The program answers with `AdministratorProgram.Serve`. It has to check every request itself: what is allowed is a decision of your application.

The permission of `AdministratorStep.Run` is for one request. For several with one permission, or in a job of your own, use `Connect` and `Ask`. An `AdministratorException` says how it ended. After `Lost` nobody knows what was done, so look before you try again. What the program throws comes to the person in its own words and stands in the log, so put no secret into them. An answer can have 16 MB. In a `Job` with steps before the question give `StoppedWords`, because only you know what a No leaves behind.

The part for both ends is the package [JSY.Desktop.Administrator](JSY.Desktop.Administrator/README.md). It comes with the library. The program that works with the rights references only this one, so it stays small and brings no window parts along. Give it a folder of its own in `App`, because it is refused when a library lies beside it.

```csharp
using Jsy.Desktop;

static class ServerPanel
{
    // The digest of worker.exe, which your build writes into the application.
    const string Digest = "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08";

    public static SidePanel Make(AppShell shell, string trusted, string shown, DateTime from, DateTime until)
    {
        var worker = new AdministratorProgram(System.IO.Path.Combine(AppData.AppFolder, "Worker", "worker.exe"), Digest);
        var attach = AdministratorStep.Run("Attach the disk", worker, () => """{"attach": 3}"""u8.ToArray(), jobs: shell.Jobs);
        attach.DoneWords = "The disk is attached.";
        return new SidePanel
        {
            Title = "files.example.org",
            Body = new Stack(
                new FingerprintComparison("Trusted until now", trusted, "Shown by the server now", shown),
                new Validity(from, until),
                new TrustChain(new TrustLink("Example Root"), new TrustLink("files.example.org", from, until)) { TrustedBy = "Windows" },
                attach)
        };
    }
}

// In worker.exe
static class Worker
{
    static Task<int> Main(string[] arguments) => AdministratorProgram.Serve(arguments, async (request, work, stop) =>
    {
        // Check the request here before anything is done.
        for (int part = 1; part <= 10; part++)
        {
            work.Report(part, 10, "items");
            await Task.Delay(100, stop);
        }
        return "D:"u8.ToArray();
    });
}
```

## Keys and certificates

| Part | Use it for |
| --- | --- |
| `Fingerprint` | A long identifier in groups of four, whole or short, with a copy button and a field that compares it with the one that the person expects. When comparing is the whole job, `MustCompare` keeps the field open without any button, also without the one that copies, so the other number has to come from somewhere else, and `ExpectedKind` gives the other one your own name. |
| `FingerprintComparison` | Two that you have, for example the server key that was trusted and the one shown now. A few groups that differ are marked in both. When nothing fits, it says "Completely different" without marks. |
| `Validity` | From, until and a thin bar with "12 days left". `IsSmall` fits a row. Time that is left is a fact, so only what needs attention has a sign of its own. It changes by itself when a limit passes. For samples and pictures set `Validity.Today`. |
| `TrustChain` | Root, issuers and own certificate below each other. The first broken one says why. `TrustedBy` names who trusts the root. |
| `Fact` with `IsSecret` | A value that shows only on request and hides again after a time, and when the application locks. `Show()` shows it at once after the person typed the password for it. While it shows, screen pictures, screen sharing and remote control see a black window. |
| `PaperCode` | A code for paper, such as the way back into a vault. It is covered until the person asks for it, in large groups with numbers. It prints one page, black on white, and says when the "printer" only makes a file. The function that you give is asked each time, and the code is wiped after it. |
| `PaperCodeField` | The other side. A box for each group, with the same numbers. A right group turns into dots, a wrong one is marked, so the person looks at four signs and not at all of them. After a wrong code the boxes keep it, and one group is enough to correct. They are wiped when the form was accepted and when the panel or page closes. |

```csharp
var paper = new PaperCode(new PaperSheet("Studio vault, recovery code") { Detail = "25 December 2026", Lines = ["It opens the vault without the password.", "Keep it away from this computer."] },
    () => new Secret("7k39 m9xm 2dwb hp54 r8t6 c4nb v6jd q1z3"));
var done = new Command("I have it on paper", () => shell.ClosePanel()) { Off = "Print the code or write it down first." };
paper.Used += () => done.Off = null;

var code = new PaperCodeField("_Recovery code") { IsGroupGood = (place, group) => group.Length == 4 };
var form = new Form(code);
var open = form.Submit("Open the vault", () =>
{
    using var given = code.Take();
    bool opened = given.Length == 32; // Your vault answers here.
    if (!opened) code.Wrong();
});
```

Let the last sign of each group check the signs before it, and give that rule to `IsGroupGood`. Only then the field can name the wrong group. Without it the person hears only that the whole code does not fit. Use the signs of `PaperCodeField.Signs`: nobody confuses them, and o, i and l are read as 0 and 1.

## Devices, codes and pictures

| Part | Use it for |
| --- | --- |
| `DeviceChoice` | Choosing a card, a drive or a token that can be plugged in. Give it all of them on every change with `Show`. What was there from the start is never chosen by itself, only what the person has just plugged in. When several come at once, it chooses none and asks. A `Device` with `Blocked` stays visible and says why it can't be chosen, for example the disk of Windows. When the chosen one is taken out, nothing is chosen any more, and it says so. |
| `QrFrame` | A code for the camera of a phone. It stays black on white in every look, and its value stands beside it to copy. Leave the value out when it is a secret. |
| `NumberedPicture` | Which cable goes where: numbers in a picture, and the same numbers with words beside it. |
| `LookDrawing` | A drawing of a device from a few paths. Each part takes a colour of the look by its name, so it fits light, dark and high contrast. |
| `LightSign` | What does the light do? `"#"` is steady, `"."` is dark, `"#.#....."` are two beats, each sign for an eighth of a second. Put it on cards with `Choice.Card("light", new LightSign("#."), "It blinks fast")`. It stands still when Windows shows no animations, and the strip below it still tells the rhythms apart. |

Open Gallery → **Devices** to see them.

## Permission

`ConsentPanel` takes your check box, what happens without the permission and with it, and an optional button for another way. Use it when a later action needs the permission and the person should be able to read both sides before they decide. Where one press answers everything, two buttons that say what they do are shorter. Without the tick the panel is calm, because nothing is wrong then. With it, it looks like every other choice that is on. Leave a new permission unchecked, clear it when its scope changes, and check it again before you act.

```csharp
var consent = new CheckBox { Content = "Allow copying to this folder" };
var review = new Button { Content = "Review copy", IsEnabled = false };
consent.Checked += (_, _) => review.IsEnabled = true;
consent.Unchecked += (_, _) => review.IsEnabled = false;
Steps.Children.Add(new ConsentPanel(consent, "No files will be copied.", "Review the destination before copying."));
Steps.Children.Add(review);
```

## States and explanations

`StateLabel` shows a short word, a symbol and a colour. It takes no keyboard focus. Give it a symbol name when the usual one says something else, for example `new StateLabel("Read-only copy", State.Inactive, "lock")`. Use a `Notice` for an explanation or for what to do next.

`ContextHelp.Set(element, text)` explains an element to the pointer, the keyboard and a screen reader. Nothing that the person needs for a decision belongs only there, because it is hidden most of the time.

## Pointer and keyboard focus

JSY Desktop uses WPF keyboard focus visuals for buttons, check boxes, radio buttons, combo boxes and rows. Clicking a control can give it input focus. The navigation outline follows keyboard use and the Windows accessibility setting. The active text editor keeps its caret and border. Selection and the current page have separate cues.

Keep the focus target stable through navigation, refresh and background work. Avoid queuing focus on the first action when a page loads. Preserve an active edit by identity when possible. A later callback must respect any newer user input. When a dialog closes, return to its invoker if it still exists. Keep an accessible keyboard path when the original target disappears.

For a button template of your own use the `JsyKeyboardFocus` style on `FocusVisualStyle` and keep an adorner layer in the window.

## The theme in an application of your own

With `AppStart` the theme, the language and the text size follow the settings by themselves. An application without it does the following.

Apply live choices with `Jsy.Desktop.Theme.Apply(Application.Current.Resources, Appearance.System, Accent.Rust, true)` after importing the Jsy.Desktop namespace. The last argument enables compact spacing. To keep up when Windows changes between light and dark or changes its contrast theme, call this once at startup instead:

```csharp
Theme.Follow(Application.Current.Resources);
```

Later calls to `Theme.Apply` still set the person's own choice, and that choice is then kept current. `Theme.Unfollow` stops it.

`Symbol.Exists(name)` tells you whether a symbol name is valid. An unknown name draws the information symbol. The application owns workflow, navigation and storage. Notices distinguish Information, Verified, Warning, Failure, Partial, Cancelled and Unknown. Supply the actual outcome and next step in the message.

### Standard controls and the theme

These standard WPF controls take their colours from the theme. Your application needs no change for it, and the keys work as WPF defines them.

- Buttons, toggle buttons, repeat buttons and links.
- Text boxes, password boxes and rich text boxes, together with the menu WPF adds for cut, copy and paste.
- Check boxes, radio buttons, combo boxes, list boxes, trees, tabs, sliders, calendars and date pickers.
- Menu bars, context menus, tooltips and status bars.
- Scroll bars and the corner between two of them, splitters, expanders, group boxes, labels, separators and progress bars.

A password box has a button that shows its text while it is needed. Switch it off for one box with `PasswordReveal.SetIsOffered(box, false)`.

Some controls keep a light WPF look in the dark theme: list views, data grids, tool bars and document viewers. `RecordList` takes the place of the first two. The title bar of a window with the style `JsyWindow` has the colour of the theme.

## Use the look

`Values.json` in the library holds every colour, size, corner and distance, and `python3 tests/values.py` compares the controls with it. Your application uses the same values by name. The names follow the theme when you use them with `DynamicResource` or `SetResourceReference`.

| For | Names |
| --- | --- |
| Text | The styles `TitleText` 28, `HeadingText` 22, `LeadText` 18, `BodyText` 16, `SectionText` 16 for a heading in a panel, and `SmallText` 14. They have no margins. `Words` makes them in code |
| Buttons | Without a style the second button: light with a pale line, and in dark a soft fill. `Primary` for the one main action of a page or a dialog, `Danger` for what cannot be undone, which stays red behind an open panel, `Quiet` for words or a symbol alone, and `Link` for a small one in line with text |
| Pages | The style `PageTabs` for a `TabControl` that fills the window. `Theme.SetCount(tab, "5")` shows a small number after the words of a tab |
| Surfaces | `surface-soft` for the ground, `canvas` for the sheet, `raised` for a menu, `accent-soft` for a chosen row, `surface` for a part that stands out from its ground |
| Found words, diagrams | `mark` with the words in `on-mark`, and `data-1` to `data-6` |
| Words and lines | `text`, `text-muted`, `accent`, `on-accent`, `border`, `border-strong`, `focus`, `disabled` |
| A second button | `button` for its fill and `button-line` for the line of 1 around it. Take both, because in light the fill is as white as the page. `button-hover`, `button-pressed` and `button-off` are for its states, and one that is off has no line. They are for a control of your own that a person presses like a button |
| States | `info`, `positive`, `warning` and `negative`, each also with `-soft` as its surface |
| Distances | `space-4`, `space-8`, `space-12`, `space-16`, `space-24`, `space-32` and `space-40` as numbers |
| Sizes that follow compact or regular | `target` for a control, `row` for a row, `gap`, `inset` and `inline`, `section` between the parts of a page, `sheet` from the work to its edge |
| Corners | `corner-small`, `corner-control` and `corner-panel` |

- **One light sheet.** Header, tabs and side panels stand on the soft ground, and the page lies on one light sheet. `AppShell` does this. In a window of your own put the page into a `Sheet` when something stands on the ground above it.
- **A strong line means that something can be typed or chosen.** Inside it plain words stand at the start. A button has strong words in the middle and in light a paler line around them. A group has a ground and no line. A small label that nobody can press, such as "Default" beside a name or a key of a shortcut, is lower than a button, with small plain words and the palest line. Contrast shows a line around all of them, because it has no soft colours.
- **A style of your own for a button** that builds on the usual one and changes its `Background` sets its `BorderBrush` too, or the pale line of the second button stays around it.
- **One main button** stands on a page or in a dialog, for what the person came to do. With two of them the person has to find out which one goes on. While the list of a `ListPage` is empty and its `EmptyPage` offers the main button, the one above the list looks like a usual one. The same happens to the page behind an open panel. `Pictures` names every window that shows two.
- **A group** is for the one thing that a part is about, such as a `PanelLine` with `IsBoxed`. A list needs none: a heading, distance and the lines between its rows are enough. Never put a group into another one. The ground of a group of your own is `Theme.Group`, soft on the sheet and light in a panel: `Background="{Binding Path=(j:Theme.Group), RelativeSource={RelativeSource Self}}"`.
- **A style of your own** begins with `BasedOn`, for example `BasedOn="{StaticResource {x:Type Button}}"`. The styles here say all that their control needs. For a control without one, WPF reads the looks of Windows for all its controls, and in the first window that costs about a tenth of a second.
- **The first window** shows sooner when it makes only what it shows. Make a panel or a form when somebody opens it, and a page in the function that you give to `AddPage`.
- **Buttons in a list.** What every row offers is `Look.Quiet` or stands in the "⋯" menu, also "Delete". A quiet button gets its field under the pointer and with the keyboard, so a list stays calm. Only the row that needs the person gets the usual button. A red button in every row warns nobody any more: ask before something is gone for good.
- **Lists below each other** get the same columns with the same widths, so that numbers and times stand on one line.
- **App colour.** Choose one `Accent` per application. Rust is the default.
- **Wrong input.** `Theme.SetIsInvalid(field, true)` draws a text, password or choice field as wrong. Say what is wrong in words below it.
- **Switched off** is grey and not faded. A part of your own with a fixed colour inside a button keeps that colour, so let it take the colour of the button.
- **Contrast** in `Appearance` shows black, white and yellow. When Windows has a contrast theme switched on, its colours are used in every appearance.
- **Other languages.** The parts speak English and Romanian, and so does the menu of a text box. `Lang.Use("ro")` changes the language, and `Lang.Add` adds another one or replaces a word. `Lang.Replaced` lists the words that gave way. With `AppStart` the person chooses in the settings and the window follows at once.

## Test an application

The package [JSY.Desktop.Testing](JSY.Desktop.Testing/README.md) uses a window as a person does, with keys, the pointer and what a screen reader hears. `OpenedOutside` hears what `Outside` would open, so a test opens no browser. It photographs every screen in light, dark, contrast, narrow and with large text, and names words that are cut off. A mistake in the code, such as a control that a `Job` reads in its own thread, fails the check, although a person only reads that something did not work. The application writes it into its log. [Names.md](Names.md) lists all parts of the library on one page.
