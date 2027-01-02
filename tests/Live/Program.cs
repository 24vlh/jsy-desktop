using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Jsy.Desktop;

/// <summary>Controls that change in place keep their elements, focus and position, and report what changed.</summary>
internal static partial class LiveChecks
{
    private static Application app = null!;

    [STAThread]
    private static int Main(string[] arguments)
    {
        if (arguments is ["--other", var file]) return Other(file);
        if (arguments.Contains(Rights)) return Helper(arguments);
        if (arguments.FirstOrDefault(argument => argument.StartsWith(BesideIn, StringComparison.Ordinal)) is { } folder) return Beside(folder[BesideIn.Length..], arguments);
        EveryScale.See();
        app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(Theme.Resources());
        Theme.Apply(app.Resources, Appearance.Light);
        (string Name, Action Run)[] checks =
        [
            ("Status changes in place", Status), ("A step moves through every state", Step), ("A step can be stopped once", StopStep), ("Steps are added and changed by key", Steps),
            ("The keyboard shows where it is", KeyboardOutline),
            ("A field explains and reports", Fields), ("A path field picks and reports", Paths), ("A search field clears in two stages", Searches),
            ("A log follows its end and finds lines", LogFollows), ("A log of 100,000 lines stays fast", LogSpeed), ("Output keeps its last lines", OutputLimit), ("Many lines of output need few pictures", OutputFlood),
            ("A secret value hides again", SecretFact), ("A step says how much is done", StepAmount), ("Fingerprints are compared", Fingerprints), ("Comparing a fingerprint is the whole job", FingerprintToCompare), ("Nothing in common needs no marks", NothingInCommon),
            ("Validity changes when a limit passes", Validities), ("A chain names its first broken link", TrustChains), ("A support file leaves out what is private", SupportFiles),
            ("Windows is asked for permission", AdministratorAsks), ("A program with permission answers", AdministratorTalks), ("One permission is for one request", AdministratorForOne), ("A program with permission ends in many ways", AdministratorEnds), ("A No to Windows is calm", AdministratorInAWindow),
            ("Output keeps its end in view", Output), ("An empty page offers what to do", EmptyPages), ("A title shows its mark and both second lines", Titles),
            ("Notices announce changes", Notices),
            ("Notices give focus back", NoticeFocus), ("A dismissed notice leads back into the window", NoticeOnPage), ("Busy buttons ignore every press", Busy),
            ("Other controls have names and announcements", Names), ("Combo boxes show the chosen member", ComboText), ("The wheel over a closed choice moves the page", WheelOverChoice),
            ("Controls follow the dark theme", DarkParts), ("Choices line up with their words and show focus", Choices),
            ("Menus follow the theme", Menus), ("Menu bars follow the theme", MenuBars),
            ("The menu of a text box follows the theme", TextMenus), ("Sliders follow the theme", Sliders),
            ("The corner between two scroll bars follows the theme", ScrollCorner), ("Other standard controls follow the theme", StandardParts),
            ("Symbol names can be checked", Symbols), ("An empty symbol draws nothing", NextVersion.NoSign), ("A first run speaks of no last answer", NextVersion.FirstRun), ("A fixed clock keeps the words for a time", NextVersion.FixedClock), ("A covered window shows its widths after a row was pressed", NextVersion.RowUnderAnother),
            ("A narrow list keeps the words of its names whole", NextVersion.WholeWords), ("A name below the row stands on the first line", NextVersion.FirstLine), ("A reason comes into view once", NextVersion.ReasonInView), ("The bar of a question grows with large text", NextVersion.LargeBar),
            ("Colours and sizes fit Values.json", Look), ("Tabs show the chosen one", Tabs), ("A password can be shown", ShownPassword),
            ("The menu of a text box can have own words", OwnWords), ("The button with three dots opens its menu", Dots),
            ("A row shows progress and can be stopped", RowStates), ("Files can be dropped", Drops),
            ("A side panel opens beside the list", Panels), ("A side panel covers the list in a narrow window", NarrowPanels),
            ("A side panel can refuse to close", PanelQuestions), ("A wide side panel keeps its lines short", WidePanels), ("Closing a panel leads to the visible list", PanelsAndTabs), ("A list makes only visible rows", BigList),
            ("A list works with keys and pointer", ListKeys), ("A held key chooses one row", HeldKey), ("A list keeps its place when records change", ListChanges), ("Amounts end at one edge", NumbersInColumns), ("A name is never cut", WholeNames), ("A narrow list with one column shows no name above it", NarrowNames),
            ("A list is read by name and state", ListReading),
            ("Hidden records keep their ticks", HiddenTicks), ("Hidden records are a warning before they go", HiddenWarning), ("A hidden record stays chosen", HiddenChoice), ("The list shows only the ticked records", OnlyTheTicked), ("The line of the ticked records", TheLineOfTicks), ("The line of ticks at every size", TheLineAtEverySize), ("The line of ticks in the lowest window", TheLineInTheLowestWindow),
            ("Every way of ticking a box is heard", ChoicesAreHeard),
            ("A switch shows what counts", ChoicesShowWhatCounts),
            ("A choice that hears only the click is found", DeafChoices),
            ("What changes is looked at once more", LooksOnceMore), ("A panel is up to date while it is open", LooksWhileOpen), ("The clock looks while somebody is there", LooksByTheClock),
            ("An error is never lost", ErrorsAreNotLost), ("A check hears an error that nobody waited for", ChecksHearLostErrors),
            ("The window finds the files of the start", FilesOfTheStart), ("A new device is noticed beside the clock", LooksForDevices),
            ("New content in a panel does not reach a button", PanelFocus), ("Parts stand below each other without numbers", Stacks), ("Two ends of a row", RowEnds),
            ("A fact can be copied", Facts), ("Lines in a panel", PanelLines), ("A line with its own field or in a box", ChosenLines), ("Choices explain themselves", ChoiceWords), ("A switch is on or off", Switches), ("A link button is in line with the text", Links), ("Long words on a control go on in the next line", LongWords), ("A panel opens at its top", PanelOpensAtTop), ("An empty list scrolls without room", EmptyListScrolls), ("A window has one main button", OneMainButton), ("A scroll bar takes no room", BarTakesNoRoom), ("A panel is measured where it stands", PanelHasArrived), ("A step that broke off says so", BrokenOff), ("A check takes the steps of a picture", StepsInACheck),
            ("Content shows on request", Disclosures), ("The header of a window becomes short", Headers), ("What is open stays readable", OpenStaysReadable), ("The page around a list", ListPages), ("One task in the middle", TaskPages), ("The title of a page has the icon", PageTitles),
            ("How full something is", Meters),
            ("A new file can be of several kinds", SaveInOneOfSeveralKinds), ("The work lies on one sheet", GroundAndSheet), ("The second button is light with a pale line, and soft in dark", SecondButtons),
            ("Two main buttons in a window are found", RivalsAreFound), ("The tools step back before an empty list", ToolsStepBack), ("The main button of a row steps back behind a panel", RowsStepBack), ("A quiet button has its field with the keyboard", QuietFieldWithKeyboard), ("A step in a row is never red", StepsHaveTheirLook), ("A picture says what can be pressed in it", PressedInPictures),
            ("A window makes its pages when they open", ShellPages), ("Every page keeps its panel", ShellPanels), ("One thing stands in place of the pages", ShellFront), ("Keys work everywhere in a window", ShellKeys),
            ("A command follows its buttons", Commands), ("An error reaches the person", CommandErrors), ("A row says what is true when its work ends", RowsAfterTheJob), ("The chosen one comes first", ChosenFirst), ("The open folder is said whole", PathSaidWhole), ("What unfolds comes into view", UnfoldedInView), ("What went wrong comes into view", RefusedInView), ("An amount is said in groups", AmountInGroups), ("A question needs its answer", Questions), ("Running work asks before the window closes", Leaving), ("Work stops and windows close many times", ClosedManyTimes), ("Work stops and windows close at other moments", ClosedAtOtherMoments), ("Work stops and starts many times", StoppedManyTimes), ("A slow computer still gets everything done", SlowPictures),
            ("A window opens where it was", ShellPlace), ("A window opens inside a small screen", LargerThanTheScreen), ("A question fits a low screen", LongQuestion), ("Files can be chosen on a low screen", FilesOnALowScreen), ("A choice below the files stays in reach", ChoiceBelowFiles), ("Page down moves what has only words", OnlyWords), ("The header is the title bar", ShellFrame), ("A tab lights up only under the pointer", TabUnderPointer), ("Work that waits looks different", RowsWait), ("Text has the size of the person", TextSizes), ("Several notices stand in order", NoticeOrder), ("News is read out once", NewsIsSaid), ("A page arrives quietly", PagesArriveQuietly), ("A result leaves by itself", NoticeTime),
            ("Enter presses the main button", EnterKey), ("A press that trusts somebody needs its button", DeliberateButton), ("A hidden button lets the header rest", HiddenInHeader), ("Messages begin at the edge of the page", PageMessages), ("Two announcements at once both arrive", TwoAtOnce),
            ("What opens shows from its beginning", OpensAtItsBeginning), ("A strip is there only with content", StripOnlyWithContent), ("The way back has words of its own", OwnWordsToCancel), ("An input shows with its whole field", WholeFields), ("Three rows show at every size", RowsAtEverySize), ("A picture has the title bar", PictureOfAQuestion), ("A picture has a quiet ground", PictureOnQuietGround),
            ("A code stays after a mistake", CodeStaysAfterAMistake), ("A menu stays in the window", MenuStaysInTheWindow), ("A line to type has even signs", LineToType), ("Addresses and paths in the lines of a list", AddressesInLines), ("A page in a panel keeps one edge", PageInAPanel),
            ("A number and its unit stay together", UnitsStayTogether), ("A step that never ran says so", StepsThatNeverRan), ("A tick stands only at what is done", TicksOnlyForDone),
            ("A path in a text is parted only after its slash", PathsInText), ("A path in the log is read as it is", PathsInTheLog), ("A line to type keeps its words whole", TypedLines), ("A day stays with its month", DaysAndMonths),
            ("A check hears what was said in its moment", HeardInItsMoment), ("A late copy of an announcement counts once", LateCopies), ("A window that speaks at its start is heard", WindowSpeaksAtItsStart), ("A window can close while it speaks", WindowClosesAsItSpeaks), ("The step to a row presses it", RowsArePressed), ("The edges of a window size it", EdgesOfTheWindow), ("The edge of a question in contrast colours", EdgeInContrast),
            ("An application starts quietly beside the clock", StartsQuietly), ("A setting waits for its answer", SettingsThatWait), ("Windows keeps a message of the application", MessagesOfWindows), ("The link of a message leads to its place", LinksLead),
            ("A question is no work", AskingIsNoWork), ("The edge of a panel can be moved", PanelEdge), ("Names follow the language", NamesInLanguages), ("Words have two languages", Words2),
            ("A list is sorted by its column names", ListOrder), ("A list has groups with headings", ListGroups), ("Several rows are ticked at once", ListRanges), ("The menu of a row opens in every way", ListMenus), ("A small list stands in a panel", SmallLists),
            ("A style says all that its control needs", OwnLooks), ("The font comes with the package", FontOfThePackage), ("A first window reads only what it needs", FirstWindow), ("A part that comes while WPF makes a list ends the program", PartIntoTheGap), ("A start makes the lists of WPF before anything runs beside it", StartInOrder), ("The names above a list are made once", NamesMadeOnce), ("The settings offer the languages of the application", OwnLanguages),
            ("A route shows both ends and what is between", Routes), ("A summary opens its fields", Summaries), ("A timeline joins its points", Timelines), ("Choices can be cards", Cards),
            ("A page of sections has one or two columns", Contents), ("A line unfolds its explanation", Unfolding), ("The header of a panel has a state and a menu", PanelHeader),
            ("Pages without room go into a menu", ManyPages),
            ("A form checks what the person leaves", FormLeaving), ("The main button checks everything", FormSubmit), ("A slow check never stops the person", FormSlowCheck), ("An unfinished form is kept", FormUnfinished),
            ("A form checks its paths", FormPaths), ("Secrets are compared, made and copied", SecretFields), ("Wrong passwords and open keys", SecretTries), ("A password that was taken is not missed", TakenSecrets), ("A look that only informs holds nothing back", FormTells), ("A lock closes the panels of every page", PanelsOfEveryPage), ("A closed panel gives no empty password", ClosedSecrets), ("The menu of a row says whose it is", MenuSaysItsRow), ("The button of a menu shows that its command works", MenuShowsItsWork),
            ("An error after its panel closed", ErrorAfterThePanel), ("A page is found under the finger", PageUnderTheFinger), ("A quiet button in contrast", QuietInContrast), ("A slow start shows a sign", SignOfASlowStart), ("Words in XAML", WordsInXaml), ("The application locks itself", IdleLocks), ("Work in other programs keeps it open", IdleElsewhere), ("Several values", ListEditors),
            ("Known values", KnownValues), ("Two fields share a line while there is room", FieldPairs), ("A permission is calm until it is given", Permissions), ("One press does the usual thing, the others are behind the arrow", SplitButtons), ("The choice before comes back", EarlierChoice), ("Symbols in a row do one thing each", SymbolsInRows), ("Values stand below a narrow row", ValuesBelowTheRow), ("The same values stand in line", ValuesInLine), ("Every row has its own answer", AnswerInEveryRow), ("Each of several has two values", TwoValuesForEach), ("Work stops now or after its part", TwoWaysToStop), ("Work can be stopped until it changes something", StopEnds), ("The window forgets its place", PlaceIsKeptOrNot), ("Facts stand in columns", FactsInColumns), ("Cards act at once", CardsThatAct), ("A list changes while somebody works in it", ListThatChanges),
            ("Numbers with limits", NumberFields), ("Dates typed and picked", DateFields), ("What was just plugged in is chosen", Devices), ("A path field checks what it gets", PathChecks), ("A list says how it is", ListStates), ("Several filters can be on", FilterBars), ("One filter of a few", OneFilter), ("A picker works with keys and pointer", PickerKeys), ("A picker looks like every other choice", PickerLook), ("A closed picker shows the whole name", PickerNames),
            ("A picker reads its options", PickerSource), ("Files in a backup are ticked", ContentTicks), ("A question comes from outside", AskedFromOutside),
            ("Typing on does not answer a question", TypedMeanwhile), ("A question leaves the keyboard to other programs", KeepsTheKeyboard), ("A question asks for a password", AskedForSecret), ("A window hides behind its sign", BesideTheClock), ("The padlock says how long the keys are open", Padlock), ("A wrong field opens its summary", FormInSummary), ("Work waits for something outside", Outside), ("A guide has a step without a way back", NoWayBack), ("Codes and pictures have words", CodesAndPictures), ("An answer leads the page", Answers), ("Instructions count their steps", InstructionSteps), ("Settings apply at once and can be reset", SettingPages), ("A guide leads through its steps", GuideSteps),
            ("A code on paper stays out of screen pictures", PaperCodes), ("A code from paper is entered group by group", PaperCodeEntry), ("Files without a path can be dropped", FilesWithoutPath),
            ("An application is in the menu Open with", OpenWithMenu), ("A guide leads through work", GuideForWork), ("A guide comes to rest at every width", GuideWidths), ("A guide beside a scroll bar comes to rest", GuideBesideScrollBar), ("A new step shows from its top", GuideStaysInView), ("A picture on a card can move", MovingPictures),
            ("Help opens for the open task", HelpTexts), ("The help explains a long subject", LongHelp), ("About can be copied", AboutPages), ("About is the last line of the settings", AboutInSettings), ("Commands are found by typing", FindCommands), ("Movement leaves nothing behind", Movement), ("A row has a second line and a link", RowDetails), ("The content of a panel begins at its top", PanelContent), ("A column fits its longest text", FittedColumns), ("A button in a list keeps its size", ButtonCells),
            ("Every row has its next step", StepsInRows), ("A step stays with its record", StepsStayWithTheirRecord), ("A step without room is in the menu", StepsInANarrowList), ("A row can explain itself", RowsExplain),
            ("Settings and Help stand in the header", HeadOfEveryApplication), ("Parts come and go", PartsThatComeAndGo),
            ("A line does what its command does", LinesThatDoSomething), ("Something outside opens", OpensOutside), ("A terminal gets the line as it is", TerminalReadsItsLine), ("An application starts with Windows", StartsTogetherWithWindows), ("Enter and focus in fields", KeysInFields),
            ("A command says what happened", CommandsSayWhatHappened), ("An explanation changes and goes", ExplanationsChange), ("No library loads from beside", NoLibraryFromBeside),
            ("A line of a menu that is off refuses a test", OffInAMenu), ("A mistake in the work fails a check", MistakesInTheWork), ("A mistake in the work is in the log", MistakesInTheLog), ("Words of the library that gave way are named", WordsThatGaveWay),
            ("What is pressed has the words it was made from", WordsOfWhatIsPressed), ("A button in the settings says where it belongs", ButtonsInSettings), ("A short word stays with its hyphen", ShortWordsStayTogether), ("What Windows keeps follows the folder", EntriesFollowTheFolder)
        ];
        // This one changes the Windows setting of the person who runs it, so it has to be asked for.
        if (arguments.Contains("--explorer")) checks = [.. checks, ("A file comes out of a ZIP folder", OutOfAZip), ("The sign comes before the taskbar", SignBeforeTheTaskbar), ("A press on a message opens the closed application", PressedAfterItClosed)];
        // The helper of tests/Helper, as a file. RELEASING.md says what each of them needs.
        if (arguments.FirstOrDefault(argument => argument.StartsWith(WithRights, StringComparison.Ordinal)) is { } given) (realHelper, checks) = (given[WithRights.Length..], [.. checks, ("A helper has the rights of an administrator", RealRights)]);
        if (arguments.FirstOrDefault(argument => argument.StartsWith(WithQuestion, StringComparison.Ordinal)) is { } asking) (realHelper, checks) = (asking[WithQuestion.Length..], [.. checks, ("A No to the question of Windows is calm", RealQuestion)]);
        if (arguments.FirstOrDefault(argument => argument.StartsWith(ChangeScale, StringComparison.Ordinal)) is { } pictures) (scaleFolder, checks) = (pictures[ChangeScale.Length..], [.. checks, ("A window follows another scale", AnotherScale)]);
        if (arguments.Contains("--change-windows-theme")) checks = [.. checks, ("The theme follows Windows", FollowWindows)];
        int failed = Run(arguments, () => Theme.Apply(app.Resources, Appearance.Light), [.. checks.Select(check => (check.Item1, Alone(check.Item2)))]);
        if (OthersInFront.All is { Length: > 0 } others) Console.WriteLine($"Other programs came to the front: {others}.");
        return failed == 0 ? 0 : 1;
    }

