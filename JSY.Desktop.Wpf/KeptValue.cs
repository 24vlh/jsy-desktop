using System.Windows;

namespace Jsy.Desktop;

/// <summary>
/// A value that a control shows and somebody else keeps, for example a file or Windows. The control shows what counts and never only what was pressed.
/// A change can take a moment and can be refused. Until its end the wished value shows, then the true one, and a refusal says why.
/// </summary>
/// <param name="get">The value that counts now.</param>
/// <param name="set">Change it. The message of an exception is the reason why not. After an <see cref="OperationCanceledException"/> the control goes back without a word, because the person decided that.</param>
/// <param name="show">Put a value into the control.</param>
internal sealed class KeptValue<T>(Func<T> get, Func<T, Task> set, Action<T> show)
{
    private readonly T first = get();
    private T? wished;
    private int open;
    private bool showing;
    private Task last = Task.CompletedTask;

    /// <summary>While a change runs, the value that it leads to.</summary>
    public T Now => open > 0 ? wished! : get();

    /// <summary>It is not the value that it was at first.</summary>
    public bool Differs { get; private set; }

    /// <summary>Why the last change did not happen. Empty when it did.</summary>
    public string Problem { get; private set; } = "";

    /// <summary>A change runs that takes a moment.</summary>
    public bool IsBusy
    {
        get;
        private set
        {
            if (field == value) return;
            field = value;
            BusyChanged?.Invoke();
        }
    }

    public event Action? BusyChanged;

    /// <summary>The person chose another value, in this moment.</summary>
    public event Action? Chosen;

    /// <summary>The last of the changes has ended, whether it counts now or was refused.</summary>
    public event Action? Settled;

    /// <summary>Ask again and show the answer.</summary>
    public void Show()
    {
        showing = true;
        try { show(Now); }
        finally { showing = false; }
    }

    /// <summary>
    /// Ask whenever the control comes into view, and when the person comes back from another program, where they may have changed it. What was read then only shows, and nothing is set.
    /// </summary>
    /// <param name="shown">What else to say about the value each time.</param>
    public void Follow(FrameworkElement control, Action? shown = null) => _ = new Refresher(control, () =>
    {
        Show();
        shown?.Invoke();
    }).WhenActivated();

    /// <summary>The person pressed the control. Another wish has to wait for the answer to the first.</summary>
    public void Choose(T value)
    {
        if (showing) return;
        // The control can still show an older value, for example when another program changed it. What the person wants counts already then.
        if (open > 0 || Equals(value, Now))
        {
            Show();
            return;
        }
        Chosen?.Invoke();
        Put(value);
    }

    /// <summary>Change it, one after the other: Undo can come while Reset still works.</summary>
    public async void Put(T value) => await (last = Change(last, value));

    private async Task Change(Task before, T value)
    {
        open++;
        wished = value;
        Show();
        try
        {
            await before.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
            var work = set(value);
            if (!work.IsCompleted) IsBusy = true;
            await work;
            Problem = "";
        }
        catch (OperationCanceledException) { Problem = ""; }
        catch (Exception error)
        {
            Mistake.Look(error);
            // The old value still counts, so the control goes back to it.
            Problem = Lang.Say("settings.failed", error.Message);
        }
        if (--open > 0) return;
        IsBusy = false;
        try
        {
            Show();
            Differs = !Equals(get(), first);
        }
        // Nobody knows what counts now, and that belongs where the person pressed. A refusal says more.
        catch (Exception error)
        {
            Mistake.Look(error);
            if (Problem.Length == 0) Problem = $"{Lang.Say("refresh.failed")}: {error.Message}";
        }
        Settled?.Invoke();
    }
}

internal static class KeptValue
{
    /// <summary>The same for a change that is done at once.</summary>
    public static Func<T, Task> AtOnce<T>(Action<T> set)
    {
        ArgumentNullException.ThrowIfNull(set);
        return value =>
        {
            set(value);
            return Task.CompletedTask;
        };
    }
}
