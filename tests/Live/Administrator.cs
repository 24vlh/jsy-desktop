using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Automation;
using System.Windows.Controls;
using Jsy.Desktop;

/// <summary>
/// The application and its helper as two programs. Windows is not asked, because nobody could answer here: the helper starts with the rights of this program.
/// The question itself is a check with a person in a VM.
/// </summary>
internal static partial class LiveChecks
{
    private const string Rights = "--administrator", Short = "--short-idle";

    /// <summary>The helper. What it does stands in the request.</summary>
    private static int Helper(string[] arguments)
    {
        int at = Array.IndexOf(arguments, Rights);
        return AdministratorProgram.Serve(arguments[at..], async (request, work, stop) =>
        {
            string words = Encoding.UTF8.GetString(request);
            switch (words)
            {
                case "fail": throw new IOException("The disk is not there.");
                case "die": Environment.Exit(5); break;
                case "wait": await Task.Delay(Timeout.Infinite, stop); break;
                case "tell":
                    work.Say("Half of it");
                    await Task.Delay(Timeout.Infinite, stop);
                    break;
                case "much": return new byte[(1 << 24) + 1];
            }
            work.Write("Got " + words);
            work.Say("Half of it");
            work.Report(1, 2, "files");
            return Encoding.UTF8.GetBytes("done " + words);
        }, arguments.Contains(Short) ? TimeSpan.FromMilliseconds(500) : null).GetAwaiter().GetResult();
    }