    /// <summary>
    /// A check that leaves a window open is wrong, also when everything in it was right. A question stands above all other windows for a minute,
    /// and what the next checks press with the pointer goes to it. Without this the fault shows in a check that has nothing to do with it.
    /// </summary>
    private static Action Alone(Action check) => () =>
    {
        Window[] Shown() => [.. app.Windows.OfType<Window>().Where(window => window.IsVisible)];
        var before = Shown();
        using (var front = new OthersInFront())
        {
            try { check(); }
            catch (Exception error) when (front.Names() is { Length: > 0 } names)
            {
                throw new InvalidOperationException($"{(error is InvalidOperationException ? error.Message : error)} Meanwhile another program came to the front: {names}.", error);
            }
        }
        string left = string.Join(", ", Shown().Except(before).Select(window => $"\"{window.Title}\" with \"{Parts<TextBlock>(window).FirstOrDefault(text => text.IsVisible && text.Text.Length > 0)?.Text}\""));
        Check(left.Length == 0, $"It leaves a window open: {left}.");
    };

    private static TextBlock Text(string value) => new() { Text = value };
    private static object Colour(string key) => app.FindResource(key);

    /// <summary>
    /// The view shows how the job ended. A job changes at once, and its view hears of it a moment later from another thread. On a busy PC a check that waited only for the job looked in between and saw the view before.
    /// </summary>
    private static bool ShowsEnd(DependencyObject view) => Parts<Notice>(view).Any(notice => notice.IsVisible);

