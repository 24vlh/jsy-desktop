using System.Net;
using System.Windows.Controls;
using Jsy.Desktop;

namespace Gallery;

/// <summary>Three tasks with their checks: a login, a certificate and a backup. Nothing is stored and no server is asked.</summary>
public sealed class FormsPage
{
    private readonly AppShell shell;
    private readonly KeyTime keys = new();
    private readonly CheckBox slow = Choice.Switch(Lang.Say("Show slow answers"), Lang.Say("Each check takes four seconds. You can go on typing meanwhile."));
    private readonly Fact vault = new(Lang.Say("Keys"), Lang.Say("Locked (keys)"));
    private readonly Command lockKeys;
    private SidePanel? login, certificate, backup;

    /// <param name="lockAll">Covers the whole window. It is in the search for commands too.</param>
    public FormsPage(AppShell shell, Command lockAll)
    {
        this.shell = shell;
        lockKeys = new Command(Lang.Say("Lock the keys"), keys.Lock, "lock") { Off = Lang.Say("The keys are locked.") };
        keys.Changed += () =>
        {
            vault.Value = keys.Until is { } until ? Lang.Say("Keys open until {0:HH:mm}", until) : Lang.Say("Locked (keys)");
            lockKeys.Off = keys.IsOpen ? null : Lang.Say("The keys are locked.");
        };
        Page = new ListPage(new Stack(
            Words.Title(Lang.Say("Forms")),
            Words.Body(Lang.Say("A field says what is wrong when you leave it, and the main button shows what is missing. When you close a panel, everything but passwords stays."), muted: true),
            slow,
            new Cluster(
                new Command(Lang.Say("Add login"), () => { shell.Open(login ??= Login()); }, "add").Button(Look.Main, true),
                new Command(Lang.Say("Make certificate"), () => { shell.Open(certificate ??= Certificate()); }, "certificate").Button(symbol: true),
                new Command(Lang.Say("Plan backup"), () => { shell.Open(backup ??= Backup()); }, "backup").Button(symbol: true)),
            Words.Heading(Lang.Say("One password for several tasks")),
            Words.Body(Lang.Say("While the keys are open, “Add login” asks for no master password. They lock after ten minutes, or when you lock them."), muted: true),
            vault, new Cluster(lockKeys.Button(), lockAll.Button()),
            Words.Heading(Lang.Say("A code on paper")),
            Words.Body(Lang.Say("The way back when a password is forgotten. One side shows the code and prints it, the other side takes it from the paper."), muted: true),
            new Cluster(
                new Command(Lang.Say("Keep the code…"), () => { shell.Open(Keep()); }, "article").Button(symbol: true),
                new Command(Lang.Say("Enter the code…"), () => { shell.Open(Enter()); }, "keyboard").Button(symbol: true))));
    }

    public ListPage Page { get; }

    /// <summary>Invented. The last sign of each group checks the three before it, so a mistake shows at its group.</summary>
    public static readonly string[] Groups = [.. new[] { "7k3", "m9x", "2dw", "hp5", "r8t", "c4n", "v6j", "q1z" }.Select(group => group + CheckSign(group))];

    private static char CheckSign(string group)
    {
        const string signs = "0123456789abcdefghjkmnpqrstvwxyz";
        return signs[group.Select((sign, i) => signs.IndexOf(sign) * (2 * i + 3)).Sum() % signs.Length];
    }

    private SidePanel Keep()
    {
        var paper = new PaperCode(new PaperSheet(Lang.Say("Recovery code")) { Detail = Lang.Say("Vault Example, {0}", Lang.Date(DateTime.Today)), Lines = [Lang.Say("It opens the vault without the password."), Lang.Say("Keep it away from this computer, where nobody else finds it.")] },
            () => new Secret(string.Join(' ', Groups)));
        var done = new Command(Lang.Say("I have it on paper"), () =>
        {
            shell.ClosePanel();
            shell.Tell(Outcome.Verified, Lang.Say("Nothing was kept. This is an example."));
        }) { Off = Lang.Say("Print the code or write it down first.") };
        paper.Used += () => done.Off = null;
        var panel = new SidePanel { Title = Lang.Say("Keep the recovery code"), Detail = Lang.Say("A sample with an invented code."), Body = new Stack(Words.Body(Lang.Say("Whoever has this code can open the vault. The application does not keep it, so it can't show it later.")), paper) };
        panel.SetCommands(done);
        return panel;
    }

