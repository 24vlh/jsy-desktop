using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// Every command of the page and the window in one list, to find by typing. Ctrl+Shift+P opens it, Enter runs the first one and Escape leaves everything as it was.
/// The commands that were used last come first.
/// </summary>
public static class CommandSearch
{
    private const string Kept = "lastCommands";
    private const int Remembered = 8, Most = 50;
    private static List<string>? last;
    private static Sheet? open;

    /// <summary>Open the search over the window, or close it when it is open.</summary>
    public static void Open(AppShell shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        if (open is { IsOpen: true } && open.Shell == shell) open.IsOpen = false;
        else if (shell.Content is Panel host) (open = new Sheet(shell, host)).IsOpen = true;
    }

    /// <summary>The commands that were used last, by their words, over all starts of the application.</summary>
    private static List<string> Last => last ??= [.. AppStart.Current?.Data.Get<string[]>(Kept, []) ?? []];

    private static void Remember(Command command)
    {
        Last.Remove(command.Words);
        Last.Insert(0, command.Words);
        if (Last.Count > Remembered) Last.RemoveRange(Remembered, Last.Count - Remembered);
        AppStart.Current?.Data.Set(Kept, Last.ToArray());
    }

    private static List<Command> Collect(AppShell shell)
    {
        IEnumerable<Command> all = shell.Commands;
        if (shell.Front is null)
        {
            var reachable = shell.Pages.Where(page => !page.IsHidden).ToArray();
            var pages = reachable.Select((page, i) => new Command(Lang.Say("commands.page", page.Name), () =>
                {
                    shell.Page = page;
                    page.Tab.Focus();
                }, "arrowRight", i < 9 ? $"Ctrl+{i + 1}" : ""))
                .Where((_, i) => reachable[i] != shell.Page);
            all = (shell.Page?.Commands ?? []).Concat(all);
            if (shell.Page?.Refresh is { } refresh) all = all.Append(refresh);
            all = all.Concat(pages);
        }
        return [.. all.Where(command => !command.IsHidden).Distinct()];
    }

    /// <summary>Small letters without accents, so "sterge" finds "Șterge".</summary>
    private static string Plain(string text)
    {
        var plain = new StringBuilder();
        foreach (char letter in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark) plain.Append(char.ToLowerInvariant(letter));
        return plain.ToString().Trim();
    }

    /// <summary>How well the words fit what was typed. 0 is best, and null does not fit.</summary>
    private static int? Fit(string words, string typed)
    {
        if (typed.Length == 0 || words.StartsWith(typed, StringComparison.Ordinal)) return 0;
        string[] have = words.Split(' ', StringSplitOptions.RemoveEmptyEntries), want = typed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (want.All(part => have.Any(word => word.StartsWith(part, StringComparison.Ordinal)))) return 1;
        if (want.All(part => words.Contains(part, StringComparison.Ordinal))) return 2;
        // "ak" finds "Add key".
        return typed.Length > 1 && string.Concat(have.Select(word => word[0])).StartsWith(typed, StringComparison.Ordinal) ? 3 : null;
    }

    private sealed class Sheet : Popup
    {
        private readonly Panel host;
        public AppShell Shell { get; }
        private readonly UIElement? before = Accessibility.Focused();
        private readonly List<Command> all;
        private readonly SearchField field = new(Lang.Say("commands.search"));
        private readonly ListBox list = new() { Focusable = false, BorderThickness = default, Background = Brushes.Transparent, Padding = default };
        private readonly TextBlock none = Words.Body(Lang.Say("commands.none"), muted: true);

        public Sheet(AppShell shell, Panel host)
        {
            (this.host, Shell) = (host, shell);
            all = Collect(shell);
            list.MaxHeight = Math.Max(160, host.ActualHeight * .55);
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            AutomationProperties.SetName(list, Lang.Say("commands.list"));
            none.Margin = new Thickness(10, 6, 10, 6);
            field.Margin = new Thickness(0, 0, 0, 8);
            DockPanel.SetDock(field, Dock.Top);
            var content = new DockPanel { Margin = new Thickness(9), Children = { field, new Grid { Children = { list, none } } } };
            var box = new ContentControl { Width = Math.Min(600, Math.Max(300, host.ActualWidth - 8)) };
            box.SetResourceReference(StyleProperty, "JsyDropDown");
            box.Content = content;
            (Child, AllowsTransparency, StaysOpen, PlacementTarget, Placement) = (box, true, false, host, PlacementMode.Custom);
            CustomPopupPlacementCallback = (popup, target, _) => [new(new Point((target.Width - popup.Width) / 2, target.Height * .07), PopupPrimaryAxis.None)];
            DropPopup.FeelTheRestingPointer(this);
            field.TextChanged += (_, _) => Fill();
            content.PreviewKeyDown += Keys;
            host.Children.Add(this);
            Fill();
        }

