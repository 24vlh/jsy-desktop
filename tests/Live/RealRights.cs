using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Controls;
using Jsy.Desktop;
using Microsoft.Win32;

/// <summary>
/// The helper of tests/Helper, started through Windows. The other checks start theirs without it, so only these two cross the border between a usual program and one with the rights of an administrator.
/// </summary>
internal static partial class LiveChecks
{
    private const string WithRights = "--with-rights=", WithQuestion = "--with-question=";
    private static string realHelper = "";

    /// <summary>The helper alone in a folder, as an application delivers it, and the program that knows its digest.</summary>
    private static void WithRealHelper(Action<AdministratorProgram> work)
    {
        Check(!Environment.IsPrivilegedProcess, "This program has the rights already, so Windows gives none.");
        var folder = Directory.CreateTempSubdirectory("jsy-helper");
        try
        {
            string file = Path.Combine(folder.FullName, Path.GetFileName(realHelper));
            File.Copy(realHelper, file);
            work(new AdministratorProgram(file, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))));
        }
        finally { folder.Delete(true); }
    }

    /// <summary>Windows takes its time here, so this waits longer than Until.</summary>
    private static void Within(int seconds, Fixture window, Func<bool> met, string otherwise)
    {
        var time = Stopwatch.StartNew();
        while (!met() && time.Elapsed.TotalSeconds < seconds) window.Wait(TimeSpan.FromMilliseconds(100));
        Check(met(), otherwise);
    }

    private static bool HelperRuns() => Process.GetProcessesByName(Path.GetFileNameWithoutExtension(realHelper)).Length > 0;

    /// <summary>Nobody can say Yes in a VM. Where an administrator has set that Windows gives the rights without a question, everything after a Yes can still be seen.</summary>
    private static void RealRights() => WithRealHelper(program =>
    {
        object? asks = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "ConsentPromptBehaviorAdmin", null);
        Check(asks is 0, "Windows would ask, and nobody can answer here. RELEASING.md says how to change that on a test computer.");
        string answer = "";
        var step = AdministratorStep.Run("Attach the disk", program, () => Say("which rights"), got => answer = Encoding.UTF8.GetString(got));
        var (shell, _) = TestShell();
        using var window = Show(shell);
        shell.Open(new SidePanel { Title = "Disk", Body = step });
        window.Render();
        window.Invoke("Attach the disk");
        Within(40, window, () => step.State is not (AdministratorState.Ready or AdministratorState.Asking or AdministratorState.Working), "The work did not end.");
        Equal((AdministratorState.Done, "administrator"), (step.State, answer), "The helper did not work with the rights of an administrator.");
        Within(10, window, () => !HelperRuns(), "The permission was for one request, and the helper still runs.");

        using (var connection = Result(program.Connect()))
        {
            using (var stop = new CancellationTokenSource(500))
                Throws<OperationCanceledException>(() => Result(connection.Ask(Say("wait"), null, stop.Token)), "Work with the rights cannot be stopped.");
            Equal("administrator", Encoding.UTF8.GetString(Result(connection.Ask(Say("which rights")))), "After a stop the helper has no answer.");
            Equal(AdministratorFault.Failed, FaultOf(() => connection.Ask(Say("something else"))), "A request that the helper does not know.");
        }
        Within(10, window, () => !HelperRuns(), "Without the application the helper still runs.");
    });

    /// <summary>Somebody says No to the real question. A program cannot do that, because Windows shows it on a screen of its own.</summary>
    private static void RealQuestion() => WithRealHelper(program =>
    {
        var step = AdministratorStep.Run("Attach the disk", program, () => Say("which rights"));
        var (shell, _) = TestShell();
        using var window = Show(shell);
        shell.Open(new SidePanel { Title = "Disk", Body = step });
        window.Render();
        window.Invoke("Attach the disk");
        Within(30, window, () => Process.GetProcessesByName("consent").Length > 0, "Windows does not ask.");
        Console.WriteLine("Windows asks. Answer No.");
        Equal(AdministratorState.Asking, step.State, "The step does not say that Windows asks.");
        Within(80, window, () => step.State != AdministratorState.Asking, "Nobody answered.");
        Equal(AdministratorState.Declined, step.State, "A No came as something else.");
        window.Render();
        Check(!HelperRuns() && window.Find("Try again · Attach the disk") is not null, "After a No the same button should try again, and nothing should run.");
    });
}
