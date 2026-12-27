using System.Runtime.ExceptionServices;
using System.Security.Cryptography;

namespace Jsy.Desktop;

/// <summary>
/// The application's end of the connection to the program that works with the rights of an administrator. It can ask one thing after another without another question of Windows.
/// Dispose it when nothing more is needed. The program then ends.
/// </summary>
public sealed class AdministratorConnection : IDisposable
{
    private readonly Stream stream;
    private readonly IDisposable? process;
    private readonly Talk talk;
    private readonly byte[]? only;
    private readonly SemaphoreSlim turn = new(1);
    private int asked;

    /// <param name="only">The digest of the one request that the question of Windows was about. Null allows any and several.</param>
    internal AdministratorConnection(Stream stream, IDisposable? process, string program, byte[]? only = null) =>
        (this.stream, this.process, Program, this.only, talk) = (stream, process, program, only, new Talk(stream));

    /// <summary>The name of the file, for messages.</summary>
    public string Program { get; }

    /// <summary>
    /// Ask for one piece of work and wait for the answer. A second request waits for the first. Without an answer there is an <see cref="AdministratorException"/>, and its Fault says whether something can have happened.
    /// </summary>
    /// <param name="request">What to do, in a form that both ends understand, for example JSON. It is in no log and on no command line. The array is yours: when a secret is in it, wipe it afterwards.</param>
    /// <param name="report">Hears how far the work is, for example the Job in the window. When it throws, the work is stopped, and its error comes when the program has ended the work.</param>
    /// <param name="stop">Asks the program to stop. It then ends with an <see cref="OperationCanceledException"/>, or with the answer when the work was done already. A program that does not listen ends itself after 20 seconds. For a limit in time give a <see cref="CancellationTokenSource"/> with one.</param>
    public async Task<byte[]> Ask(byte[] request, IWorkReport? report = null, CancellationToken stop = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await turn.WaitAsync(stop).ConfigureAwait(false);
        try
        {
            int number = ++asked;
            if (only is not null && (number > 1 || !SHA256.HashData(request).AsSpan().SequenceEqual(only))) throw new InvalidOperationException("The person gave the permission for another request.");
            if (!await talk.Send(Word.Request, number, request).ConfigureAwait(false)) throw new AdministratorException(AdministratorFault.Ended, Program);
            using var asking = stop.Register(() => _ = talk.Send(Word.Stop, number));
            bool begun = false;
            ExceptionDispatchInfo? deaf = null;
            while (await talk.Read().ConfigureAwait(false) is { } message)
            {
                if (message.Number != number) continue;
                switch (message.Word)
                {
                    case Word.Begun: begun = true; break;
                    case Word.News when report is not null && deaf is null:
                        try { AdministratorWork.Tell(report, message.Content); }
                        catch (Exception error)
                        {
                            // Whoever asked believes that nothing goes on after this. So the work ends first.
                            deaf = ExceptionDispatchInfo.Capture(error);
                            await talk.Send(Word.Stop, number).ConfigureAwait(false);
                        }
                        break;
                    case Word.Answer or Word.Stopped or Word.Failed when deaf is not null: deaf.Throw(); break;
                    case Word.Answer: return message.Content;
                    case Word.Stopped: throw new OperationCanceledException(stop);
                    case Word.Failed:
                        using (var reader = new BinaryReader(new MemoryStream(message.Content))) throw new AdministratorException(Program, reader.ReadString(), reader.ReadString());
                }
            }
            throw new AdministratorException(begun ? AdministratorFault.Lost : AdministratorFault.Ended, Program);
        }
        finally { turn.Release(); }
    }

    public void Dispose()
    {
        stream.Dispose();
        process?.Dispose();
    }
}