        protected override void OnOpened(EventArgs e)
        {
            base.OnOpened(e);
            Dispatcher.BeginInvoke(() =>
            {
                field.Focus();
                Read();
            }, DispatcherPriority.Input);
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            if (open == this) open = null;
            bool held = Keyboard.FocusedElement is null or Window || Accessibility.Holds(Child);
            host.Children.Remove(this);
            // Who pressed somewhere else has the keyboard there.
            if (held && !(before is { IsVisible: true } && before.Focus())) Accessibility.FocusFirst(host);
        }

        private void Fill()
        {
            string typed = Plain(field.Text);
            var found = all.Select((command, i) => (Command: command, Fit: Fit(Plain(command.Words), typed), Used: Last.IndexOf(command.Words), Place: i))
                .Where(item => item.Fit is not null)
                .OrderBy(item => item.Command.Off is not null || item.Command.IsBusy).ThenBy(item => item.Fit).ThenBy(item => item.Used < 0 ? Remembered : item.Used).ThenBy(item => item.Place)
                .Take(Most).Select(item => Line(item.Command)).ToArray();
            list.ItemsSource = found;
            list.SelectedIndex = found.Length > 0 ? 0 : -1;
            none.Visibility = found.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
            list.Visibility = found.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Read();
        }

        private ListBoxItem Line(Command command)
        {
            string off = command.Off ?? (command.IsBusy ? Lang.Say("command.busy") : "");
            var words = new LineWords(command.Words, off);
            if (off.Length > 0) words.First.SetResourceReference(TextBlock.ForegroundProperty, "text-muted");
            var sign = new Symbol(Symbol.Exists(command.Glyph) ? command.Glyph : "", 20);
            // A red command takes all its colours from the row, which is filled with red when it is chosen.
            bool danger = command.IsDanger && off.Length == 0;
            if (!danger) sign.SetResourceReference(Control.ForegroundProperty, "text-muted");
            var keys = Words.Small(command.Keys, muted: !danger);
            keys.TextWrapping = TextWrapping.NoWrap;
            var line = new ListBoxItem { Content = new Leading(sign, new Ends(words, keys), 30), Tag = command, Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            line.SetResourceReference(StyleProperty, "JsyMenuRow");
            Theme.SetIsDanger(line, danger);
            AutomationProperties.SetName(line, string.Join(" · ", new[] { command.Words, command.Keys, off }.Where(text => text.Length > 0)));
            line.PreviewMouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                Run(line);
            };
            return line;
        }

        private void Keys(object sender, KeyEventArgs e)
        {
            var (key, with) = (e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers);
            int step = with != ModifierKeys.None ? 0 : key switch { Key.Up => -1, Key.Down => 1, Key.PageUp => -6, Key.PageDown => 6, _ => 0 };
            if (step != 0) Move(step);
            else if (key == Key.Escape || key == Key.P && with == (ModifierKeys.Control | ModifierKeys.Shift)) IsOpen = false;
            else if (key == Key.Enter && with == ModifierKeys.None)
            {
                if (!e.IsRepeat && list.SelectedItem is ListBoxItem line) Run(line);
            }
            // Tab has nowhere to go. The shortcuts of the window wait until the search is closed, those of the field work.
            else if (key != Key.Tab && (key is not (>= Key.F1 and <= Key.F24) || with == ModifierKeys.Alt) &&
                (with is not (ModifierKeys.Control or (ModifierKeys.Control | ModifierKeys.Shift)) || key is Key.A or Key.C or Key.V or Key.X or Key.Z or Key.Y or Key.Left or Key.Right or Key.Home or Key.End or Key.Back or Key.Delete)) return;
            e.Handled = true;
        }

        private void Move(int step)
        {
            int count = list.Items.Count;
            if (count == 0) return;
            int next = list.SelectedIndex + step;
            // One step past an end begins again at the other one.
            list.SelectedIndex = Math.Abs(step) == 1 ? (next + count) % count : Math.Clamp(next, 0, count - 1);
            list.ScrollIntoView(list.SelectedItem);
            Read();
        }

        /// <summary>The keyboard stays in the field, so a screen reader is told what Enter would do.</summary>
        private void Read()
        {
            if (!IsOpen) return;
            string words = list.SelectedItem is ListBoxItem line ? AutomationProperties.GetName(line) : none.Text;
            UIElementAutomationPeer.FromElement(field)?.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, words, "command");
        }

        private void Run(ListBoxItem line)
        {
            var command = (Command)line.Tag;
            if (command.Off is not null || command.IsBusy)
            {
                // The reason stands in the line. It is read again.
                list.SelectedItem = line;
                Read();
                return;
            }
            Remember(command);
            IsOpen = false;
            // The keyboard is back where it was, so a result or an error comes to the right place.
            Dispatcher.BeginInvoke(() => _ = command.Run(before), DispatcherPriority.Input);
        }
    }
}
