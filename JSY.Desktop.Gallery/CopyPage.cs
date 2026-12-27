using System.IO;
using System.Windows.Automation;
using System.Windows.Controls;
using Jsy.Desktop;

namespace Gallery;

/// <summary>Running work with its steps, the time left, its log and one button that stops it. Nothing is copied.</summary>
public sealed class CopyPage
{
    private readonly AppShell shell;
    private readonly CheckBox fails = Choice.Tick(Lang.Say("Show a failure too"), Lang.Say("The drive is full after 24 files. “Try again” goes on where it stopped."));
    private readonly Slotted place = new(), folderPlace = new(), diskPlace = new(), devicePlace = new();
    private readonly Command start, folders, disk, device;

    public CopyPage(AppShell shell)
    {
        this.shell = shell;
        start = new Command(Lang.Say("Start copying"), Start);
        folders = new Command(Lang.Say("Copy three folders"), StartFolders);
        disk = new Command(Lang.Say("Make the disk larger"), StartDisk);
        device = new Command(Lang.Say("Wait for a device"), StartDevice);
        var output = new OutputText { Height = 200 };
        AutomationProperties.SetName(output, Lang.Say("What a program printed"));
        var lines = new Command(Lang.Say("Try 10,000 lines"), () =>
        {
            for (int line = 1; line <= 10000; line++) output.AddLine(Lang.Say("{0:00000}  copied  {1}", line, Lang.Say("/data/projects/drawing-{0:00000}.svg", line)));
        });
        Page = new ListPage(new Stack(
            Words.Title(Lang.Say("Long tasks")),
            Words.Body(Lang.Say("The steps are there from the start and change in place. The work goes on when you open another page, and the window asks before it closes."), muted: true),
            fails, start.Button(Look.Main), place,
            Words.Heading(Lang.Say("Several parts, and two ways to stop")), folders.Button(), folderPlace,
            Words.Heading(Lang.Say("Work that has to finish")), disk.Button(), diskPlace,
            Words.Heading(Lang.Say("Work that waits for something outside")), device.Button(), devicePlace,
            Words.Heading(Lang.Say("Files whose name is already there")), new Command(Lang.Say("Equal names…"), () => { shell.Open(Names()); }, "conflict").Button(),
            Words.Heading(Lang.Say("What a program printed")), lines.Button(), output,
            Words.Heading(Lang.Say("A step with its own button")), Report()));
        shell.Jobs.StateChanged += () =>
        {
            start.Off = shell.Jobs.IsHeld("copy") ? Lang.Say("The copy is running.") : null;
            folders.Off = shell.Jobs.IsHeld("folders") ? Lang.Say("The copy is running.") : null;
            disk.Off = shell.Jobs.IsHeld("disk") ? Lang.Say("It is running.") : null;
            device.Off = shell.Jobs.IsHeld("device") ? Lang.Say("It is running.") : null;
        };
    }

    public ListPage Page { get; }

    private void Start()
    {
        bool full = fails.IsChecked == true;
        // A step is found by its words. Taken once, they stay the same when somebody changes the language meanwhile.
        string[] steps = [Lang.Say("Read the list of files"), Lang.Say("Copy the files"), Lang.Say("Check the copy")];
        var job = new Job(Lang.Say("Copy the projects"), async (job, stop) =>
        {
            await job.AddStep(steps[0]).Run(async () =>
            {
                await Task.Delay(1500, stop);
                job.Write(Lang.Say("Found 40 files."));
            });
            await job.AddStep(steps[1]).Run(async () =>
            {
                const double size = 421d * 1024 * 1024;
                for (int file = 1; file <= 40; file++)
                {
                    job.Report(size * file / 40, size);
                    job.Say(Lang.Say("drawing-{0:00}.svg", file));
                    job.Write(Lang.Say("copied  {0}", Lang.Say("/data/projects/drawing-{0:00}.svg", file)));
                    if (full && file == 24)
                    {
                        full = false;
                        throw new IOException(Lang.Say("The drive is full. Free 200 MB, then try again."));
                    }
                    await Task.Delay(250, stop);
                }
            });
            await job.AddStep(steps[2]).Run(() => Task.Delay(1500, stop));
        }) { StopWords = Lang.Say("Stop copying"), StoppedWords = Lang.Say("Stopped. Files that were already copied are kept."), DoneWords = Lang.Say("40 files copied. They match the originals."), Records = ["copy"] };
        foreach (string step in steps) job.AddStep(step);
        var view = new JobView(job);
        place.Child = new Stack(view, view.StopButton());
        shell.Jobs.Start(job);
    }

    /// <summary>The person can let the folder that runs be finished, or stop at once. Both say what is left.</summary>
    private void StartFolders()
    {
        string[] names = [Lang.Say("Documents"), Lang.Say("Photos"), Lang.Say("Projects")];
        var job = new Job(Lang.Say("Copy three folders"), async (job, stop) =>
        {
            for (int i = 0; i < names.Length; i++)
            {
                job.StopHereIfAsked();
                job.StopLaterWords = i < names.Length - 1 ? Lang.Say("Stop after {0}", names[i]) : "";
                await job.AddStep(names[i]).Run(async () =>
                {
                    for (int file = 1; file <= 40; file++)
                    {
                        job.Report(file, 40, "files");
                        await Task.Delay(150, stop);
                    }
                });
            }
        })
        {
            StopWords = Lang.Say("Stop now"), StopEffect = Lang.Say("What was copied of this folder is deleted again. Finished folders stay."),
            DoneWords = Lang.Say("All three folders are copied."), Records = ["folders"]
        };
        foreach (string name in names) job.AddStep(name);
        var view = new JobView(job);
        folderPlace.Child = new Stack(view, new Cluster(view.StopLaterButton(), view.StopButton()));
        shell.Jobs.Start(job);
    }