    private static void TwoAtOnce()
    {
        StateLabel one = new("One", State.Active), two = new("Two", State.Active);
        foreach (var label in (StateLabel[])[one, two]) AutomationProperties.SetLiveSetting(label, AutomationLiveSetting.Polite);
        using var window = new Fixture(new StackPanel { Children = { one, two } });
        window.Heard();
        for (int i = 1; i <= 8; i++)
        {
            (one.Label, two.Label) = ($"One {i}", $"Two {i}");
            Equal($"One {i}|Two {i}", string.Join('|', window.Heard()), "Both should arrive, each once.");
        }
    }

    private static void Status()
    {
        var label = new StateLabel("Attached", State.Active);
        using var window = new Fixture(new StackPanel { Children = { label } });
        var parts = Parts<FrameworkElement>(label).ToArray();
        label.Label = "Detached";
        label.State = State.Inactive;
        window.Render();
        Check(parts.SequenceEqual(Parts<FrameworkElement>(label)), "The label replaced its elements.");
        Equal("Detached", Parts<TextBlock>(label).Single().Text, "The visible label is wrong.");
        Equal("neverDone", Parts<Symbol>(label).Single().Glyph, "The symbol did not follow the state.");
        Equal(Colour("text"), Parts<TextBlock>(label).Single().Foreground, "Only a caution and an error should colour the words.");
        Equal(Colour("text-muted"), Parts<Symbol>(label).Single().Foreground, "The colour of the symbol did not follow the state.");
        label.SymbolName = "lock";
        Equal("lock", Parts<Symbol>(label).Single().Glyph, "The chosen symbol is missing.");
        var node = window.Find("Detached");
        Equal("Text", node?.Type, "A screen reader cannot read the state.");
        Equal(0, node!.Children.Length, "The state is read twice.");
        Equal(0, window.Heard().Length, "A state was announced without being asked to.");
        AutomationProperties.SetLiveSetting(label, AutomationLiveSetting.Polite);
        label.Label = "Attached";
        label.State = State.Active;
        Equal("Attached", string.Join('|', window.Heard()), "One change should give one announcement.");
    }

