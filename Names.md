# JSY Desktop 1.0.0: parts and names

Everything is in the namespace `Jsy.Desktop` and made for code. [Guide.md](Guide.md) has complete examples and says which part fits which task. The Gallery shows every part in use.

**An application has no sizes, distances, colours or styles of its own.** It gives the parts words and puts them into a `Stack`. What is missing belongs into this library.

## Window

| Name | What it does |
| --- | --- |
| `AppStart.Run(options, arguments, app => new MainWindow(app))` | The whole start: one instance, settings, language, look, errors in words. `Begin` does it for an App.xaml of your own. `Speak(options)` only loads words and language, for a start that ends without a window |
| `AppOptions(name)` | `Look`, `Accent`, `Compact`, `LanguageCode`, `Words`, `Version`, `OnlyOne`, `RemembersPlace`, `DataFolder`, `ShowError` |
| `AppStarted` | `Data`, `Files`, `Opened` (files from a second start), and the choices `Look`, `Accent`, `Compact`, `TextSize`, `LanguageCode`, `RemembersPlace`: setting one applies and saves it |
| `AppData` | `Get`, `Set`, `Save`, `Log`, `Folder`, `LogFile`. In the folder `Data` beside the program. `ProgramFolder` is the folder of the program and `AppFolder` the one of the files that it brings along, which is `App` in a portable application. The file `start.cache` there only makes the next start faster |
| `AppShell(name)` | `AddPage`, `Page`, `SetCommands(settings, own)` for the buttons in the title bar with Settings and Help at their end, `OpenSettings`, `Header`, `Open`, `Show`, `ClosePanel`, `ClosePanels` of every page, `Tell`, `Ask`, `Jobs`, `Commands`, `Front`, `TakeFiles`, `TakeContent`, `Help`, `ShowHelp`, `Place` |
| `AppPage` | What `AddPage` returns: `Name`, `Count`, `IsHidden`, `Notices`, `Refresh`, `Commands`, `HelpSubject`, `Opened` |
| `AppHeader` | `Context` for what is open, in a row of its own when the window is narrow, `Keys` for a padlock. `SetCommands` for a window of your own without `AppShell` |
| `KeyButton(keys, unlock)` | The padlock: "Locked", or "Keys open until 18:30". The pages stay readable meanwhile. `KeyTime` holds the time |
| `Command(words, action, glyph, keys)` | `Off` with the reason, `IsHidden`, `IsDanger`, `IsDeliberate` when a press trusts somebody (Enter in a field then does not press it), `IsBusy`, `Button(Look.Main)`, `SymbolButton()`. The action can be asynchronous. An error reaches the person where the button is. Inside it `Command.Tell(outcome, words)` says a result there and `Command.Copy(text, said, time)` copies |
| `Lang` | `Use`, `Add`, `Say`, `Count` (plural forms), `Size`, `Percent`, `Date`, `When(time, alone)`, `Duration`, `FromNow`, `Offered` (the languages in which the application added words), `Differences`, `Unknown`, `Replaced` (words of the library that yours took the place of). English and Romanian are there. `{jsy:Say 'key'}` in XAML. In a template `j:Say.Name="key"` names a control |
| `Theme` | `Follow`, `Apply`, `TextSize`, `SetIsInvalid`, `SetCount` |
| `Outside` | Opens what belongs to Windows: `Folder`, `Mark` (a file in its folder), `Document`, `Web`, `Mail`, `WindowsPage`, `Program`, `Terminal`. In a `Command` an error reaches the person |
| `Refresher(part, look)` | Looks again and shows it while the part is open: `When` an event comes, `Every` time, `WhenDevicesChange`, `WhenActivated`. `Again()` asks for a look, `Look()` waits for it |
| `StartWithWindows(name)` | `State` is `Off`, `On`, `Elsewhere` for another copy or a missing drive, or `Refused` in Windows itself. After a move of the folder the entry follows at the next start. `TurnOn`, `TurnOff`. `SettingsPage.StartsWithWindows(app, detail)` is the switch for it |

Keys that every window has: Ctrl+K or Ctrl+F search, F1 help, F5 refresh, F6 next area, Ctrl+1 to Ctrl+9 pages, Ctrl+Shift+P finds a command, Escape leaves a panel, Enter in a field presses the last button of the panel unless it is red.

## Pages