    private SidePanel Enter()
    {
        var code = new PaperCodeField(Lang.Say("_Recovery code"), help: Lang.Say("Type it from the paper. Capitals and spaces do not matter.")) { IsGroupGood = (_, group) => CheckSign(group[..3]) == group[3] };
        var form = new Form(code);
        var panel = new SidePanel { Title = Lang.Say("Open with the recovery code"), Body = form };
        panel.SetCommands(form.Submit(Lang.Say("Open the vault"), () =>
        {
            using var given = code.Take();
            using var right = new Secret(string.Concat(Groups));
            if (!given.Is(right))
            {
                code.Wrong();
                return;
            }
            shell.ClosePanel();
            shell.Tell(Outcome.Verified, Lang.Say("The code is right. This is an example."));
        }));
        return panel;
    }

    /// <summary>Escape and the cross keep what was entered. Only this button gives it up.</summary>
    private Command Cancel(Form form) => new(Lang.Say("Cancel"), () =>
    {
        form.Forget();
        shell.ClosePanel();
    });

    /// <summary>A slow check, a good answer, and a password that is wrong unless it is "synthetic".</summary>
    private SidePanel Login()
    {
        var server = new TextBox();
        var user = new TextBox { Text = "alex" };
        var address = new Field(Lang.Say("_Server"), server, Lang.Say("A name or an address, for example camera.example.net."));
        var name = new Field(Lang.Say("_User name"), user);
        var port = new NumberField(Lang.Say("_Port"), 1, 65535) { Value = 22 };
        var password = new SecretField(Lang.Say("_Master password"), SecretMode.Enter, Lang.Say("In this example it is “synthetic”.")) { Keys = keys };
        var form = new Form(address, new FieldPair(name, port, 320, 2), password);
        var panel = new SidePanel { Title = Lang.Say("Add login"), Body = form };

        form.Check(name, () => user.Text.Trim().Length == 0 ? Lang.Say("Enter the name that you use on the server.") : null);
        form.Check(address, () => server.Text.Trim().Length == 0 ? Lang.Say("Enter the name of the server.") : server.Text.Trim().Contains(' ') ? Lang.Say("A server name has no spaces.") : null);
        form.CheckLater(address, async stop =>
        {
            await Task.Delay(slow.IsChecked == true ? 4000 : 700, stop);
            return server.Text.StartsWith("old", StringComparison.OrdinalIgnoreCase) ? Lang.Say("No server answers at this address. “old” is the example for that.") : null;
        }, () => Lang.Say("Login {0}, server {1}, port {2}", user.Text.Trim(), server.Text.Trim(), $"{port.Value}"));

        var add = form.Submit(Lang.Say("Add login"), () =>
        {
            if (!keys.IsOpen)
            {
                using var given = password.Take();
                using var right = new Secret(Lang.Say("synthetic"));
                if (!given.Is(right))
                {
                    password.Wrong();
                    return;
                }
                keys.Open(TimeSpan.FromMinutes(10));
            }
            shell.ClosePanel();
            login = null;
            shell.Tell(Outcome.Verified, Lang.Say("Login for {0} added.", server.Text.Trim()));
        });
        form.Keep(Page);
        panel.SetCommands(Cancel(form), add);
        return panel;
    }

