using System.Runtime.CompilerServices;
using System.Windows.Threading;

namespace Jsy.Desktop;

/// <summary>
/// An error that only the code of the application can have made, for example a control that the work of a <see cref="Job"/> reads in its own thread. For the person it looks like every other failure:
/// something did not work. So whoever turns an error into words for the person asks here too. The application writes a mistake into its log, and a check fails with it.
/// </summary>
internal static class Mistake
{
    private static readonly ConditionalWeakTable<Exception, object> told = [];

    /// <summary>One was made, on whatever thread. It comes once for each error. The second value says that the log has it already.</summary>
    public static event Action<Exception, bool>? Made;

    /// <summary>
    /// Nothing outside the program brings such an error, no file, no disk and no other program. A key that is not there is none of them, because that is how a damaged file shows itself.
    /// An error that the application itself has words for, in <see cref="Job.Explain"/>, is none either.
    /// </summary>
    public static bool Is(Exception error) =>
        (error is NullReferenceException or IndexOutOfRangeException or InvalidCastException or ArgumentNullException or ArgumentOutOfRangeException or NotImplementedException or DivideByZeroException
            || IsOfAnotherThread(error)) && Job.Explain?.Invoke(error) is not { Length: > 0 };

    /// <summary>Look at an error that otherwise only the person would see. Call it before the work counts as ended.</summary>
    /// <param name="isLogged">It stands in the log already.</param>
    public static void Look(Exception error, bool isLogged = false)
    {
        while (error is AggregateException { InnerExceptions: [var only] }) error = only;
        // The same error can end a step, its job and the command that waits for both.
        if (Is(error) && told.TryAdd(error, error)) Made?.Invoke(error, isLogged);
    }

    /// <summary>"The calling thread cannot access this object." WPF has no kind of its own for it, and its words follow the language of Windows.</summary>
    private static bool IsOfAnotherThread(Exception error) =>
        error is InvalidOperationException && error.TargetSite is { } place && place.DeclaringType == typeof(Dispatcher) && place.Name.Contains(nameof(Dispatcher.VerifyAccess), StringComparison.Ordinal);
}