| Name | What it does |
| --- | --- |
| `ListPage(list)` | `Tools`, `Filters`, `Notices`, `Content`, `Selection`, `Foot`, `FootAction` |
| `ContentPage(main, aside)` | Sections from the top left, two columns from 900 on. In a wide window both grow, and words stay easy to read. `Tools`, `Notices`, `Show`, `FillsWidth` for a table or two files that need all the room |
| `TaskPage(content)` with `PageTitle(title, lead)` | One task in the middle |
| `EmptyPage(glyph, title, text, buttons)` | Nothing there yet. `IsRunning` while you look |
| `ResultHeader` | The answer on top of a page: `Show(answer, sentence, why, next, other, note, facts)`, up to three `Facts` whose parts must not be mixed up, `Run(doing)`, `IsSmall` for one line above a list. `Answer`: `Unknown`, `Running`, `Yes`, `Partly`, `No`, `Outdated`, `NeedsYou` (the triangle of a row that waits for the person) |
| `Guide(finish)` | Creating or installing in steps: `AddStep(name, content, check)`, `Step`, `Later`, `PutInto(panel)`. A step has `Summary`, `IsHidden`, `Opened`, `NoReturn` (a sentence before the point without a way back) and `NextWords`. For work that a person follows: `StepsAbove`, `HasSummary = false` when the last page is the result, `IsDanger` for a red button in one step, `IsDeliberate` when going on trusts somebody, `GoesOnByItself` with `guide.GoOn()` for one that works or waits, and its own `Command` such as "Stop writing" |
| `SettingsPage(app)` | `AddAppearance()` adds the section that every application has: look, colour, text size, and the language when the application has its own words in more than one. Lines of yours that belong there go into its brackets, for example `SettingsPage.Compact(app)`. `Add(title, lines)` adds any other section. Ready lines: `OpenWith`, `Place`, `Kept`, and `About` as the last one. Your own: `SettingLine.Switch`, `SettingLine.Choose` with `Later`, `IsByHand`, `Reset`. With a `set` that returns a `Task` the line waits, says a refusal and goes back. The name of a button goes on with the title of its line, "Open, Licence", unless it has one of its own. `Messages(app, detail)` is the switch for messages of Windows, `StartsWithWindows(app, detail)` the one that starts the application with Windows |
| `OpenWith(name, endings)` | Puts a portable application into the menu "Open with" of Windows and takes it out again. `State` is `Off`, `On` or `Elsewhere` for another copy or a missing drive. After a move of the folder the entry follows at the next start. `SettingsPage.OpenWith(app, "pdf")` is the line for it |
| `shell.Help = () => new HelpSubjects()` | F1 and `shell.ShowHelp(subject)` open the subject of the open panel or page. The texts are files `Help/en/keys.md`, also with sources, a timeline, tables and links to documents in `Files` |
| `AboutPage(app)` | Version, Windows, processor and licences. `Add`, `AddLicence`, `Text` |
| `CommandSearch.Open(shell)` | Ctrl+Shift+P finds every command |
| `Motion` | `Slide`, `Fade`, `IsOn`. Pages, panels and messages use it already |

## List

| Name | What it does |
| --- | --- |
| `RecordList<T>(name, id, title)` | `AddColumn`, `AddText`, `AddNumber`, `AddChoice`, `AddActions`, `AddStep`, `Step(record)`, `AddMenu`, `Hint`, `SetItems(all, shows)`, `Update`, `Chosen`, `Activated`, `ChosenId`, `CanTick`, `Ticked`, `TickedAway`, `SetTicked`, `SelectionBar(count => …, commands)`, `Empty`, `Sort`, `Sorted`, `GroupBy`, `IsSmall`, `MaxRows` |
| `RecordColumn<T>` | What an `Add…` returns: `Width`, `FitTo`, `HideBelow`, `StackBelow` (the value goes into a line of its own in the row), `Help`, `SortBy`, `Key` |
| `RowAction<T>(glyph, words, run)` | For `AddActions`: a symbol at the same place in every row. `Off` with the reason, `Shows` |
| `NextStep(words, run, off)` | What `AddStep` returns for a record: one button in its row. `Look` (`Quiet` for what every row offers), and `NextStep.None(words)` for a text without a button |
| `RecordTitle(glyph, title, detail)` | The first cell: `Mark`, `Detail`, `SetLink`, or an element of yours in the second line |
| `RowState` | A state with a second line, or progress with a button to stop. `Follow(job, "Saving")` |
| `SelectionBar`, from `list.SelectionBar(…)` | The line of the ticked records: how many, how many of them are hidden, show only these, clear, and what can be done with them. It goes into `ListPage.Selection` |
| `SearchField(hint)` | Escape clears first. `Finds(texts)` ignores capitals and accents |
| `NaturalOrder.Comparer` | "disk 2" before "disk 10" |

## Choosing

