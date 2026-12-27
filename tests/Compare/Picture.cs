using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

/// <summary>A picture with three bytes for each point. It reads and writes PNG with eight bits for each colour, without a package.</summary>
internal sealed record Picture(int Width, int Height, byte[] Colours)
{
    private static readonly byte[] Mark = [137, 80, 78, 71, 13, 10, 26, 10];

    public static Picture Read(string file)
    {
        byte[] all = File.ReadAllBytes(file), palette = [];
        int width = 0, height = 0, kind = 0;
        using var packed = new MemoryStream();
        for (int at = Mark.Length; at < all.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(all.AsSpan(at));
            var data = all.AsSpan(at + 8, length);
            switch (Encoding.ASCII.GetString(all, at + 4, 4))
            {
                case "IHDR":
                    (width, height, kind) = (BinaryPrimitives.ReadInt32BigEndian(data), BinaryPrimitives.ReadInt32BigEndian(data[4..]), data[9]);
                    if (data[8] != 8 || data[12] != 0) throw new NotSupportedException($"{file} has another form of PNG.");
                    break;
                case "PLTE": palette = data.ToArray(); break;
                case "IDAT": packed.Write(data); break;
            }
            at += 12 + length;
        }
        int size = kind switch { 2 => 3, 6 => 4, 0 or 3 => 1, _ => throw new NotSupportedException($"{file} has another form of PNG.") };
        packed.Position = 0;
        byte[] plain = Unfilter(packed, width * size, height, size), colours = new byte[width * height * 3];
        for (int point = 0; point < width * height; point++)
            for (int part = 0; part < 3; part++)
                colours[point * 3 + part] = kind == 3 ? palette[plain[point] * 3 + part] : plain[point * size + (size == 1 ? 0 : part)];
        return new(width, height, colours);
    }

    /// <summary>Every line of a PNG says how it was changed to be packed better.</summary>
    private static byte[] Unfilter(Stream packed, int line, int height, int size)
    {
        var raw = new byte[(line + 1) * height];
        using (var open = new ZLibStream(packed, CompressionMode.Decompress)) open.ReadExactly(raw);
        var plain = new byte[line * height];
        for (int row = 0; row < height; row++)
        {
            int from = row * (line + 1), own = row * line, filter = raw[from++];
            for (int i = 0; i < line; i++)
            {
                int left = i >= size ? plain[own + i - size] : 0, up = row > 0 ? plain[own + i - line] : 0, corner = i >= size && row > 0 ? plain[own + i - line - size] : 0;
                plain[own + i] = (byte)(raw[from + i] + filter switch { 1 => left, 2 => up, 3 => (left + up) / 2, 4 => Nearest(left, up, corner), _ => 0 });
            }
        }
        return plain;
    }

    private static int Nearest(int left, int up, int corner)
    {
        int guess = left + up - corner, one = Math.Abs(guess - left), two = Math.Abs(guess - up), three = Math.Abs(guess - corner);
        return one <= two && one <= three ? left : two <= three ? up : corner;
    }

    public Picture Part(int left, int top, int width, int height)
    {
        var part = new Picture(width, height, new byte[width * height * 3]);
        for (int row = 0; row < height; row++) Array.Copy(Colours, ((top + row) * Width + left) * 3, part.Colours, row * width * 3, width * 3);
        return part;
    }

    /// <summary>Two pictures of one height with a red line between them.</summary>
    public static Picture Beside(Picture one, Picture other)
    {
        const int gap = 12;
        int width = one.Width + gap + other.Width;
        var pair = new Picture(width, one.Height, new byte[width * one.Height * 3]);
        for (int row = 0; row < one.Height; row++)
        {
            for (int i = 0; i < gap; i++) pair.Colours[(row * width + one.Width + i) * 3] = 255;
            Array.Copy(one.Colours, row * one.Width * 3, pair.Colours, row * width * 3, one.Width * 3);
            Array.Copy(other.Colours, row * other.Width * 3, pair.Colours, (row * width + one.Width + gap) * 3, other.Width * 3);
        }
        return pair;
    }

    public void Write(string file)
    {
        var head = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(head, Width);
        BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), Height);
        (head[8], head[9]) = (8, 2);
        using var packed = new MemoryStream();
        using (var zip = new ZLibStream(packed, CompressionLevel.Fastest, true))
            for (int row = 0; row < Height; row++)
            {
                zip.WriteByte(0);
                zip.Write(Colours, row * Width * 3, Width * 3);
            }
        using var stream = File.Create(file);
        stream.Write(Mark);
        Chunk(stream, "IHDR", head);
        Chunk(stream, "IDAT", packed.ToArray());
        Chunk(stream, "IEND", []);
    }

    private static void Chunk(Stream stream, string kind, byte[] data)
    {
        byte[] body = [.. Encoding.ASCII.GetBytes(kind), .. data];
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        stream.Write(number);
        stream.Write(body);
        uint check = uint.MaxValue;
        foreach (byte one in body)
        {
            check ^= one;
            for (int bit = 0; bit < 8; bit++) check = (check & 1) != 0 ? check >> 1 ^ 0xEDB88320 : check >> 1;
        }
        BinaryPrimitives.WriteUInt32BigEndian(number, ~check);
        stream.Write(number);
    }
}