    private static void Notices()
    {
        var notice = new Notice { Message = "Ready." };
        var page = new StackPanel { Children = { notice } };
        using var window = new Fixture(page);
        Equal(0, window.Heard().Length, "A notice that arrives with its page should stay quiet.");
        Equal("Group", window.Find("Information · Ready.")?.Type, "The notice cannot be read.");
        double plain = notice.ActualHeight;
        (notice.Outcome, notice.Title, notice.Message) = (Outcome.Failure, "Backup not saved", "The disk is full.");
        Equal("Failed · Backup not saved · The disk is full.", string.Join('|', window.Heard()), "One result should give one announcement.");
        Check(Parts<TextBlock>(notice).Any(text => text is { Text: "Backup not saved", IsVisible: true }), "The title is not visible.");
        notice.Message = "The disk is full.";
        Equal(0, window.Heard().Length, "An unchanged notice was announced.");
        notice.Visibility = Visibility.Collapsed;
        Equal(0, window.Heard().Length, "Hiding a notice was announced.");
        notice.Visibility = Visibility.Visible;
        Equal(1, window.Heard().Length, "A notice that appears should be announced.");
        page.Visibility = Visibility.Collapsed;
        window.Render();
        page.Visibility = Visibility.Visible;
        Equal(0, window.Heard().Length, "Returning to a page announced its old notice.");
        notice.Title = "";
        window.Render();
        Equal(plain, notice.ActualHeight, "A notice without a title should keep its plain height.");
        AutomationProperties.SetName(notice, "Backup result");
        notice.Message = "Saved.";
        Check(window.Find("Backup result") != null, "The notice replaced a name set by the application.");
    }

    private static void NoticeFocus()
    {
        var retry = new Button { Content = "Try again" };
        var notice = new Notice { Title = "Not saved", Message = "The disk is full.", Action = retry, CanDismiss = true };
        var editor = new TextBox();
        int dismissed = 0;
        notice.Dismissed += (_, _) => dismissed++;
        using var window = new Fixture(new StackPanel { Children = { notice, editor } });
        Button Dismiss() => Parts<Button>(notice).Single(button => AutomationProperties.GetName(button) == "Dismiss");
        Equal("Button", window.Find("Dismiss")?.Type, "Dismiss has no name.");
        editor.Focus();
        Dismiss().Focus();
        window.Press(Key.Enter);
        Check(notice.Visibility == Visibility.Collapsed && dismissed == 1, "Dismiss did not hide the notice once.");
        Check(editor.IsKeyboardFocused, "Focus should return to the editor, not " + Keyboard.FocusedElement + ".");
        notice.Visibility = Visibility.Visible;
        window.Render();
        window.Before.Focus();
        retry.Focus();
        window.Before.IsEnabled = false;
        notice.Action = null;
        window.Render();
        Check(notice.IsKeyboardFocused, "Removing the used action lost focus to " + Keyboard.FocusedElement + ".");
        Dismiss().Focus();
        window.Before.Visibility = Visibility.Collapsed;
        notice.Visibility = Visibility.Collapsed;
        window.Render();
        Check(editor.IsKeyboardFocused, "Hiding the notice should move focus to the next control, not " + Keyboard.FocusedElement + ".");
        Equal(1, dismissed, "Hiding the notice from code is not a dismissal.");
    }

    private static void NoticeOnPage()
    {
        var retry = new Button { Content = "Try again" };
        var notice = new Notice { Title = "Not saved", Message = "The disk is full.", Action = retry, CanDismiss = true };
        var again = new Button { Content = "Show it again", Visibility = Visibility.Collapsed };
        retry.Click += (_, _) => notice.Action = null;
        notice.Dismissed += (_, _) => again.Visibility = Visibility.Visible;
        using var window = new Fixture(new ScrollViewer { Content = new StackPanel { Children = { notice, again, new Border { Height = 2000 } } } });
        window.Before.Focus();
        window.Press(Key.Tab);
        Equal("Dismiss", AutomationProperties.GetName((DependencyObject)Keyboard.FocusedElement), "Tab should enter the notice from the control before the page.");
        window.Press(Key.Tab);
        Check(retry.IsKeyboardFocused, "Tab does not reach the action, but " + Keyboard.FocusedElement + ".");
        window.Press(Key.Enter);
        Check(notice.IsKeyboardFocused, "Removing the used action lost focus to " + Keyboard.FocusedElement + ".");
        window.Press(Key.Tab);
        Equal("Dismiss", AutomationProperties.GetName((DependencyObject)Keyboard.FocusedElement), "Tab should continue inside the notice.");
        window.Press(Key.Enter);
        Check(window.Before.IsKeyboardFocused, "Dismissing should return to where the person came from, not " + Keyboard.FocusedElement + ".");
    }

    private sealed class Counter : ICommand
    {
        public int Runs;
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => Runs++;
    }