| Name | What it does |
| --- | --- |
| `PathField(label, PathMode, purpose, kind)` | A path to type, drop or pick, checked at once. `Value`, `Values`, `Check()`, `IsGood`, `Checked`, `Needs`, `IsWritten`, `MayBeNew`, `MayReplace`, `IsOptional`, `UsualName`, `PickTitle`, `Limit`, `TakesContent` with `Contents`, `KeepsEarlier` and `Earlier` for the choice before, `Help`, `Error`, `Good` |
| `TakenFile` | A dropped file: `Name`, `Path` or nothing, `Size`, `Open()`, `IsInMemory`, `Problem`. From a mail program or a ZIP folder it is only in memory |
| `FileChoice` | `OpenFile`, `OpenFiles`, `OpenFolder`, `SaveFile` for one kind or for several in one window, `LastFolder`, `Remember` |
| `FileKind(words, endings)` | Which files are meant |
| `FilterBar(filters)`, `FilterBar.OneOf(filters)` | Filters with counts: several, or one choice of a few. `On`, `IsFiltering`, `Refresh()`, `Clear()`, `Changed` |
| `Filter(words, count, state)` | One filter. `IsOn`, `Count` |
| `ListPage.Show(ListState, words, retry, details)` | How the list is. `Filters` holds the bar |
| `EmptyPage.Details` | The exact words of an error behind "Show details" |
| `Picker<T>(hint)` | A drop-down with details. `Options`, `Source`, `Other`, `Chosen`, `Choose(value)`, `Clear()`, `Changed`, `IsLoading` |
| `Option<T>(value, title)` | `Glyph`, `Detail`, `State`, `StateWords`, `Off` |
| `ContentPicker(name, root, read)` | Files and folders inside something. `Ticked`, `Summary`, `TickedChanged`, `Activated`, `CanTick`, `Folder`, `Below`, `Refresh()`, `ReadFolder` |
| `ContentEntry(path, name, isFolder, size, date, files, note, glyph)` | One file or folder in it. The note is a word that helps to decide, such as "Changed since" |

## Panel

| Name | What it does |
| --- | --- |
| `SidePanel` | `Title`, `Detail`, `Status`, `Menu`, `Body`, `FillsHeight`, `Notices`, `SetCommands`, `SetButtons`, `Previous`, `IsWide`, `HelpSubject`, `Closing`, `Closed` |
| `ConfirmPanel(question, verb, message)` | `Goes`, `Stays`, `Backup`, `NotShown(hidden, all)` for ticked records that a search hides, `Type` (the name has to be typed), `Tick`, `With` for a part of your own without a password, `IsDeliberate`, `CancelText` for your own words on the button that changes nothing. Open it with `await shell.Ask(panel)` |
| `PanelLayout` | A list with panels in a window of your own |
| `Sheet` | The light sheet under a page, in a window of your own. `AppShell` has one |

The panel is 400 wide, the person can drag its edge, and below 900 it covers the list. Work that a panel started goes on when it closes. One button stops the work, in the open panel, otherwise in the row.

## In a panel or page

