using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Jsy.Desktop;

/// <summary>A card, a drive or a token that can be plugged in, as the application found it.</summary>
/// <param name="Id">Stays the same while it is plugged in.</param>
/// <param name="Title">What a person recognises, for example "SanDisk Ultra, 64 GB".</param>
/// <param name="Detail">For example "E:, two volumes, 12 GB used".</param>
public sealed record Device(string Id, string Title, string Detail = "")
{
    /// <summary>Why it cannot be used, for example "Windows runs from this disk.". It shows, but nobody can choose it.</summary>
    public string Blocked { get; init; } = "";
}

/// <summary>
/// The devices that are plugged in now, to choose one. Call <see cref="Show"/> whenever something was plugged in or taken out.
/// What was there from the start is never chosen by itself. A good one that comes after that is, because the person has just plugged it in. When several come at once, nobody can know which one is meant, so the person chooses.
/// The application finds the devices and decides which are blocked.
/// </summary>
public sealed class DeviceChoice : StackPanel
{
    private static int made;
    private readonly string group = "devices" + ++made;
    private readonly Stack rows = new();
    private readonly TextBlock note = Words.Small("");
    private readonly Spinner ring = new() { Width = 16, Height = 16 };
    private readonly Leading waiting;
    private readonly string wait, removed;
    private readonly Dictionary<string, (Device Device, RadioButton Row)> known = [];
    private bool shown, byHand;

    /// <param name="wait">What to do while there is none, for example "Put the card into the reader."</param>
    /// <param name="removed">What to say when the chosen one is gone. Without words it says that the device was taken out.</param>
    public DeviceChoice(string wait, string removed = "")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wait);
        (this.wait, this.removed) = (wait, removed.Length > 0 ? removed : Lang.Say("device.removed"));
        ring.SetResourceReference(Control.ForegroundProperty, "accent");
        waiting = new Leading(ring, new Ends(note, new Slot()), 30);
        AutomationProperties.SetLiveSetting(note, AutomationLiveSetting.Polite);
        Children.Add(rows);
        Children.Add(new Slot(0, 8, 0, 0) { Child = waiting });
        Draw(wait);
    }

    /// <summary>The chosen device, or null.</summary>
    public Device? Chosen { get; private set; }

    /// <summary>Another device was chosen, or the chosen one is gone.</summary>
    public event Action? Changed;

    /// <summary>Everything that is plugged in now. Rows that stay keep the keyboard.</summary>
    public void Show(IEnumerable<Device> devices)
    {
        ArgumentNullException.ThrowIfNull(devices);
        Device[] now = [.. devices];
        var before = Chosen;
        foreach (string gone in known.Keys.Except(now.Select(device => device.Id)).ToArray())
        {
            if (known[gone].Row.IsKeyboardFocusWithin) Accessibility.HandOn(known[gone].Row);
            rows.Children.Remove(known[gone].Row);
            known.Remove(gone);
        }
        List<Device> fresh = [];
        for (int i = 0; i < now.Length; i++)
        {
            var device = now[i];
            if (!known.TryGetValue(device.Id, out var old))
            {
                old.Row = Choice.Pick(group, device.Title);
                old.Row.Checked += (_, _) => Take(device.Id, true);
                if (shown && device.Blocked.Length == 0) fresh.Add(device);
            }
            var row = old.Row;
            known[device.Id] = (device, row);
            Choice.Explain(row, device.Blocked.Length > 0 ? device.Blocked : device.Detail);
            Accessibility.Offer(row, on: device.Blocked.Length == 0, shows: true);
            if (rows.Children.IndexOf(row) == i) continue;
            rows.Children.Remove(row);
            rows.Children.Insert(i, row);
        }
        shown = true;
        if (before is not null && (!known.TryGetValue(before.Id, out var still) || still.Device.Blocked.Length > 0))
        {
            Chosen = null;
            byHand = false;
            foreach (var (_, row) in known.Values) row.IsChecked = false;
            Draw(removed);
        }
        // What the person chose by hand stays, also when another one comes.
        if (fresh.Count == 1 && !byHand) Take(fresh[0].Id, false);
        else if (Chosen is { } chosen) Chosen = known[chosen.Id].Device;
        if (Chosen is null && fresh.Count > 1) Draw(Lang.Say("device.several"));
        else if (Chosen is null && before is null) Draw(known.Count == 0 ? wait : "");
        if (before?.Id != Chosen?.Id) Changed?.Invoke();
    }

    private void Take(string id, bool pressed)
    {
        var (device, row) = known[id];
        if (Chosen?.Id == id) return;
        byHand = pressed;
        Chosen = device;
        if (pressed)
        {
            Draw("");
            Changed?.Invoke();
            return;
        }
        // Setting the button calls this method again, with the same device.
        row.IsChecked = true;
        Draw(Lang.Say("device.new", device.Title));
    }

    private void Draw(string words)
    {
        note.Text = words;
        ring.Visibility = Chosen is null ? Visibility.Visible : Visibility.Collapsed;
        waiting.Visibility = words.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (words.Length > 0) Accessibility.Announce(note);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RegionPeer(this, AutomationControlType.Group);
}