    private static void Busy()
    {
        var command = new Counter();
        var save = new BusyButton { Content = "Save", Command = command, IsDefault = true };
        var icon = new BusyButton { Content = new Symbol("refresh", 20) };
        save.SetResourceReference(FrameworkElement.StyleProperty, "Primary");
        AutomationProperties.SetName(icon, "Refresh");
        int clicks = 0;
        save.Click += (_, _) => clicks++;
        var editor = new TextBox();
        using var window = new Fixture(new StackPanel { HorizontalAlignment = HorizontalAlignment.Left, Children = { save, icon, editor } });
        save.Focus();
        window.Press(Key.Enter);
        Check(clicks == 1 && command.Runs == 1, "An idle button should run once.");
        double text = save.ActualHeight, width = icon.DesiredSize.Width;
        save.IsBusy = icon.IsBusy = true;
        window.Render();
        window.Press(Key.Enter);
        window.Press(Key.Space);
        window.Invoke("Save");
        editor.Focus();
        window.Press(Key.Enter); // The default button of the window.
        save.Focus();
        window.Render();
        Check(clicks == 1 && command.Runs == 1, "A busy button ran again.");
        Check(save.IsKeyboardFocused && save.IsEnabled, "A busy button should keep focus and stay enabled.");
        var node = window.Find("Save");
        Check(node is { Enabled: true, Status: "Busy" }, "A screen reader cannot tell that the button is busy.");
        Equal(text, save.ActualHeight, "The spinner changed the height of the button.");
        Equal(width, icon.DesiredSize.Width, "The spinner changed the width of an icon button.");
        Check(!Parts<Symbol>(icon).Any(symbol => symbol.IsVisible), "The icon stayed next to its spinner.");
        save.IsBusy = icon.IsBusy = false;
        window.Press(Key.Enter);
        Equal(2, clicks, "The button did not recover.");
        Check(window.Find("Save")?.Status == "" && Parts<Symbol>(icon).Any(symbol => symbol.IsVisible), "The busy cues stayed.");
    }

    private static void Names()
    {
        var allow = new CheckBox { Content = "Allow copying" };
        var consent = new ConsentPanel(allow, "Nothing is copied.", "Files are copied.");
        var compare = new ValueComparison("Before", "After");
        compare.Add("Owner", "Ann", "Ben", "Changed");
        using var window = new Fixture(new ScrollViewer { Content = new StackPanel { Children = { consent, compare } } }, height: 700);
        Equal("Text", window.Find("Owner, Changed")?.Type, "A comparison result is read without its field.");
        Equal(0, window.Heard().Length, "A page should open without announcements.");
        allow.IsChecked = true;
        Equal("Files are copied.", string.Join('|', window.Heard()), "The effect of a permission is not announced.");
    }

    private sealed record Drive(string Name, double Free);

    private static void ComboText()
    {
        var drives = new[] { new Drive("Studio", 12.5), new Drive("Archive", 80) };
        var byName = new ComboBox { ItemsSource = drives, DisplayMemberPath = "Name", SelectedIndex = 0 };
        var byFormat = new ComboBox { ItemsSource = new[] { 12.5, 80 }, ItemStringFormat = "{0:0} GB free", SelectedIndex = 1 };
        using var window = new Fixture(new StackPanel { Children = { byName, byFormat } });
        string Shown(ComboBox box) => string.Concat(Parts<TextBlock>(box).Select(text => text.Text));
        Equal("Studio", Shown(byName), "The closed box ignores DisplayMemberPath.");
        Equal("80 GB free", Shown(byFormat), "The closed box ignores ItemStringFormat.");
        byName.SelectedIndex = 1;
        window.Render();
        Equal("Archive", Shown(byName), "The closed box kept the old choice.");
    }