| Name | What it does |
| --- | --- |
| `Stack(parts)`, `Cluster(parts)`, `Ends(start, end)` | Below each other, beside each other, at both ends of a row. The distances are right by themselves. `Gap.Tight`, `Usual`, `Wide` |
| `Words` | `Title`, `Heading`, `Section`, `Lead`, `Body`, `Small`, and `Font` for a drawing of your own |
| `Fact(name, value)` | `CanCopy`, `State`, `SetButtons` |
| `FactGrid(facts)` | Short facts in columns of one width, as many as fit. `Least` is the narrowest one |
| `ActionCards(ways)` | A few ways that begin at once, each a `LineButton` made from a command |
| `PanelLine(glyph, title, detail, end)` | `DetailState` says a state in the second line, `IsBoxed` for the one thing a form is about, `new PanelLine(tick, end, field)` with a tick box |
| `LineButton(glyph, title, detail, end)`, `LineButton(command, detail, end)` | The same as one button that leads somewhere, or that does what a command does |
| `LineDisclosure(glyph, title, detail, content, end)` | The same, and the explanation unfolds below it |
| `Disclosure(show, hide, content)` | Content on request |
| `Summary(title, () => words, fields)` | One line with the chosen values and Change |
| `Choice` | `Tick` and `Switch`, also with `changed` or with `get` and `set` (a `set` that returns a `Task` can refuse), `Refresh`, `Pick`, `Card`, `With` (a field while it is chosen), `Group`, `Cards`, `Explain` |
| `Shown` | Which parts show now: `When(part, condition)`, `Place(which, make)`, `Follows(fields)`, `Refresh()` |
| `Meter(share, text)` | `More` for what comes, below zero for what can be freed, `IsTooMuch` |
| `Route(from, to)` | Two ends with the state between them. `State`, `Text`, `Follow(job, "Copying")` |
| `Timeline(points)` with `TimelinePoint(state, title, time, detail, end)` | The time stands above the title. `State.Normal` has a ring and no sign. `IsAhead` for what still comes, `More` for a text with links |
| `QrFrame(squares, caption, value)` | A code for a phone, black on white in every look, with the value to copy |
| `NumberedPicture(picture, name, wide, places)` | A picture with numbers and the same numbers with words beside it. The picture is a photograph or a `LookDrawing` |
| `LookDrawing(width, height)` | A line drawing in the colours of the look: `Fill`, `Line`, `Text` |
| `LightSign(rhythm, colour)` | The light of a device and how it blinks, for `Choice.Card(group, picture, text, detail)`. The strip below it says the same when nothing moves |
| `PaperCode(sheet, code)` | A recovery code in large groups: `Show`, print and copy. It stays out of screen pictures while it shows. `ShowFor`, `CanCopy`, `Used`, `Hide()`, `Paper()` |
| `PaperCodeField(label, groups, size)` | The other side: a box for each group, and the wrong one is marked. `IsGroupGood`, `Signs`, `IsComplete`, `Take()`, `Wrong()` |
| `Instructions` | Numbered steps for something done elsewhere: `Add(words, detail, copy, what)` |
| `Form(fields)` | `Check(field, wrong, good)`, `CheckLater` for what has to be right, `TellLater` for what only informs, `Submit(words, run)` gives the main button, `Error`, `IsChanged`, `Keep(page)`, `Forget()`. Closing it early clears the secrets and the page says "Unfinished" |
| `SecretField(label, SecretMode)` | `Enter`, `New` with its strength, `Repeat`. `Take()`, `Wrong()`, `Keys`, `Of`, `Least`, `CanMake`. `Secret` is wiped after `using`. `Take()` comes before the panel closes, later it throws |
| `KeyTime` | Keys that stay open for a while: `Open(time)`, `Lock()`, `IsOpen`, `Until` |
| `IdleLock.Watch(window, time, lock)` | Locks when nobody uses the application, with Windows and before sleep. `Use` (`Application`, `Computer`), `WindowsLocks`, `WindowsUnlocks` |
| `SafeClipboard.Copy(text, time)` | Past the clipboard history, and taken back after the time |
| `NumberField(label, least, most, unit)` | `Value`, limits, `Step`, `Decimals` |
| `DateField(label)` | `Value`, `Least`, `Most`, `Start`, `IsOptional`, `OfferDays`, `OfferMonths`, `OfferYears`, `Offer(words, from)` |
| `DeviceChoice(wait, removed)` | Cards and drives that are plugged in: `Show(devices)` on every change, `Chosen`, `Changed`. It chooses only what was just plugged in. `Device` has `Blocked` with the reason |
| `ListEditor(label, check)` | Several short values, or tick boxes for known values: `Values` |
| `Field(label, input, help)` | `Error` takes the place of the help, `Good` says with a green sign what is right |
| `FieldPair(first, second, threshold, leftWeight)` | Two short fields that are read together, on one line while there is room |
| `Fields` | `OnEnter(field, command)`, `Focus(field, text)`, `BringIntoView(part)` |
| `SplitButton(main, others, look)` | One frame with the usual action and, behind its arrow, the other ways to do it. `Pair(main, second)` has one other action in place of the menu. `Main`, `SideName` |
| `StateLabel`, `CopyButton`, `MenuButton`, `DropArea`, `ContextHelp`, `ValueComparison`, `ConsentPanel` | As the guide explains |

## Work and results

