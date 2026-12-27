using System.Windows;
using System.Windows.Controls;
using Jsy.Desktop;

namespace Gallery;

/// <summary>One task in the middle of the window, as an application shows it before anything else is open. There is no vault and the password goes nowhere.</summary>
public sealed class VaultPage : Grid
{
    private readonly PasswordBox password = new();
    private readonly Field field;
    private readonly Stack form;
    private readonly TaskPage page;

    public VaultPage()
    {
        field = new Field(Lang.Say("_Password"), password, Lang.Say("Any text opens this example."));
        var open = new Button { Content = Lang.Say("Open"), IsDefault = true };
        open.SetResourceReference(StyleProperty, "Primary");
        open.Click += (_, _) => Open();
        var file = new PanelLine("vault", Lang.Say("Personal keys"), Lang.Say(@"D:\Vaults\{0}.vault", Lang.Say("Personal keys"))) { IsBoxed = true };
        MenuItem Vault(string name) => MenuButton.Item("vault", name, () => (file.Title, file.Detail) = (name, Lang.Say(@"D:\Vaults\{0}.vault", name)));
        file.End = new MenuButton(Lang.Say("Other vaults"), () =>
        [
            MenuButton.Heading(file.Detail, Lang.Say("Backed up 12 December. Changed since then."), State.Caution),
            Vault(Lang.Say("Personal keys")), Vault(Lang.Say("Work")), Vault(Lang.Say("Family"))
        ]) { Content = Lang.Say("Other vaults") };
        form = new Stack(new PageTitle(Lang.Say("Open your vault"), Lang.Say("Example only. Nothing on this computer is opened.")), file,
            field, Choice.Tick(Lang.Say("Remember on this computer"), Lang.Say("Windows asks for your face or PIN the next time.")), open);
        page = new TaskPage(form);
        Children.Add(page);
    }

    private async void Open()
    {
        field.Error = password.Password.Length == 0 ? Lang.Say("Enter the password.") : "";
        if (field.Error.Length > 0)
        {
            password.Focus();
            return;
        }
        password.Clear();
        page.Content = new EmptyPage("vaultOpen", Lang.Say("Opening the vault"), Lang.Say("This takes a moment.")) { IsRunning = true };
        await Task.Delay(1500);
        var close = new Button { Content = Lang.Say("Close the vault") };
        close.Click += (_, _) => page.Content = form;
        page.Content = new EmptyPage("vaultOpen", Lang.Say("The vault is open"), Lang.Say("It is empty, because this is an example."), close);
    }
}