    /// <summary>Several values, a date with offers, known values with explanations and a new password.</summary>
    private SidePanel Certificate()
    {
        var names = new ListEditor(Lang.Say("_Names"), name => IPAddress.TryParse(name, out _) || Uri.CheckHostName(name.StartsWith("*.") ? name[2..] : name) == UriHostNameType.Dns ? null : Lang.Say("This is no server name or address."),
            Lang.Say("Type one, or paste many at once.")) { Values = ["www.example.net", "mail.example.net"] };
        var until = new DateField(Lang.Say("_Valid until")) { Least = DateTime.Today.AddDays(1), Most = DateTime.Today.AddYears(10), Value = DateTime.Today.AddYears(1) };
        until.OfferDays(90);
        until.OfferYears(1, 2, 5);
        var use = new ListEditor(Lang.Say("Use for"), [
            new KnownValue("serverAuth", Lang.Say("Server"), Lang.Say("A website or another server proves who it is.")),
            new KnownValue("clientAuth", Lang.Say("Client"), Lang.Say("A person or a program signs in with it.")),
            new KnownValue("emailProtection", Lang.Say("E-mail"), Lang.Say("Signs and encrypts messages.")),
            new KnownValue("codeSigning", Lang.Say("Programs"), Lang.Say("Shows who made a program."))]) { Values = ["serverAuth"] };
        var password = new SecretField(Lang.Say("New _password"), SecretMode.New, Lang.Say("It protects the file with the private key."));
        var again = new SecretField(Lang.Say("_Repeat password"), SecretMode.Repeat) { Of = password };
        var form = new Form(names, until, use, password, again);
        var panel = new SidePanel { Title = Lang.Say("Make certificate"), Body = form };
        form.Keep(Page);
        panel.SetCommands(Cancel(form), form.Submit(Lang.Say("Make certificate"), async () =>
        {
            using var secret = password.Take();
            await Task.Delay(1200);
            shell.ClosePanel();
            certificate = null;
            shell.Tell(Outcome.Verified, Lang.Count("Certificate for {0} names made. It is valid until {1}.", names.Values.Count, Lang.Date(until.Value!.Value)));
        }));
        return panel;
    }

    /// <summary>Numbers with units, folders, which can have a comma in their names, and a field that shows only while it is needed. What was typed there comes back with it.</summary>
    private SidePanel Backup()
    {
        var folders = new ListEditor(Lang.Say("_Folders"), folder => folder.StartsWith('/') ? null : Lang.Say("A folder begins with /."), Lang.Say("Paste a list with one folder in each line.")) { Dividers = "\r\n", Values = [Lang.Say("/data/projects"), Lang.Say("/data/pictures")] };
        var size = new NumberField(Lang.Say("_Space for backups"), 1, 2000, "GB") { Decimals = 1, Step = 10, Value = 100 };
        var days = new NumberField(Lang.Say("_Keep them for"), 1, 365) { UnitFor = days => Lang.Count("days", (long)days), Value = 30 };
        var place = new ComboBox { ItemsSource = (string[])[Lang.Say("A drive of this computer"), Lang.Say("A server")], SelectedIndex = 0 };
        var server = new TextBox();
        var address = new Field(Lang.Say("_Address"), server, Lang.Say("A name or an address, for example camera.example.net."));
        var shown = new Shown();
        var form = new Form(folders, new Field(Lang.Say("_Goes to"), place), shown.When(address, () => place.SelectedIndex == 1), size, days,
            new Field(Lang.Say("No_te"), new TextBox { AcceptsReturn = true }, Lang.Say("For whoever needs this backup one day.")));
        shown.Follows(place);
        form.Check(address, () => server.Text.Trim().Length == 0 ? Lang.Say("Enter the name of the server.") : null);
        var panel = new SidePanel { Title = Lang.Say("Plan backup"), Body = form };
        form.Keep(Page);
        panel.SetCommands(Cancel(form), form.Submit(Lang.Say("Plan backup"), () =>
        {
            if (size.Value > 500)
            {
                size.Error = Lang.Say("The drive has 500 GB free. Choose less, or another drive.");
                return;
            }
            shell.ClosePanel();
            backup = null;
            shell.Tell(Outcome.Verified, Lang.Count("{0} folders are backed up every day.", folders.Values.Count));
        }));
        return panel;
    }
}