| Name | What it does |
| --- | --- |
| `Job(title, async (job, stop) => …)` | `StopWords`, `StopEffect`, `StopLaterWords`, `StopLater`, `StopsLater`, `DoneWords`, `StoppedWords`, `Records`, `AnswerWithin`, `CanRetry`, `Continue`. Inside: `AddStep` (its `StoppedWords` say what becomes of a step that broke off), `Report(done, total, unit)`, `WaitFor(there, stop, hints)` for something outside the PC, `StopHereIfAsked` between two parts, `Say`, `Write`, `EndAs`. It runs beside the window and touches no control |
| `JobList` | `shell.Jobs`: `Start`, `Find(record)`, `IsHeld(record)`, `Active`, `StopAll`, `StateChanged` |
| `JobView(job)` | Steps, amount, time left, result, Try again and log. `StopButton()` and `StopLaterButton()` for the panel. `SaysState` off when the page already says "Not finished" |
| `NoticeBar` | `Tell`, `Add`, `Clear`. Every page and panel has one as `Notices`. `IHasNotices` for your own kind of page |
| `Notice` | `Outcome`, `Title`, `Message`, `Action`, `OtherAction`, `Details`, `Lasts`, `IsRunning`, `CanDismiss` |
| `BusyButton`, `StepList`, `ProgressStep`, `OutputText` | For a wait or a program without a `Job` |
| `LogView(job)` | A long log: find, only problems, copy, save, `LineLimit` |
| `SupportFile` | A file for whoever helps, shown first: `Add`, `AddFile`, `LeaveOut`, `Open(shell)` |
| `AdministratorStep` | `Run(words, program, request, done, jobs)` for a program with the rights of an administrator, `Ask(words, question)` for a question of Windows |
| `AdministratorProgram(path, sha256)` | Checks that program, starts it and talks to it: `Connect(window, only)`, then `Ask(request, report, stop)` with bytes. `Serve(args, work, idle)` is its own end, `Starter` lets a test start it without the question of Windows. In the package `JSY.Desktop.Administrator`, which the program with the rights uses alone |
| `AdministratorException` | `Fault`: `Declined`, `Missing`, `Changed`, `NotAlone`, `Silent` and `Ended` when nothing was done, `Lost` when nobody knows, `Failed` with the words of the program |
| `NativeFiles.OnlyFromWindows()` | Windows then takes no foreign DLL that lies beside the program. `AppStart.Run` and `Serve` do it by themselves, so only a program without both calls it |
| `TraySign(name, null, commands)` | Beside the clock, for an application that goes on without its window: `shell.Sign`, `shell.Quit()`, `Words`, `State`. With the argument `AppStart.Quietly` it starts without the window |
| `WindowsMessages(name)` | A message of Windows while the application is closed: `Show(new WindowsMessage(about, title, text, whileLocked, destination))`, `TakeBack(about)`, `State`, `TurnOn`, `TurnOff`. After a move of the folder the entry follows at the next start. A press brings `AppStarted.Destination` or `DestinationAsked` |
| `new Question(title, message, answers).Ask()` | A small window that comes to the front for another program and leaves it the keyboard. `Safe`, `Within` with `TimeWords`, `Part`, `Secret` with `Check` for an answer that needs a password, `IsDeliberate` when Enter in it must not answer |

## Keys and certificates

| Name | What it does |
| --- | --- |
| `Fingerprint(kind, value)` | Whole or short, copy, compare with a pasted one. `MustCompare` when that is the whole job, `ExpectedKind` for your own name of the other one. `Fingerprint.Short(value)` for a list |
| `FingerprintComparison(firstKind, first, secondKind, second)` | The groups that differ are marked in both, unless nothing fits |
| `Validity(from, until)` | A bar with "12 days left". `IsSmall`, `SoonBefore`, `Validity.Of`, `Validity.Say`. `Validity.Today` holds the date still for samples |
| `TrustChain(links)` | Root to certificate. `TrustedBy`, and the first broken link says why |
| `Fact` with `IsSecret` | Shows on request, hides by itself, and stays out of screen pictures while it shows. `ShowFor`, `Show()` right after the password was typed, `Hide()` |

## Styles and values by name

Text: `TitleText`, `HeadingText`, `LeadText`, `BodyText`, `SectionText`, `SmallText`. Buttons: `Primary`, `Danger`, `Quiet`, `Link`, and without a style the second button, light with a pale line and soft in dark. The ground of a group: `Theme.Group`. Pages: `PageTabs`. Colours, distances and corners are listed in the guide under “Use the look”. `Symbol.Names` has all symbols.

## Start a new application

`dotnet new install JSY.Desktop.Templates`, then `dotnet new jsy-desktop -n FolderGuard --title "Folder Guard"`.

## Tests

The package `JSY.Desktop.Testing` uses a window with real keys, the pointer, the wheel and a screen reader (`TestWindow`), presses a button (`Invoke`) or turns a switch (`Toggle`) as a screen reader does, drops files with and without a path, and photographs every screen in light, dark, contrast, narrow and with large text, and chosen ones in every colour (`Pictures`). `OpenedOutside` hears what `Outside` would open. It names words that are cut off. `Pictures.Widths` gives every screen every width and finds a layout that never comes to rest, where the window would hang. `InventedDrives` gives a `PathField` the drives and folders of an invented computer.
