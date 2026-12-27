namespace Jsy.Desktop;

/// <summary>What the program with the rights of an administrator says while it works. From any thread.</summary>
public sealed class AdministratorWork : IWorkReport
{
    private enum Kind : byte { Progress, Now, Line }

    private readonly Talk talk;
    private readonly int number;
    private long shown;

    internal AdministratorWork(Talk talk, int number) => (this.talk, this.number) = (talk, number);

    /// <inheritdoc/>
    public void Report(double done, double total, string unit = "bytes")
    {
        // Ten times a second is enough for the eye. The last one always goes.
        long now = Environment.TickCount64;
        if (done < total && now - Volatile.Read(ref shown) < 100) return;
        Volatile.Write(ref shown, now);
        Send(writer =>
        {
            writer.Write((byte)Kind.Progress);
            writer.Write(done);
            writer.Write(total);
            writer.Write(unit);
        });
    }

    /// <inheritdoc/>
    public void Say(string words) => Send(writer =>
    {
        writer.Write((byte)Kind.Now);
        writer.Write(words);
    });

    /// <inheritdoc/>
    public void Write(string line, bool isError = false) => Send(writer =>
    {
        writer.Write((byte)Kind.Line);
        writer.Write(line);
        writer.Write(isError);
    });

    private void Send(Action<BinaryWriter> write) => talk.Send(Word.News, number, Talk.News(write)).GetAwaiter().GetResult();

    /// <summary>The other end: hand one piece of news on.</summary>
    internal static void Tell(IWorkReport report, byte[] news)
    {
        using var reader = new BinaryReader(new MemoryStream(news));
        switch ((Kind)reader.ReadByte())
        {
            case Kind.Progress: report.Report(reader.ReadDouble(), reader.ReadDouble(), reader.ReadString()); break;
            case Kind.Now: report.Say(reader.ReadString()); break;
            case Kind.Line: report.Write(reader.ReadString(), reader.ReadBoolean()); break;
        }
    }
}
