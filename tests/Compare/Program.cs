// Compares two folders of pictures and says what changed between two builds. Runs on any system. Usage: Compare BEFORE AFTER OUT
// OUT gets one picture for each change, with the changed part before and after beside each other.
using System.Collections.Concurrent;

if (args.Length != 3)
{
    Console.WriteLine("Usage: Compare BEFORE AFTER OUT");
    return 2;
}
string to = Directory.CreateDirectory(args[2]).FullName;
var (before, after) = (Find(args[0]), Find(args[1]));
Console.WriteLine($"{before.Count} before, {after.Count} after");
foreach (string name in before.Keys.Except(after.Keys).Order()) Console.WriteLine($"{name}: only before");
foreach (string name in after.Keys.Except(before.Keys).Order()) Console.WriteLine($"{name}: only after");

int same = 0;
var changed = new ConcurrentDictionary<string, string>();
Parallel.ForEach(before.Keys.Intersect(after.Keys), new ParallelOptions { MaxDegreeOfParallelism = 4 }, name =>
{
    if (Difference(name, Picture.Read(before[name]), Picture.Read(after[name])) is { } words) changed[name] = words;
    else Interlocked.Increment(ref same);
});
Console.WriteLine($"{same} the same, {changed.Count} changed");
foreach (var (name, words) in changed.OrderBy(one => one.Key)) Console.WriteLine($"{name}: {words}");
return 0;

static Dictionary<string, string> Find(string folder) =>
    Directory.GetFiles(folder, "*.png", SearchOption.AllDirectories).ToDictionary(file => Path.GetRelativePath(folder, file).Replace('\\', '/'));

// Null when nobody could see a difference.
string? Difference(string name, Picture one, Picture other)
{
    if (one.Width != other.Width || one.Height != other.Height) return $"another size, {one.Width}x{one.Height} and {other.Width}x{other.Height}";
    int left = one.Width, top = one.Height, right = -1, bottom = -1, count = 0;
    for (int row = 0, at = 0; row < one.Height; row++)
        for (int column = 0; column < one.Width; column++, at += 3)
        {
            // Two runs draw the edges of letters a little differently.
            if (Near(at) && Near(at + 1) && Near(at + 2)) continue;
            count++;
            (left, top, right, bottom) = (Math.Min(left, column), Math.Min(top, row), Math.Max(right, column), Math.Max(bottom, row));
        }
    if (count == 0) return null;
    string words = $"{100d * count / one.Width / one.Height:0.00} % in {left},{top} to {right},{bottom}";
    const int edge = 24;
    (left, top, right, bottom) = (Math.Max(0, left - edge), Math.Max(0, top - edge), Math.Min(one.Width, right + edge), Math.Min(one.Height, bottom + edge));
    Picture.Beside(one.Part(left, top, right - left, bottom - top), other.Part(left, top, right - left, bottom - top)).Write(Path.Combine(to, name.Replace('/', '_')));
    return words;

    bool Near(int part) => Math.Abs(one.Colours[part] - other.Colours[part]) < 13;
}
