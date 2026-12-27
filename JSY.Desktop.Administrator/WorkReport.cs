namespace Jsy.Desktop;

/// <summary>
/// What a piece of work says about itself while it runs. <see cref="AdministratorWork"/> has it in the helper and a Job in the window, so the same work can run in either.
/// From any thread.
/// </summary>
public interface IWorkReport
{
    /// <summary>How far it is. Report as often as you like.</summary>
    void Report(double done, double total, string unit = "bytes");

    /// <summary>What happens now, for example the name of a file.</summary>
    void Say(string words);

    /// <summary>A line for the log. Write no secrets.</summary>
    void Write(string line, bool isError = false);
}