    /// <summary>A file that stands for the helper, alone in its folder, and a way to start this program in its place.</summary>
    private static void WithHelper(Action<string, Func<Func<ProcessStartInfo, Process?>, AdministratorProgram>> work)
    {
        var folder = Directory.CreateTempSubdirectory("jsy-helper");
        try
        {
            string file = Path.Combine(folder.FullName, "Helper.exe");
            File.WriteAllText(file, "the helper");
            string digest = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));
            work(folder.FullName, starter => new AdministratorProgram(file, digest) { Starter = starter });
        }
        finally { folder.Delete(true); }
    }

    private static Process Really(ProcessStartInfo asked, params string[] more) =>
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!, [typeof(LiveChecks).Assembly.Location, .. more, .. asked.Arguments.Split(' ')]) { UseShellExecute = false })!;

    private static byte[] Say(string words) => Encoding.UTF8.GetBytes(words);

    private static T Result<T>(Task<T> task)
    {
        Check(Task.WhenAny(task, Task.Delay(20_000)).Result == task, "The two programs did not come to an end.");
        return task.GetAwaiter().GetResult();
    }

    private static AdministratorFault? FaultOf(Func<Task> work)
    {
        try { Result(Task.Run(async () => { await work(); return true; })); }
        catch (AdministratorException error) { return error.Fault; }
        return null;
    }

    private static void AdministratorTalks() => WithHelper((_, make) =>
    {
        Process? helper = null;
        // The connection gives back the process that it gets. This check looks at the same one with an object of its own.
        var program = make(asked => Process.GetProcessById((helper = Really(asked)).Id));
        using var connection = Result(program.Connect());
        Equal("done one", Encoding.UTF8.GetString(Result(connection.Ask(Say("one")))), "The first request has no answer.");
        var job = new Job("Work", async (job, stop) => Equal("done two", Encoding.UTF8.GetString(await connection.Ask(Say("two"), job, stop)), "The second request has no answer."));
        using var window = new Fixture(new StackPanel { Children = { new JobView(job) } });
        job.Start();
        window.Until(() => !job.IsActive, "The job did not end.");
        Check(job.State == JobState.Done && job.Log.Any(line => line.Text == "Got two"), $"The job did not hear the program: {job.State}, {job.Problem}");
        Equal(AdministratorFault.Failed, FaultOf(() => connection.Ask(Say("fail"))), "A failure of the work should come as one.");
        Equal("done three", Encoding.UTF8.GetString(Result(connection.Ask(Say("three")))), "After a failure the program should go on.");
        using (var stop = new CancellationTokenSource(300))
            Throws<OperationCanceledException>(() => Result(connection.Ask(Say("wait"), null, stop.Token)), "Work that was stopped should say so.");
        Equal("done four", Encoding.UTF8.GetString(Result(connection.Ask(Say("four")))), "After a stop the program should go on.");
        // The next request can be there before the last steps of the work before it are over.
        for (int i = 0; i < 300; i++) Equal("done " + i, Encoding.UTF8.GetString(Result(connection.Ask(Say(i.ToString())))), "One request after the other, without a pause.");
        AdministratorException? much = null;
        try { Result(connection.Ask(Say("much"))); }
        catch (AdministratorException error) { much = error; }
        Check(much is { Fault: AdministratorFault.Failed } && much.Message.Contains("The work is done, but its answer is longer than 16 MB.", StringComparison.Ordinal), $"An answer that is too long: {much?.Message ?? "no error"}");
        // The window cannot show the progress. Whoever asked believes that nothing goes on, so the work has to end first.
        Exception? deaf = null;
        try { Result(connection.Ask(Say("tell"), new Deaf())); }
        catch (InvalidOperationException error) { deaf = error; }
        Equal("The window is gone.", deaf?.Message, "The error of whoever listens should come out.");
        Equal("done five", Encoding.UTF8.GetString(Result(connection.Ask(Say("five")))), "After that the program should be free for the next request.");
        connection.Dispose();
        Check(helper!.WaitForExit(10_000) && helper.ExitCode == 0, "Without the application the helper should end by itself.");
        Equal(2, AdministratorProgram.Serve([Rights, "jsy-nobody", "1"], (_, _, _) => Task.FromResult<byte[]>([])).Result, "Without the application the helper should do nothing.");
    });

    /// <summary>Whoever should hear of the progress fails.</summary>
    private sealed class Deaf : IWorkReport
    {
        public void Report(double done, double total, string unit) => Say("");
        public void Say(string words) => throw new InvalidOperationException("The window is gone.");
        public void Write(string line, bool isError) => Say("");
    }

    /// <summary>The permission is for what the person was asked about.</summary>
    private static void AdministratorForOne() => WithHelper((_, make) =>
    {
        byte[] order = Say("one");
        using (var connection = Result(make(asked => Really(asked)).Connect(only: order)))
        {
            Throws<InvalidOperationException>(() => Result(connection.Ask(Say("two"))), "Another request should not leave the application.");
        }
        using (var connection = Result(make(asked => Really(asked)).Connect(only: order)))
        {
            Equal("done one", Encoding.UTF8.GetString(Result(connection.Ask(order))), "The request itself has no answer.");
            Throws<InvalidOperationException>(() => Result(connection.Ask(order)), "One permission should be good for one time.");
        }
        // The helper looks too. Here the person was asked about something else than what comes then.
        string other = Convert.ToHexString(SHA256.HashData(Say("two")));
        var fooled = make(asked =>
        {
            asked.Arguments = asked.Arguments[..^64] + other;
            return Really(asked);
        });
        using (var connection = Result(fooled.Connect(only: order)))
            Equal(AdministratorFault.Ended, FaultOf(() => connection.Ask(order)), "The helper should refuse a request that nobody agreed to.");
    });

    /// <summary>Every end has its own name, because only some of them mean that nothing happened.</summary>
    private static void AdministratorEnds() => WithHelper((folder, make) =>
    {
        var program = make(asked => Really(asked));
        using (var connection = Result(program.Connect())) Equal(AdministratorFault.Lost, FaultOf(() => connection.Ask(Say("die"))), "A helper that went away in the middle.");
        using (var connection = Result(make(asked => Really(asked, Short)).Connect()))
        {
            Result(connection.Ask(Say("one")));
            Thread.Sleep(2500);
            Equal(AdministratorFault.Ended, FaultOf(() => connection.Ask(Say("two"))), "A helper that ended while nobody asked.");
        }
        Equal(AdministratorFault.Declined, FaultOf(() => make(_ => null).Connect()), "A No.");
        var time = Stopwatch.StartNew();
        Equal(AdministratorFault.Silent, FaultOf(() => make(_ => Process.Start(new ProcessStartInfo("cmd.exe", "/c exit") { UseShellExecute = false, CreateNoWindow = true })).Connect()), "A program that never comes.");
        Check(time.Elapsed < TimeSpan.FromSeconds(10), "Nobody should wait for a program that is gone already.");

        // Somebody else finds the name first, and stays or leaves again while Windows still asks.
        foreach (int stays in (int[])[1000, 0])
        {
            var second = make(asked =>
            {
                var stranger = new NamedPipeClientStream(".", asked.Arguments.Split(' ')[1], PipeDirection.InOut);
                stranger.Connect(5000);
                if (stays == 0) stranger.Dispose();
                else _ = Task.Delay(stays).ContinueWith(_ => stranger.Dispose(), TaskScheduler.Default);
                Thread.Sleep(200);
                return Really(asked);
            });
            using var connection = Result(second.Connect());
            Equal("done one", Encoding.UTF8.GetString(Result(connection.Ask(Say("one")))), $"A stranger at the connection should be turned away, also one who stays {stays} ms.");
        }

        string beside = Path.Combine(folder, "version.dll");
        File.WriteAllText(beside, "");
        Equal(AdministratorFault.NotAlone, FaultOf(() => program.Connect()), "A library beside the helper.");
        File.Delete(beside);
        File.WriteAllText(Path.Combine(folder, "image.json"), "");
        Equal(null, FaultOf(async () => (await program.Connect()).Dispose()), "Other files beside the helper do no harm.");
        File.AppendAllText(program.Path, "!");
        Equal(AdministratorFault.Changed, FaultOf(() => program.Connect()), "A changed helper.");
        File.Delete(program.Path);
        Equal(AdministratorFault.Missing, FaultOf(() => program.Connect()), "No helper.");
    });

    /// <summary>What the person sees of it: a No is calm, and a lost program is not a failure.</summary>
    private static void AdministratorInAWindow() => WithHelper((_, make) =>
    {
        bool agrees = false;
        var program = make(asked => agrees ? Really(asked) : null);
        byte[] order = Say("one");
        string answer = "";
        var step = AdministratorStep.Run("Attach the disk", program, () => order, got => answer = Encoding.UTF8.GetString(got));
        var (shell, _) = TestShell();
        using (var window = Show(shell))
        {
            shell.Open(new SidePanel { Title = "Disk", Body = step });
            window.Render();
            window.Invoke("Attach the disk");
            window.Until(() => step.State == AdministratorState.Declined, "The No did not arrive.");
            Check(order.All(one => one == 0), "The request should be wiped after the question.");
            (agrees, order) = (true, Say("one"));
            window.Invoke("Try again · Attach the disk");
            window.Until(() => step.State == AdministratorState.Done, "The work did not end.");
            Check(answer == "done one" && order.All(one => one == 0), $"The answer is \"{answer}\", or the request was not wiped.");

            var no = new Job("Work", async (job, stop) =>
            {
                agrees = false;
                using var connection = await program.Connect(0, null, stop);
            });
            no.Start();
            window.Until(() => !no.IsActive, "The job did not end.");
            Check(no.State == JobState.Stopped && no.Result == "You did not give permission.", $"A No in a job: {no.State}, {no.Result}");
            // What the job did before the question only the application knows.
            var later = new Job("Work", async (job, stop) =>
            {
                await job.AddStep("Copy").Run(() => Task.CompletedTask);
                await job.AddStep("Attach").Run(async () => { using var connection = await program.Connect(0, null, stop); });
            }) { StoppedWords = "Not attached. What was copied stays." };
            later.Start();
            window.Until(() => !later.IsActive, "The job did not end.");
            Check(later.State == JobState.Stopped && later.Result == "Not attached. What was copied stays.", $"A No in a later step: {later.State}, {later.Result}");
            var lost = new Job("Work", async (job, stop) =>
            {
                agrees = true;
                using var connection = await program.Connect(0, null, stop);
                await connection.Ask(Say("die"), job, stop);
            });
            lost.Start();
            window.Until(() => !lost.IsActive, "The job did not end.");
            Check(lost.State == JobState.Unknown && lost.Problem.StartsWith("The program with permission ended without an answer", StringComparison.Ordinal), $"A lost program in a job: {lost.State}, {lost.Problem}");

            shell.ClosePanel();
            // The work is done and the application fails afterwards. Another press would do the work twice.
            agrees = true;
            order = Say("one");
            byte[]? given = null;
            var failing = AdministratorStep.Run("Attach the other disk", program, () => order, got =>
            {
                given = got;
                throw new InvalidOperationException("The list cannot be read.");
            });
            shell.Open(new SidePanel { Title = "Other disk", Body = failing });
            window.Render();
            Escapes(window, () => window.Invoke("Attach the other disk"), "The list cannot be read.", "The error of the application was lost.");
            window.Render();
            Check(failing.State == AdministratorState.Done && !Parts<BusyButton>(failing).Any(button => button.IsVisible && AutomationProperties.GetName(button).Contains("Attach", StringComparison.Ordinal)), $"The work is done, and the step says {failing.State}.");
            Check(given is { Length: > 0 } && given.All(one => one == 0), "The answer should be wiped, also after an error.");
            shell.ClosePanel();

            // Nobody knows what was done, so the person has to look first.
            order = Say("die");
            var unknown = AdministratorStep.Run("Attach the third disk", program, () => order);
            shell.Open(new SidePanel { Title = "Third disk", Body = unknown });
            window.Render();
            window.Invoke("Attach the third disk");
            window.Until(() => unknown.State == AdministratorState.Failed, "The lost program was not noticed.");
            window.Render();
            string[] offers = [.. Parts<BusyButton>(unknown).Where(button => button.IsVisible).Select(AutomationProperties.GetName)];
            Check(unknown.Job?.State == JobState.Unknown && offers.Contains("Attach the third disk") && !offers.Any(words => words.StartsWith("Try again", StringComparison.Ordinal)), "To say Try again tells the person that they need not look: " + string.Join('|', offers));
            shell.ClosePanel();

            var command = new Command("Remove it", async () =>
            {
                agrees = false;
                using var connection = await program.Connect();
            });
            int failures = 0;
            void Count(Exception error) => failures++;
            Command.Failed += Count;
            try { command.Run().Wait(TimeSpan.FromSeconds(1)); window.Until(() => Parts<Notice>(shell).Any(notice => notice is { IsVisible: true, Outcome: Outcome.Cancelled }), "A No should be a calm message."); }
            finally { Command.Failed -= Count; }
            Equal(0, failures, "A No is no error.");
        }
    });
}
