using System.Windows.Controls;
using Jsy.Desktop;

namespace Gallery;

/// <summary>What an application shows about keys, certificates and its own work: logs, fingerprints, validity, trust and the permission of Windows. All data is invented.</summary>
public sealed class FactsPage
{
    private const string Trusted = "SHA256:Qm3fT7xKp2LwZr9vBn4sYd6HgJc8RtUa1EoXi5MkWq0", Shown = "SHA256:Qm3fT7xKp2LwZr9vVe7sYd6HgJc8RtUa1Eo2i5Mktz4";
    private readonly AppShell shell;
    private readonly LogView log = new() { Height = 360 };
    private int turn;

    public FactsPage(AppShell shell)
    {
        this.shell = shell;
        Page = new ListPage(new Stack(
            Words.Title(Lang.Say("Facts and logs")),
            Words.Body(Lang.Say("Everything here is an example. No key, certificate or program on this computer is used."), muted: true),
            Words.Heading(Lang.Say("A log")), Logs(), log,
            Words.Heading(Lang.Say("A file for support")), Support(),
            Words.Heading(Lang.Say("Permission from Windows")), Permission(),
            Words.Heading(Lang.Say("Fingerprints")), Prints(),
            Words.Heading(Lang.Say("Validity")), Dates(),
            Words.Heading(Lang.Say("Who vouches for whom")), Chains(),
            Words.Heading(Lang.Say("A value that hides")), new Fact(Lang.Say("Password of the server"), "correct horse battery staple") { IsSecret = true, CanCopy = true, ShowFor = TimeSpan.FromSeconds(10) },
            Words.Heading(Lang.Say("A step with an amount")), Amount()) { Gap = Gap.Usual });
        foreach (int line in Enumerable.Range(1, 60)) Write(line);
    }

    public ListPage Page { get; }

    private void Write(int line)
    {
        string file = Lang.Say("/data/projects/drawing-{0:00000}.svg", line);
        var (text, kind) = (line % 29, line % 13) switch
        {
            (0, _) => (Lang.Say("{0} could not be read: access denied", file), LogKind.Error),
            (_, 0) => (Lang.Say("{0} changed while it was copied, so it was copied again", file), LogKind.Warning),
            _ => (Lang.Say("copied  {0}", file), LogKind.Usual)
        };
        log.AddLine(text, kind);
    }

    private Cluster Logs()
    {
        int last = 60;
        var many = new Command(Lang.Say("Try 100,000 lines"), () => { foreach (int line in Enumerable.Range(last + 1, 100000)) Write(line); last += 100000; });
        var some = new Command(Lang.Say("Add a line every moment"), async () =>
        {
            for (int i = 0; i < 60; i++)
            {
                Write(++last);
                await Task.Delay(150);
            }
        });
        return new Cluster(some.Button(), many.Button(), new Command(Lang.Say("Empty the log"), log.Clear).Button());
    }

    private Button Support() => new Command(Lang.Say("Make a support file"), () =>
    {
        var file = new SupportFile("JSY Desktop Gallery", typeof(Theme).Assembly.GetName().Version!.ToString(3));
        file.Add("log.txt", () => string.Join('\n', Enumerable.Range(1, 400).Select(line => line % 40 == 0
            ? Lang.Say("{0:000}  connected to db.example.org as {1}", line, Environment.UserName) : Lang.Say(@"{0:000}  copied  {1}\drawing-{0:000}.svg", line, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)))));
        file.Add("settings.txt", () => "server = db.example.org\nbackup = web.example.org\nreport to = person@example.com\npassword = correct horse");
        file.LeaveOut(Lang.Say("server"), "db.example.org", "web.example.org");
        file.LeaveOut(Lang.Say("password"), "correct horse");
        file.Open(shell);
    }).Button();

    private Stack Permission()
    {
        // The first answer is No and the next one Yes, so every state can be seen.
        var trust = AdministratorStep.Ask(Lang.Say("Trust the certificate"), async () =>
        {
            await Task.Delay(3000);
            return ++turn % 2 == 0;
        }, isMain: false);
        trust.DoneWords = Lang.Say("Windows trusts the certificate now.");
        var changed = AdministratorStep.Run(Lang.Say("Start a changed program"), new AdministratorProgram(Environment.ProcessPath!, new string('0', 64)), () => [], isMain: false);
        return new Stack(Words.Body(Lang.Say("Samples, nothing changes on this PC. The first step is refused once and allowed the second time. The second belongs to a program that somebody changed, so it never starts.")), trust, changed);
    }

    private static Stack Prints() => new(
        new Fingerprint(Lang.Say("Fingerprint of the key"), Trusted),
        new Fingerprint(Lang.Say("SHA-256 of the file, short"), "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08") { IsShort = true },
        Words.Section(Lang.Say("A server shows another key")),
        new FingerprintComparison(Lang.Say("Trusted since 3 March 2026"), Trusted, Lang.Say("Shown by the server now"), Shown));

    private static Stack Dates()
    {
        DateTime now = Validity.Today ?? DateTime.Now;
        Validity Small(double from, double until) => new(now.AddDays(from), now.AddDays(until)) { IsSmall = true };
        return new Stack(
            new Validity(now.AddDays(-353), now.AddDays(12)),
            new PanelLine("certificate", "files.example.org", end: Small(-100, 265)),
            new PanelLine("certificate", "mail.example.org", end: Small(-83, 7)),
            new PanelLine("certificate", "old.example.org", end: Small(-368, -3)),
            new PanelLine("certificate", "next.example.org", end: Small(2, 92)),
            new PanelLine("certificate", Lang.Say("Ends in 20 seconds"), end: new Validity(now.AddDays(-1), now.AddSeconds(20)) { IsSmall = true }),
            new PanelLine("certificate", Lang.Say("Without dates"), end: new Validity(null, null) { IsSmall = true }));
    }

    private Stack Chains()
    {
        DateTime now = DateTime.Now;
        TrustLink Link(string title, double from, double until) => new(title, now.AddDays(from), now.AddDays(until)) { Open = () => shell.Tell(Outcome.Information, Lang.Say("The details of {0} would open here.", title)) };
        return new Stack(
            new TrustChain(Link(Lang.Say("Example Root"), -900, 2700), Link(Lang.Say("Example Issuer 2"), -300, 700), Link("files.example.org", -30, 60)) { TrustedBy = "Windows" },
            Words.Section(Lang.Say("A broken one")),
            new TrustChain(Link(Lang.Say("Workshop Root"), -900, 2700), Link(Lang.Say("Workshop Issuer"), -700, 30) with { Problem = Lang.Say("Its signature was not made by the certificate above it.") }, Link("printer.workshop.example", -30, 60)) { TrustedBy = "" });
    }

    private static Stack Amount()
    {
        const double size = 42.1 * 1024 * 1024 * 1024;
        var step = new ProgressStep(Lang.Say("Copy the disk"), StepState.Waiting);
        var start = new Command(Lang.Say("Start the step"), async () =>
        {
            step.State = StepState.Running;
            for (int i = 0; i <= 400; i++)
            {
                step.Report(size * i / 400, size);
                await Task.Delay(100);
            }
            step.State = StepState.Complete;
        });
        return new Stack(step, start.Button());
    }
}