    /// <summary>It can be stopped until it changes something. Then the button goes, and the reason stands in its place until the end.</summary>
    private void StartDisk()
    {
        string[] steps = [Lang.Say("Check the disk"), Lang.Say("Change the disk")];
        var job = new Job(Lang.Say("Make the disk larger"), async (job, stop) =>
        {
            await job.AddStep(steps[0]).Run(() => Task.Delay(3000, stop));
            job.MustFinish(Lang.Say("The disk is being changed. This has to finish, otherwise nobody can read the disk."));
            await job.AddStep(steps[1]).Run(async () =>
            {
                const int parts = 32;
                for (int part = 1; part <= parts; part++)
                {
                    job.Report(part * 1024d * 1024 * 1024, parts * 1024d * 1024 * 1024);
                    job.Say(Lang.Say("Part {0} of {1}", part, parts));
                    await Task.Delay(250, CancellationToken.None);
                }
            });
        })
        {
            StopWords = Lang.Say("Stop the check"), StopEffect = Lang.Say("Nothing was changed yet."), StoppedWords = Lang.Say("Stopped. The disk is as it was."),
            DoneWords = Lang.Say("The disk is larger."), Records = ["disk"]
        };
        foreach (string step in steps) job.AddStep(step);
        var view = new JobView(job);
        diskPlace.Child = new Stack(view, view.StopButton());
        shell.Jobs.Start(job);
    }

    /// <summary>The longer it takes, the more the hint says about what can help. This device answers after 15 seconds.</summary>
    private void StartDevice()
    {
        string[] steps = [Lang.Say("Wait for the device"), Lang.Say("Read its settings")];
        (int, string)[] hints = [(3, Lang.Say("No answer yet. Is the cable in?")), (9, Lang.Say("Still no answer. Switch the device off and on again."))];
        var job = new Job(Lang.Say("Wait for a device"), async (job, stop) =>
        {
            long from = Environment.TickCount64;
            await job.AddStep(steps[0]).Run(() => job.WaitFor(_ => Task.FromResult(Environment.TickCount64 - from > 15_000), stop, hints));
            await job.AddStep(steps[1]).Run(() => Task.Delay(1500, stop));
        })
        {
            StopWords = Lang.Say("Stop waiting"), StoppedWords = Lang.Say("Stopped. Nothing was changed."),
            DoneWords = Lang.Say("The device answered, and its settings were read."), Records = ["device"]
        };
        foreach (string step in steps) job.AddStep(step);
        var view = new JobView(job);
        devicePlace.Child = new Stack(view, view.StopButton());
        shell.Jobs.Start(job);
    }

    private enum Equal { Both, Leave, Replace }

    private sealed record Twice(string Name, string Detail);

    /// <summary>Every file has its own answer, and one answer can be given to all.</summary>
    private static SidePanel Names()
    {
        var day = new DateTime(2026, 12, 20, 18, 30, 0);
        Twice[] files = [.. Enumerable.Range(1, 14).Select(i => new Twice(Lang.Say("drawing-{0:00}.svg", i), Lang.Say(i % 3 == 0 ? "The one there is newer: {0}" : "The one there is older: {0}", Lang.Date(day.AddDays(i % 3 == 0 ? i : -i)))))];
        // The safe answer is the first one: nothing is lost by it.
        Dictionary<string, Equal> answers = files.ToDictionary(file => file.Name, _ => Equal.Both);
        (Equal Value, string Words)[] choices = [(Equal.Both, Lang.Say("Keep both")), (Equal.Leave, Lang.Say("Leave it out")), (Equal.Replace, Lang.Say("Replace"))];
        var list = new RecordList<Twice>(Lang.Say("Files whose name is already there"), file => file.Name, file => file.Name);
        var page = new ListPage(list);
        list.AddColumn(Lang.Say("File"), _ => new RecordTitle("file"), (cell, file) => (cell.Title, cell.Detail) = (file.Name, file.Detail));
        list.AddChoice(Lang.Say("When the name is there"), file => answers[file.Name], (file, answer) => { answers[file.Name] = answer; Count(); }, choices).StackBelow = 340;
        list.SetItems(files);
        var all = new MenuButton(Lang.Say("One answer for all"), () => choices.Select(choice => new Command(choice.Words, () =>
        {
            foreach (var file in files)
            {
                answers[file.Name] = choice.Value;
                list.Update(file);
            }
            Count();
        })));
        all.Content = Lang.Say("One answer for all");
        page.Tools = all;
        Count();
        var panel = new SidePanel { Title = Lang.Say("Equal names"), Detail = Lang.Say("Nothing is copied."), FillsHeight = true, Body = page };
        panel.SetCommands(new Command(Lang.Say("Copy"), () => { panel.Notices.Tell(Outcome.Information, Lang.Say("Example only: {0}.", page.Foot)); }));
        return panel;

        void Count() => page.Foot = string.Join(", ", choices.Select(choice => $"{choice.Words}: {answers.Values.Count(answer => answer == choice.Value)}"));
    }

    private static ProgressStep Report()
    {
        var report = new ProgressStep(Lang.Say("Prepare the report"), StepState.Running) { Message = Lang.Say("Counting files…"), CanCancel = true, CancelText = Lang.Say("Stop the report") };
        report.CancelRequested += async (_, _) =>
        {
            await Task.Delay(1500);
            (report.State, report.Message) = (StepState.Cancelled, Lang.Say("Stopped before anything changed."));
        };
        return report;
    }

    /// <summary>The place of the running work, empty at first.</summary>
    private sealed class Slotted : Decorator;
}
