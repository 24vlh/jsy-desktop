namespace Jsy.Desktop;

/// <summary>How a program with the rights of an administrator ended without an answer.</summary>
public enum AdministratorFault
{
    /// <summary>The person said No to Windows. Nothing was done.</summary>
    Declined,
    /// <summary>The file isn't there or can't be read. Nothing was done.</summary>
    Missing,
    /// <summary>The file is not the one that the application was built with. Nothing was done.</summary>
    Changed,
    /// <summary>
    /// Somebody put a library beside it, which Windows could load with these rights. Nothing was done.
    /// This looks once, before Windows asks. What keeps such a library out afterwards is how the program was built, see <see cref="AdministratorProgram(string, string)"/>.
    /// </summary>
    NotAlone,
    /// <summary>It was started and did not come to the connection. Nothing was done.</summary>
    Silent,
    /// <summary>It had ended before it took this request, for example because nobody asked it anything for a while. Nothing was done, and a new connection can ask again.</summary>
    Ended,
    /// <summary>It went away in the middle, so nobody knows what it did. Look before you ask again.</summary>
    Lost,
    /// <summary>It said that the work failed. The message is its own.</summary>
    Failed
}

/// <summary>Why there is no answer from the program with the rights of an administrator. In a window the message has the language of the person.</summary>
public sealed class AdministratorException : Exception
{
    private readonly string? own;

    /// <param name="program">The name of the file.</param>
    public AdministratorException(AdministratorFault fault, string program) => (Fault, Program) = (fault, program);

    internal AdministratorException(string program, string message, string details) : this(AdministratorFault.Failed, program) => (own, Details) = (message, details);

    public AdministratorFault Fault { get; }
    public string Program { get; }

    /// <summary>What the program itself knows about its failure, for the log.</summary>
    public string Details { get; } = "";

    /// <summary>Made when somebody reads it, so it has the language of the window.</summary>
    public override string Message => own ?? Say(Fault, Program);

    internal static Func<AdministratorFault, string, string> Say { get; set; } = (fault, program) => fault switch
    {
        AdministratorFault.Declined => "Permission was not given. Nothing was changed.",
        AdministratorFault.Missing => $"{program} is missing or can't be read.",
        AdministratorFault.Changed => $"{program} is not the file that belongs to this application, so it was not started.",
        AdministratorFault.NotAlone => $"There is a library beside {program} that does not belong to it, so it was not started.",
        AdministratorFault.Silent => $"{program} did not answer. Nothing was changed.",
        AdministratorFault.Ended => $"{program} had ended already. Nothing was changed.",
        AdministratorFault.Lost => $"{program} ended without an answer. Check what it did before you try again.",
        _ => $"{program} failed."
    };
}