    /// <summary>After a choice the pointer still lies over the closed box. Whoever scrolls on then moves the page and keeps the choice.</summary>
    private static void WheelOverChoice()
    {
        var box = new ComboBox { ItemsSource = new[] { "Daily", "Weekly", "Monthly" }, SelectedIndex = 1 };
        AutomationProperties.SetName(box, "How often");
        var page = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = new StackPanel { Children = { new Border { Height = 80 }, box, new Border { Height = 1200 } } } };
        using var window = new Fixture(page, 420, 320);
        window.Click(box);
        window.Until(() => box.IsDropDownOpen, "A press should open the box.");
        window.Press(Key.Enter);
        window.Until(() => !box.IsDropDownOpen && box.IsKeyboardFocusWithin, "Enter should close the box and leave the keyboard there.");
        window.Wheel(box, -1);
        Equal(1, box.SelectedIndex, "The wheel should not change a choice.");
        window.Wheel(box, 1);
        Check(box.SelectedIndex == 1 && page.VerticalOffset > 0, $"The wheel over a closed box should move the page. The page is at {page.VerticalOffset:0.#}, and the choice is {box.SelectedItem}.");
        window.Press(Key.Down);
        Equal(2, box.SelectedIndex, "The arrow keys should still change the choice.");
    }

    private static void DarkParts()
    {
        var check = new CheckBox { Content = "Option", IsChecked = true };
        var empty = new CheckBox { Content = "Other option" };
        var radio = new RadioButton { Content = "Choice", IsChecked = true };
        var tip = new ToolTip { Content = "Help" };
        var scroll = new ScrollViewer
        {
            Height = 120, VerticalScrollBarVisibility = ScrollBarVisibility.Visible, HorizontalScrollBarVisibility = ScrollBarVisibility.Visible,
            Content = new Border { Width = 2000, Height = 2000 }
        };
        var host = new Button { Content = "Host", ToolTip = tip };
        using var window = new Fixture(new StackPanel { Children = { check, empty, radio, host, scroll } });
        tip.PlacementTarget = host;
        tip.IsOpen = true;
        foreach (var mode in new[] { Appearance.Dark, Appearance.Light, Appearance.Contrast })
        {
            Theme.Apply(app.Resources, mode);
            window.Render();
            Check(Part<Border>(check, "Box").Background == Colour("accent"), $"The check box ignores {mode}.");
            Check(Part<Path>(check, "Mark") is { IsVisible: true } mark && mark.Stroke == Colour("on-accent"), $"The check mark ignores {mode}.");
            Check(Part<Border>(empty, "Box").Background == Colour("raised") && Part<Border>(empty, "Box").BorderBrush == Colour("border-strong"), $"The empty check box ignores {mode}.");
            Check(Part<Border>(radio, "Ring") is { BorderThickness.Top: 6 } ring && ring.Background == Colour("raised") && ring.BorderBrush == Colour("accent"), $"The radio button ignores {mode}.");
            Check(tip.Background == Colour("raised") && tip.Foreground == Colour("text"), $"The tooltip ignores {mode}.");
            foreach (var bar in Parts<ScrollBar>(scroll))
            {
                Check(Parts<Border>(Parts<Thumb>(bar).Single()).Any(grip => grip.Background == Colour("border-strong")), $"The {bar.Orientation} scroll grip ignores {mode}.");
            }
        }
        tip.IsOpen = false;
        var vertical = Parts<ScrollBar>(scroll).Single(bar => bar.Orientation == Orientation.Vertical);
        Equal(14d, vertical.ActualWidth, "The scroll bar has another width.");
        Parts<RepeatButton>(vertical).Last().RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        ScrollBar.PageDownCommand.Execute(null, vertical);
        Equal("Scroll up|Page up|Page down|Scroll down", string.Join('|', Parts<RepeatButton>(vertical).Select(part => UIElementAutomationPeer.CreatePeerForElement(part).GetName())), "The scroll bar parts have no readable names.");
        window.Render();
        Check(scroll.VerticalOffset > 0, "The scroll bar no longer scrolls.");
    }

    private static void Choices()
    {
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var content in new object?[] { "Option", null, "Two\nlines" })
        {
            panel.Children.Add(new CheckBox { Content = content });
            panel.Children.Add(new RadioButton { Content = content });
        }
        using var window = new Fixture(panel);
        foreach (ToggleButton choice in panel.Children)
        {
            var mark = Part<Border>(choice, choice is CheckBox ? "Box" : "Ring");
            Equal(new Size(20, 20), mark.RenderSize, $"The mark of {choice} has the wrong size.");
            if (choice.Content is null)
            {
                Equal(new Size(20 + choice.Margin.Left + choice.Margin.Right, 24 + choice.Margin.Top + choice.Margin.Bottom), choice.DesiredSize, "A mark without words should take the height of one line.");
                continue;
            }
            var words = Parts<TextBlock>(choice).Single();
            double Middle(FrameworkElement part) => part.TranslatePoint(new Point(0, part.ActualHeight / 2), choice).Y;
            Check(Math.Abs(Middle(mark) - Middle(words)) <= 1, $"The mark of {choice} is not in line with its words.");
            Equal(32d, Math.Round(words.TranslatePoint(new Point(), choice).X), $"The words of {choice} do not start 12 after the mark.");
        }
        foreach (var control in panel.Children.OfType<ToggleButton>().Take(2))
        {
            window.Before.Focus();
            while (!control.IsKeyboardFocused)
            {
                window.Press(Key.Tab);
                Check(!window.After.IsKeyboardFocused, "Tab does not reach " + control + ".");
            }
            Check(HasOutline(control), "No visible keyboard outline on " + control + ".");
        }
        var check = (CheckBox)panel.Children[0];
        check.Focus();
        window.Press(Key.Space);
        Check(check.IsChecked == true, "Space no longer checks the box.");
        check.IsThreeState = true;
        check.IsChecked = null;
        window.Render();
        Check(Part<Rectangle>(check, "Mixed").IsVisible && !Part<Path>(check, "Mark").IsVisible, "The mixed state is not visible.");
    }

    private static void Menus()
    {
        var item = new MenuItem { Header = "Open", Icon = new Symbol("open", 16) };
        var ticked = new MenuItem { Header = "Keep", IsCheckable = true, IsChecked = true };
        var nested = new MenuItem { Header = "Archive" };
        var more = new MenuItem { Header = "Send to", Items = { nested } };
        var line = new Separator();
        var menu = new ContextMenu { Items = { item, ticked, more, line } };
        var host = new Button { Content = "Menu", ContextMenu = menu };
        using var window = new Fixture(new StackPanel { Children = { host } });
        Theme.Apply(app.Resources, Appearance.Dark);
        host.Focus();
        menu.PlacementTarget = host;
        menu.IsOpen = true;
        window.Render();
        Check(Frame(menu).Background == Colour("raised"), "The menu ignores the theme.");
        Check(item.Foreground == Colour("text") && Parts<Border>(line).Single().Background == Colour("border"), "The menu items ignore the theme.");
        Equal((double)Colour("target"), item.ActualHeight, "The menu items have the wrong height.");
        Check(Part<Path>(ticked, "Mark").IsVisible, "The tick is not visible.");
        item.Focus();
        window.Render();
        Check(item.IsHighlighted && IsMarked(item), "The chosen item is not highlighted.");
        more.IsSubmenuOpen = true;
        window.Render();
        Check(nested.IsVisible && nested.Foreground == Colour("text"), "The submenu ignores the theme.");
        Check(Frame(Parts<Popup>(more).Single().Child) is { IsVisible: true } frame && frame.Background == Colour("raised"), "The submenu background ignores the theme.");
        menu.IsOpen = false;
        window.Render();
        Check(host.IsKeyboardFocused, "Closing the menu lost focus.");
    }

    private static T Part<T>(DependencyObject control, string name) where T : FrameworkElement => Parts<T>(control).First(part => part.Name == name);

    /// <summary>The visible edge of a menu, without its shadow.</summary>
    private static Border Frame(DependencyObject menu) => Parts<Border>(menu).First(border => border.BorderThickness.Top == 1);

    /// <summary>Tinted in light and dark, with a border in contrast.</summary>
    private static bool IsMarked(DependencyObject item) => Part<Border>(item, "Wash") is var wash && wash.Background == Colour("hover") && Part<Border>(item, "Edge").BorderBrush == Colour("outline");

    /// <summary>The open menu, which is a window of its own.</summary>
    private static ContextMenu? OpenMenu() => PresentationSource.CurrentSources.OfType<PresentationSource>().Select(source => source.RootVisual)
        .OfType<Visual>().SelectMany(Parts<ContextMenu>).FirstOrDefault(menu => menu.IsOpen);

    private static void InEveryTheme(Fixture window, Action<Appearance> check)
    {
        foreach (var mode in new[] { Appearance.Dark, Appearance.Light, Appearance.Contrast })
        {
            Theme.Apply(app.Resources, mode);
            window.Render();
            check(mode);
        }
        Theme.Apply(app.Resources, Appearance.Light);
        window.Render();
    }

    /// <summary>The control with its WPF look, for comparing size and behaviour. An empty style of its own keeps the shared style away.</summary>
    private static T Plain<T>(T control) where T : FrameworkElement
    {
        control.Style = new Style();
        return control;
    }

    private static void MenuBars()
    {
        MenuItem[] tops = [new() { Header = "_File", Items = { new MenuItem { Header = "Open" }, new MenuItem { Header = "Send to", Items = { new MenuItem { Header = "Archive" } } }, new Separator(), new MenuItem { Header = "Close" } } },
            new() { Header = "_Help" }, new() { Header = "Pinned", IsChecked = true }, new() { Header = "Later", IsEnabled = false }];
        var bar = new Menu();
        foreach (var top in tops) bar.Items.Add(top);
        using var window = new Fixture(new StackPanel { Children = { bar } });
        Check(tops.All(top => top.ActualHeight >= 24 && top.ActualHeight == tops[0].ActualHeight), "The menu bar items differ in height or are too low.");

        var (file, help) = (tops[0], tops[1]);
        var open = (MenuItem)file.Items[0]!;
        InEveryTheme(window, mode =>
        {
            Check(Parts<Border>(bar).First().Background == Colour("surface"), $"The menu bar ignores {mode}.");
            Check(tops.All(top => top.Foreground == Colour(top.IsEnabled ? "text" : "disabled")), $"The menu bar items ignore {mode}.");
            file.IsSubmenuOpen = true;
            window.Render();
            var frame = Frame(Parts<Popup>(file).First().Child);
            Check(open.IsVisible && frame.Background == Colour("raised") && open.Foreground == Colour("text"), $"The open menu ignores {mode}.");
            Check(Parts<Border>((Separator)file.Items[2]!).Single().Background == Colour("border"), $"The line in the open menu ignores {mode}.");
            Check(frame.PointToScreen(new Point()).Y >= file.PointToScreen(new Point(0, file.ActualHeight - 1)).Y, "The menu does not open below its name.");
            file.IsSubmenuOpen = false;
            window.Render();
        });

        int opened = 0;
        open.Click += (_, _) => opened++;
        // A menu that was closed by code still holds the pointer. A person closes it with a key or a click.
        Mouse.Capture(null);
        window.Before.Focus();
        window.Press(Key.F10);
        Check(file.IsKeyboardFocused && file.IsHighlighted, "F10 does not lead to the menu bar, but to " + Keyboard.FocusedElement + ".");
        Check(IsMarked(file), "The menu that F10 leads to does not look chosen.");
        window.Press(Key.Right);
        Check(help.IsHighlighted && !file.IsHighlighted, "The right arrow does not lead to the next menu.");
        window.Press(Key.Left);
        window.Press(Key.Down);
        Check(file.IsSubmenuOpen && open.IsHighlighted, "The down arrow does not open the menu.");
        window.Press(Key.Enter);
        Equal(1, opened, "Enter does not choose the item.");
        Check(!file.IsSubmenuOpen && window.Before.IsKeyboardFocused, "The menu bar kept the focus.");
    }

    private static void TextMenus()
    {
        var text = new TextBox { Text = "Backup plan" };
        var password = new PasswordBox { Password = "sample" };
        var rich = new RichTextBox { Height = 60 };
        using var window = new Fixture(new StackPanel { Children = { text, password, rich } });
        foreach (var field in new Control[] { text, password, rich })
        {
            string name = field.GetType().Name;
            InEveryTheme(window, mode =>
            {
                field.Focus();
                text.SelectAll();
                window.Press(Key.Apps);
                var menu = OpenMenu() ?? throw new InvalidOperationException($"The {name} has no menu.");
                var items = menu.Items.OfType<MenuItem>().ToArray();
                Equal("Cut|Copy|Paste", string.Join('|', items.Select(item => ((RoutedCommand)item.Command).Name)), $"The {name} menu lost its commands.");
                Check(Frame(menu).Background == Colour("raised"), $"The {name} menu ignores {mode}.");
                // Without text to paste one of them is off.
                Check(items.All(item => item.Foreground == Colour(item.IsEnabled ? "text" : "disabled")), $"The {name} menu items ignore {mode}.");
                if (field == text)
                {
                    window.Press(Key.Down);
                    Check(items[0].IsHighlighted && IsMarked(items[0]), "The down arrow does not choose the first item.");
                }
                window.Press(Key.Escape);
                Check(!menu.IsOpen && field.IsKeyboardFocused, $"Closing the {name} menu lost focus.");
            });
        }
        // Suggestions from an input method use a third type, which this test cannot bring up.
        var suggestion = typeof(ContextMenu).Assembly.GetType("System.Windows.Documents.TextEditorContextMenu+ReconversionMenuItem");
        Check(suggestion is not null && app.TryFindResource(suggestion) is Style, "The input method suggestions have no themed look.");
    }

    private static void Sliders()
    {
        var choices = (from way in Enum.GetValues<Orientation>() from ticks in Enum.GetValues<TickPlacement>() select (way, ticks)).ToArray();
        Slider Amount((Orientation Way, TickPlacement Ticks) choice)
        {
            var slider = new Slider
            {
                Orientation = choice.Way, TickPlacement = choice.Ticks, Maximum = 100, Value = 40, TickFrequency = 10, SmallChange = 1, LargeChange = 10,
                IsSelectionRangeEnabled = choice.Ticks == TickPlacement.Both, SelectionStart = 20, SelectionEnd = 70, Margin = new Thickness(6)
            };
            if (choice.Way == Orientation.Horizontal) slider.Width = 150; else slider.Height = 150;
            return slider;
        }
        var sliders = choices.Select(Amount).ToArray();
        var plain = choices.Select(choice => Plain(Amount(choice))).ToArray();
        var off = new Slider { Width = 150, IsEnabled = false };
        var panel = new WrapPanel();
        foreach (var slider in sliders.Concat(plain).Append(off)) panel.Children.Add(slider);
        using var window = new Fixture(panel);
        InEveryTheme(window, mode =>
        {
            foreach (var slider in sliders)
            {
                var grip = Parts<Thumb>(slider).Single();
                Check(Parts<Ellipse>(grip).Any(part => part.Fill == Colour("accent")), $"The grip of the slider ignores {mode}.");
                Check(Parts<TickBar>(slider).All(ticks => ticks.Fill == Colour("border-strong")), $"The slider ticks ignore {mode}.");
                Check(Parts<Rectangle>(slider).Single(part => part.Name == "PART_SelectionRange").Fill == Colour("accent"), $"The selected range ignores {mode}.");
            }
            Check(!Parts<Ellipse>(Parts<Thumb>(off).Single()).Any(part => part.Fill == Colour("accent")), "A disabled slider looks enabled.");
        });

        foreach (int i in new[] { 0, sliders.Length - 1 })
        {
            foreach (var key in new[] { Key.Right, Key.Up, Key.PageUp, Key.PageDown, Key.Down, Key.Left, Key.End, Key.Home, Key.PageUp })
            {
                plain[i].Focus();
                window.Press(key);
                sliders[i].Focus();
                window.Press(key);
                Equal(plain[i].Value, sliders[i].Value, $"{key} moves the slider {choices[i]} differently.");
            }
            Equal(10d, sliders[i].Value, "The keys do not move the slider.");
            var track = Parts<Track>(sliders[i]).Single();
            Check(track.IncreaseRepeatButton.Command == Slider.IncreaseLarge && track.DecreaseRepeatButton.Command == Slider.DecreaseLarge, "A press on the track does nothing.");
        }
        window.Before.Focus();
        window.Press(Key.Tab);
        Check(sliders[0].IsKeyboardFocused && HasOutline(sliders[0]), "No visible keyboard outline on the slider.");
    }

    private static void ScrollCorner()
    {
        static ScrollViewer Area() => new()
        {
            Height = 120, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new Border { Width = 2000, Height = 2000 }
        };
        var area = Area();
        var plain = Plain(Area());
        using var window = new Fixture(new StackPanel { Children = { area, plain } });
        Equal(new Size(area.ActualWidth - 14, area.ActualHeight - 14), new Size(area.ViewportWidth, area.ViewportHeight), "The scroll bars take another room.");
        static string Names(ScrollViewer view) => string.Join('|', Parts<ScrollBar>(view).Select(AutomationProperties.GetAutomationId));
        Equal(Names(plain), Names(area), "The scroll bars lost their names.");
        foreach (var view in new[] { plain, area })
        {
            view.Focus();
            foreach (var key in new[] { Key.PageDown, Key.Down, Key.Right }) window.Press(key);
        }
        Check(area.VerticalOffset > area.ViewportHeight - 1 && area.HorizontalOffset > 0, "The keys do not scroll the area.");
        Equal(plain.HorizontalOffset, area.HorizontalOffset, "The keys scroll the area differently.");
        Equal($"{area.VerticalOffset}|{area.HorizontalOffset}", string.Join('|', Parts<ScrollBar>(area).Select(bar => bar.Value)), "The scroll bars do not follow the area.");
        area.Content = new Border { Height = 10 };
        window.Render();
        Check(Parts<ScrollBar>(area).All(bar => !bar.IsVisible), "The scroll bars stay without a need.");
    }

    private static void StandardParts()
    {
        static Control[] Controls() =>
        [
            new Label { Content = "Name" }, new PasswordBox { Password = "sample" }, new RichTextBox { Height = 40 },
            new ListBox { Items = { new ListBoxItem { Content = "First" }, "Second" } }, new ListBox { Items = { "First" }, IsEnabled = false },
            new GroupBox { Header = "Options", Content = "Text" }, new StatusBar { Items = { "Ready", new Separator(), "42 files" } },
            new ToggleButton { Content = "Pin" }, new ToggleButton { Content = "Pinned", IsChecked = true }, new RepeatButton { Content = "More" },
            new Expander { Header = "Details", Content = "Text", IsExpanded = true }, new GridSplitter { Height = 6, HorizontalAlignment = HorizontalAlignment.Stretch }
        ];
        var controls = Controls();
        var plain = Controls().Select(Plain).ToArray();
        var link = new Hyperlink(new Run("Read more"));
        var panel = new StackPanel { Children = { new TextBlock(link) } };
        foreach (var control in controls.Concat(plain)) panel.Children.Add(control);
        using var window = new Fixture(panel, height: 900);
        // Fields and rows have the sizes of the look. The others keep the size that Windows gives them.
        for (int i = 0; i < controls.Length; i++)
            if (controls[i] is not (PasswordBox or RichTextBox or ListBox)) Equal(plain[i].RenderSize, controls[i].RenderSize, $"The {controls[i].GetType().Name} changed size.");

        T Get<T>(int skip = 0) where T : Control => controls.OfType<T>().ElementAt(skip);
        static Border First(Control control) => Parts<Border>(control).First();
        InEveryTheme(window, mode =>
        {
            void Follows(bool condition, string part) => Check(condition, $"The {part} ignores {mode}.");
            Follows(Get<Label>().Foreground == Colour("text"), "label");
            foreach (var field in new Control[] { Get<PasswordBox>(), Get<RichTextBox>() })
                Follows(Part<Border>(field, "Outline").Background == Colour("raised") && field.Foreground == Colour("text"), field.GetType().Name);
            Follows(First(Get<ListBox>()).Background == Colour("canvas") && Get<ListBox>().Foreground == Colour("text"), "list");
            Follows(Get<ListBox>(1).Foreground == Colour("disabled"), "disabled list");
            Follows(Parts<Border>(Get<GroupBox>()).All(part => part.BorderBrush is null || part.BorderBrush == Brushes.Transparent || part.BorderBrush == Colour("border")), "group box");
            Follows(First(Get<StatusBar>()).Background == Colour("surface") && Get<StatusBar>().Foreground == Colour("text"), "status bar");
            Follows(First((Separator)Get<StatusBar>().Items[1]!).Background == Colour("border-strong"), "status bar line");
            Follows(First(Get<ToggleButton>()).Background == Colour("raised") && Get<ToggleButton>().Foreground == Colour("text"), "toggle button");
            Follows(First(Get<ToggleButton>(1)).Background == Colour("accent") && Get<ToggleButton>(1).Foreground == Colour("on-accent"), "pressed toggle button");
            Follows(First(Get<RepeatButton>()).Background == Colour("button") && First(Get<RepeatButton>()).BorderBrush == Colour("button-line") && Get<RepeatButton>().Foreground == Colour("text"), "repeat button");
            Follows(Get<Expander>().Foreground == Colour("text"), "expander text");
            Follows(First(Get<GridSplitter>()).Background == Colour("surface"), "splitter");
            Follows(link.Foreground == Colour("info"), "link");
            foreach (var button in new ButtonBase[] { Get<ToggleButton>(), Get<RepeatButton>() })
            {
                button.Focus();
                window.Press(Key.Space, up: false);
                Follows(button.IsPressed && Part<Border>(button, "Wash").Background == Colour("pressed"), "pressed " + button.GetType().Name);
                window.Press(Key.Space, down: false);
            }
            Get<ToggleButton>().IsChecked = false;
        });

        var row = (ListBoxItem)Get<ListBox>().Items[0]!;
        foreach (var target in new UIElement[] { row, Get<GridSplitter>() })
        {
            window.Before.Focus();
            while (!target.IsKeyboardFocused)
            {
                window.Press(Key.Tab);
                Check(!window.After.IsKeyboardFocused, "Tab does not reach " + target + ".");
            }
            Check(HasOutline(target), "No visible focus line on " + target + ".");
        }
    }

    private static void Symbols()
    {
        Check(Symbol.Exists("eject") && !Symbol.Exists("ejct") && !Symbol.Exists("Eject"), "A wrong symbol name went unnoticed.");
        Check(ReferenceEquals(Symbol.Names, Symbol.Names) && Symbol.Names.SequenceEqual(Symbol.Names.Order(StringComparer.Ordinal)), "Symbol names should be sorted once.");
    }

    private static void FollowWindows()
    {
        using var windows = new WindowsTheme();
        using var window = new Fixture(new Notice { Message = "Ready." });
        Brush Canvas() => (Brush)app.Resources["canvas"];
        windows.Dark(false);
        window.Wait(TimeSpan.FromSeconds(1));
        Theme.Follow(app.Resources);
        var light = Canvas().ToString();
        windows.Dark(true);
        window.Wait(TimeSpan.FromSeconds(3));
        Check(Canvas().ToString() != light, "The application stayed light.");
        var dark = Canvas().ToString();
        // Windows takes a few seconds to change every window.
        void Until(Func<bool> met, string otherwise)
        {
            for (int i = 0; i < 40 && !met(); i++) window.Wait(TimeSpan.FromMilliseconds(500));
            Check(met(), otherwise);
        }
        bool Contrast() => ((SolidColorBrush)Canvas()).Color == SystemColors.WindowColor && ((SolidColorBrush)app.Resources["accent"]).Color == SystemColors.HighlightColor;
        windows.Contrast(true);
        Until(() => SystemParameters.HighContrast && Contrast(), "The application ignored the Windows contrast theme.");
        windows.Contrast(false);
        Until(() => !SystemParameters.HighContrast && !Contrast(), "The application kept the contrast theme.");
        // Leaving contrast puts the Windows theme back as it was saved, which can be the light one. That can come seconds later, over the dark one from here.
        Until(() =>
        {
            if (!WindowsTheme.IsDark) windows.Dark(true);
            return Canvas().ToString() == dark;
        }, "The application did not return to dark.");
        Theme.Apply(app.Resources, Appearance.Light);
        windows.Dark(false);
        windows.Dark(true);
        window.Wait(TimeSpan.FromSeconds(3));
        Equal(light, Canvas().ToString(), "A later choice should win over Windows.");
        Theme.Apply(app.Resources);
        Theme.Unfollow(app.Resources);
        windows.Dark(false);
        window.Wait(TimeSpan.FromSeconds(3));
        Equal(dark, Canvas().ToString(), "The theme still follows Windows.");
    }
}
