using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace Jsy.Desktop;

/// <summary>
/// The program of the application that works with the rights of an administrator. Before it starts, its file is compared with the digest that the application knows,
/// and nobody can change the file between that and the start. Both talk through a connection with a random name that is open only to this user and to administrators,
/// and the application talks only with the program that it started itself. When the application goes, the program ends.
/// </summary>
public sealed partial class AdministratorProgram
{
    private const int Refused = 1223;
    private const string Mark = "--administrator";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30), ToStop = TimeSpan.FromSeconds(20), ToRead = TimeSpan.FromSeconds(5);
    private readonly byte[] digest;

    /// <param name="path">
    /// The full path. Build the program as one trimmed file with .NET inside (PublishSingleFile, SelfContained, PublishTrimmed) and don't let it unpack anything. Such a file takes the libraries of Windows only from the folder of Windows.
    /// A NativeAOT program does that with <c>&lt;LinkerArg Include="/DEPENDENTLOADFLAG:0x800"/&gt;</c>. With .NET in a folder of its own, the digest would not cover what really runs.
    /// </param>
    /// <param name="sha256">The SHA-256 of the file as 64 hexadecimal digits. Build it into the application, and don't read it from a file beside the program.</param>
    public AdministratorProgram(string path, string sha256)
    {
        Path = System.IO.Path.IsPathFullyQualified(path ?? "") && !path!.StartsWith(@"\\", StringComparison.Ordinal) ? path : throw new ArgumentException("Supply a full path on this computer.", nameof(path));
        digest = sha256 is { Length: 64 } ? Convert.FromHexString(sha256) : throw new ArgumentException("Supply 64 hexadecimal digits.", nameof(sha256));
    }

    public string Path { get; }

    /// <summary>For tests: starts the program in place of Windows and its question. A null in place of the process means that the person said No.</summary>
    public Func<ProcessStartInfo, Process?>? Starter { get; init; }

    private string Name => System.IO.Path.GetFileName(Path);

    /// <summary>
    /// Ask Windows for the permission and connect. When the application has these rights already, Windows does not ask.
    /// A No is an <see cref="AdministratorException"/> with <see cref="AdministratorFault.Declined"/>.
    /// </summary>
    /// <param name="window">The handle of the window that the question belongs to. With it the question comes to the front.</param>
    /// <param name="only">The one request that the permission is for. The program then takes this one and no other, also when something in the application was changed after the question. Null allows any and several.</param>
    /// <param name="stop">Ends the waiting for the program. The question of Windows can't be taken back, so while it is open this waits for the answer. After a Yes the program then ends without any work.</param>
    public async Task<AdministratorConnection> Connect(nint window = 0, byte[]? only = null, CancellationToken stop = default)
    {
        stop.ThrowIfCancellationRequested();
        using var file = Open();
        if (!CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(file, stop).ConfigureAwait(false), digest)) throw new AdministratorException(AdministratorFault.Changed, Name);
        if (HasNeighbour()) throw new AdministratorException(AdministratorFault.NotAlone, Name);
        byte[]? agreed = only is null ? null : SHA256.HashData(only);
        string name = NewName();
        var pipe = Listen(name);
        Process? process = null;
        try
        {
            // The file stays open, so what was compared is what starts.
            process = await Raise($"{Mark} {name} {Environment.ProcessId} {(agreed is null ? "" : Convert.ToHexString(agreed))}".TrimEnd(), window).ConfigureAwait(false)
                ?? throw new AdministratorException(AdministratorFault.Declined, Name);
            await Meet(pipe, process.Id, process.WaitForExitAsync, Patience, stop).ConfigureAwait(false);
            return new AdministratorConnection(pipe, process, Name, agreed);
        }
        catch
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
            process?.Dispose();
            throw;
        }
    }

    private FileStream Open()
    {
        try { return new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.Asynchronous | FileOptions.SequentialScan); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw new AdministratorException(AdministratorFault.Missing, Name); }
    }

    /// <summary>Windows takes the libraries that a program names from its own folder first, before the program can say anything about it.</summary>
    private bool HasNeighbour() => Directory.EnumerateFileSystemEntries(System.IO.Path.GetDirectoryName(Path)!).Select(System.IO.Path.GetFileName).Any(name =>
        System.IO.Path.GetExtension(name) is { } ending && (ending.Equals(".dll", StringComparison.OrdinalIgnoreCase) || ending.Equals(".drv", StringComparison.OrdinalIgnoreCase))
        || name!.Equals(Name + ".local", StringComparison.OrdinalIgnoreCase) || name.Equals(Name + ".manifest", StringComparison.OrdinalIgnoreCase));

    /// <summary>Nobody can guess it and wait there first.</summary>
    internal static string NewName() => "jsy-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

    internal static NamedPipeServerStream Listen(string name)
    {
        // The person can enter the password of another account, which is an administrator but not this user.
        // Windows counts the right to write as the right to make another instance of the pipe, and without it such an account could not come in.
        var security = new PipeSecurity();
        const PipeAccessRights Both = PipeAccessRights.ReadWrite | PipeAccessRights.CreateNewInstance;
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User!, Both, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), Both, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.WriteThrough | PipeOptions.FirstPipeInstance, 0, 0, security);
    }

    /// <summary>Windows holds this thread until the person answers, so it is one of its own.</summary>
    private Task<Process?> Raise(string arguments, nint window)
    {
        var start = new ProcessStartInfo(Path, arguments)
        {
            UseShellExecute = true, Verb = Environment.IsPrivilegedProcess ? "" : "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Environment.SystemDirectory,
            ErrorDialog = window != 0, ErrorDialogParentHandle = window
        };
        var answer = new TaskCompletionSource<Process?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { answer.SetResult(Starter is { } own ? own(start) : Process.Start(start) ?? throw new AdministratorException(AdministratorFault.Silent, Name)); }
            catch (Win32Exception error) when (error.NativeErrorCode == Refused) { answer.SetResult(null); }
            catch (Exception error) { answer.SetException(error); }
        }) { IsBackground = true, Name = "Administrator" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return answer.Task;
    }

    /// <summary>Wait for the program that was started. Another one that finds the name is turned away.</summary>
    /// <param name="end">Waits for the end of the program.</param>
    internal async Task Meet(NamedPipeServerStream pipe, int process, Func<CancellationToken, Task> end, TimeSpan patience, CancellationToken stop)
    {
        using var late = CancellationTokenSource.CreateLinkedTokenSource(stop);
        late.CancelAfter(patience);
        _ = Watch();
        while (true)
        {
            try { await pipe.WaitForConnectionAsync(late.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new AdministratorException(AdministratorFault.Silent, Name); }
            catch (IOException)
            {
                // Somebody came while Windows asked and has left already. The stream knows nobody that it could turn away, so Windows does it.
                if (!DisconnectNamedPipe(pipe.SafePipeHandle)) throw;
                continue;
            }
            if (GetNamedPipeClientProcessId(pipe.SafePipeHandle, out int found) && found == process)
            {
                await late.CancelAsync().ConfigureAwait(false);
                return;
            }
            pipe.Disconnect();
        }

        // Nobody has to wait for a program that is gone already.
        async Task Watch()
        {
            try
            {
                await end(late.Token).ConfigureAwait(false);
                await late.CancelAsync().ConfigureAwait(false);
            }
            // Windows can refuse to have a program with more rights watched. That is no end, and then only the time counts.
            catch (Exception error) when (error is OperationCanceledException or ObjectDisposedException or InvalidOperationException or Win32Exception) { }
        }
    }

    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out int process);

    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out int process);

    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DisconnectNamedPipe(SafePipeHandle pipe);

    /// <summary>True in the program itself, when the application started it. Otherwise a person did, and the program can say what it is for.</summary>
    public static bool IsAsked(string[] arguments) => arguments is [Mark, _, _] or [Mark, _, _, { Length: 64 }];

    /// <summary>
    /// The other end, in the program itself: do what the application asks, one request after another, until it closes the connection. It returns the code for the end of the program.
    /// Check every request there as if a stranger had sent it. What is allowed is a decision of the application.
    /// When the application stops the work or goes away, the token asks for the end, and after 20 seconds the program ends in any case.
    /// </summary>
    /// <param name="work">
    /// Gets the request and gives the answer, of 16 MB at most. Both are wiped afterwards, so copy what you keep.
    /// The message of an exception reaches the person and the log, so never quote the request in one, for example a password or a value that could not be read.
    /// </param>
    /// <param name="idle">How long it waits for another request before it gives its rights back. Ten minutes when you say nothing.</param>
    public static Task<int> Serve(string[] arguments, Func<byte[], AdministratorWork, CancellationToken, Task<byte[]>> work, TimeSpan? idle = null)
    {
        NativeFiles.OnlyFromWindows();
        ArgumentNullException.ThrowIfNull(work);
        return IsAsked(arguments) && int.TryParse(arguments[2], NumberStyles.None, CultureInfo.InvariantCulture, out int process)
            ? Serve(arguments[1], process, arguments.ElementAtOrDefault(3), work, idle ?? TimeSpan.FromMinutes(10), ToStop, () => Environment.Exit(3)) : Task.FromResult(2);
    }

    /// <param name="only">The digest of the one request that the permission is for.</param>
    /// <param name="end">Ends the program while the work still runs.</param>
    internal static async Task<int> Serve(string name, int process, string? only, Func<byte[], AdministratorWork, CancellationToken, Task<byte[]>> work, TimeSpan idle, TimeSpan toStop, Action end)
    {
        // The application may only see who this is. It can't act with these rights.
        using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.WriteThrough, TokenImpersonationLevel.Identification);
        try { await pipe.ConnectAsync(10000).ConfigureAwait(false); }
        catch (Exception error) when (error is TimeoutException or IOException or UnauthorizedAccessException) { return 2; }
        if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out int found) || found != process) return 2;

        var talk = new Talk(pipe);
        int code = 0;
        var next = talk.Read();
        while (await Task.WhenAny(next, Task.Delay(idle)).ConfigureAwait(false) == next && await next.ConfigureAwait(false) is { } message)
        {
            next = talk.Read();
            // A wish to stop that comes after the answer means nothing any more.
            if (message.Word != Word.Request) continue;
            if (only is not null && !only.Equals(Convert.ToHexString(SHA256.HashData(message.Content)), StringComparison.OrdinalIgnoreCase)) return 2;
            // Nobody is there any more who could hear what was done.
            if (!await talk.Send(Word.Begun, message.Number).ConfigureAwait(false)) return code;
            using var stop = new CancellationTokenSource();
            var doing = Task.Run(() => Do(message, stop.Token));
            while (await Task.WhenAny(doing, next).ConfigureAwait(false) == next)
            {
                // No message means that the application went away.
                var heard = await next.ConfigureAwait(false);
                // The application asks for more only when it has the answer. So this work is over up to its last steps, and the request is the next one.
                if (heard is { Word: Word.Request }) break;
                if (heard is not null) next = talk.Read();
                if (heard is { } other && (other.Word != Word.Stop || other.Number != message.Number)) continue;
                await stop.CancelAsync().ConfigureAwait(false);
                if (await Task.WhenAny(doing, Task.Delay(toStop)).ConfigureAwait(false) != doing)
                {
                    end();
                    return 3;
                }
                break;
            }
            code = await doing.ConfigureAwait(false);
            // The application closes the connection after it has read the answer.
            if (only is not null) idle = ToRead;
            only = only is null ? null : "";
        }
        return code;

        async Task<int> Do(Message message, CancellationToken stop)
        {
            byte[] answer;
            try { answer = await work(message.Content, new AdministratorWork(talk, message.Number), stop).ConfigureAwait(false) ?? []; }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                await talk.Send(Word.Stopped, message.Number).ConfigureAwait(false);
                return 0;
            }
            catch (Exception error) { return await Fail(error.Message, error.ToString()).ConfigureAwait(false); }
            finally { CryptographicOperations.ZeroMemory(message.Content); }
            try
            {
                // The work is done, and whoever reads this must not think that it is not.
                if (answer.Length > Talk.Longest) return await Fail("The work is done, but its answer is longer than 16 MB.", "").ConfigureAwait(false);
                await talk.Send(Word.Answer, message.Number, answer).ConfigureAwait(false);
                return 0;
            }
            finally { CryptographicOperations.ZeroMemory(answer); }

            async Task<int> Fail(string words, string details)
            {
                await talk.Send(Word.Failed, message.Number, Talk.News(writer =>
                {
                    writer.Write(Short(words));
                    writer.Write(Short(details));
                })).ConfigureAwait(false);
                return 1;
            }
        }

        static string Short(string text) => text.Length > 100_000 ? text[..100_000] : text;
    }
}
