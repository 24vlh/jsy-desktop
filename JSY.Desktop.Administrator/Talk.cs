using System.Security.Cryptography;

namespace Jsy.Desktop;

internal enum Word : byte { Request = 1, Stop, Begun, News, Answer, Stopped, Failed }

/// <param name="Number">Of the request that it belongs to.</param>
internal readonly record struct Message(Word Word, int Number, byte[] Content);

/// <summary>Messages with their length in front. What went through here stays in no memory of its own.</summary>
internal sealed class Talk(Stream stream)
{
    public const int Longest = 1 << 24;
    private const int Head = 9;
    private readonly SemaphoreSlim turn = new(1);

    /// <summary>False when the other end is gone.</summary>
    public async Task<bool> Send(Word word, int number, ReadOnlyMemory<byte> content = default)
    {
        if (content.Length > Longest) throw new ArgumentException("A message has 16 MB at most.", nameof(content));
        byte[] frame = new byte[Head + content.Length];
        BitConverter.TryWriteBytes(frame, content.Length);
        frame[4] = (byte)word;
        BitConverter.TryWriteBytes(frame.AsSpan(5), number);
        content.CopyTo(frame.AsMemory(Head));
        await turn.WaitAsync().ConfigureAwait(false);
        try
        {
            await stream.WriteAsync(frame).ConfigureAwait(false);
            await stream.FlushAsync().ConfigureAwait(false);
            return true;
        }
        catch (Exception error) when (IsGone(error)) { return false; }
        finally
        {
            CryptographicOperations.ZeroMemory(frame);
            turn.Release();
        }
    }

    /// <summary>The next message, or null when the other end is gone or sends nonsense.</summary>
    public async Task<Message?> Read()
    {
        try
        {
            byte[] head = new byte[Head];
            await stream.ReadExactlyAsync(head).ConfigureAwait(false);
            int length = BitConverter.ToInt32(head);
            if (length is < 0 or > Longest) return null;
            byte[] content = new byte[length];
            await stream.ReadExactlyAsync(content).ConfigureAwait(false);
            return new((Word)head[4], BitConverter.ToInt32(head, 5), content);
        }
        catch (Exception error) when (IsGone(error)) { return null; }
    }

    private static bool IsGone(Exception error) => error is IOException or ObjectDisposedException or InvalidOperationException;

    /// <summary>One piece of news as bytes.</summary>
    public static byte[] News(Action<BinaryWriter> write)
    {
        using var memory = new MemoryStream();
        using (var writer = new BinaryWriter(memory)) write(writer);
        return memory.ToArray();
    }
}
