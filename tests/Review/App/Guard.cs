using System.IO;
using Jsy.Desktop;

namespace FolderGuard;

/// <summary>How the last copy of a folder ended.</summary>
public enum CopyState { Saved, Failed, Never }

/// <summary>A folder that is kept safe.</summary>
public sealed record Kept(string Id, string Name, string Glyph, string Place, long Files, long Bytes, CopyState State, DateTime? Last);

/// <summary>One copy of one folder.</summary>
public sealed record Copy(DateTime Time, int Added, int Changed);

/// <summary>The drive with the copies.</summary>
public sealed record BackupDrive(string Name, string Letter, long Bytes, long Used)
{
    public long Free => Bytes - Used;
}

/// <summary>Something that happened.</summary>
public sealed record Happened(DateTime Time, State State, string What, string Detail);

/// <summary>Old copies of one folder that can go.</summary>
/// <param name="Which">How many and from when, for example "4 copies from before November".</param>
public sealed record OldCopies(string Folder, string Name, int Count, string Which, long Bytes);

/// <summary>What the window asks of the engine. The engine knows no window, and the window knows no files.</summary>
public interface IGuard
{
    IReadOnlyList<Kept> Folders { get; }
    BackupDrive Drive { get; }
    IReadOnlyList<Happened> History { get; }
    IReadOnlyList<OldCopies> Old { get; }
    /// <summary>The copies of a folder that a person can go back to, the newest first.</summary>
    IReadOnlyList<Copy> Copies(string folder);
    /// <summary>How much room the drive needs more for the folder that was not saved.</summary>
    long Missing { get; }
    /// <summary>How long the rest of the work takes, for example "about 3 minutes left".</summary>
    string Left { get; }
    DateTime Next { get; }
    event Action? Changed;

    /// <summary>A new round begins. All its copies have the time of its beginning.</summary>
    void Begin();
    /// <summary>The person stopped the round. These folders keep their copies from before.</summary>
    void Stopped(IReadOnlyList<Kept> waiting);
    Task Save(Kept folder, Job job, CancellationToken stop);
    Task DeleteOld(IEnumerable<OldCopies> copies);
    /// <summary>What a folder held at the time of this copy.</summary>
    /// <param name="path">Begins with the ID of a folder, for example "photos/2025". Empty stands for all folders.</param>
    Task<IReadOnlyList<ContentEntry>> Look(string path, DateTime copy, CancellationToken stop);
    /// <summary>Put files from a copy into a new folder. Nothing that is there gets replaced.</summary>
    /// <returns>How many files these were, with those inside the folders.</returns>
    Task<long> BringBack(IReadOnlyList<ContentEntry> files, DateTime copy);
}

/// <summary>What the invented data tells.</summary>
public enum Story { Well, Full, First }

/// <summary>Answers with invented data and can produce every state, so that each screen can be seen and tried without a drive. Its names have the language in which it was made.</summary>
public sealed class SampleGuard : IGuard
{
    private const long GB = 1L << 30, Needed = (long)(23.2 * GB);
    private static readonly DateTime Morning = DateTime.Today.AddHours(7.5);
    private readonly List<Kept> folders;
    private readonly List<Happened> history = [];
    private readonly List<OldCopies> old = [];
    private readonly Dictionary<string, List<Copy>> copies;
    private readonly string? hold;
    private DateTime round = Morning;
    private int saved;

    /// <param name="hold">The work stops in the middle of this folder, so that a picture shows it.</param>
    public SampleGuard(Story story = Story.Well, string? hold = null)
    {
        this.hold = hold;
        long whole = 500_000_000_000;
        Drive = new BackupDrive(Lang.Say("Backup drive"), "F:", whole, whole - (long)((story == Story.Full ? 10.2 : story == Story.First ? 412 : 170) * GB));
        if (story == Story.First)
        {
            folders =
            [
                new("documents", Lang.Say("Documents"), "article", Lang.Say(@"D:\Documents"), 4_218, 12_400_000_000, CopyState.Never, null),
                new("pictures", Lang.Say("Pictures"), "gallery", Lang.Say(@"D:\Pictures"), 2_406, 9_200_000_000, CopyState.Never, null),
                new("desktop", Lang.Say("Desktop"), "laptop", Lang.Say(@"D:\Desktop"), 63, 430_000_000, CopyState.Never, null)
            ];
            copies = folders.ToDictionary(each => each.Id, _ => new List<Copy>());
            return;
        }
        bool full = Full = story == Story.Full;
        folders =
        [
            new("documents", Lang.Say("Documents"), "article", Lang.Say(@"D:\Documents"), 4_218, 12_400_000_000, CopyState.Saved, Morning),
            new("invoices", Lang.Say("Invoices"), "invoice", Lang.Say(@"D:\Studio\Invoices"), 1_204, 1_100_000_000, CopyState.Saved, Morning),
            new("photos", Lang.Say("Photos"), "gallery", Lang.Say(@"D:\Photos"), 9_310, 86_200_000_000, CopyState.Saved, Morning),
            new("drawings", Lang.Say("Drawings for the new studio"), "edit", Lang.Say(@"D:\Studio\Drawings"), 3_377, 41_000_000_000, full ? CopyState.Failed : CopyState.Saved, full ? Morning.AddDays(-1) : Morning),
            new("music", Lang.Say("Music"), "audio", Lang.Say(@"E:\Music"), 4_021, 28_700_000_000, CopyState.Saved, Morning)
        ];
        // Every day for a month, then the first day of each month. Two days ago the drive was not there. The second number gives every folder other amounts.
        int year = DateTime.Today.Year;
        copies = folders.Zip((int[])[9, 8, 6, 27, 5]).ToDictionary(each => each.First.Id, each => new List<Copy>(Enumerable.Range(0, 30).Where(day => day != 2 && !(day == 0 && each.First.State == CopyState.Failed)).Select(day => new Copy(Morning.AddDays(-day), (day * 7 + each.Second * 5) % 31, (day * 3 + each.Second) % 5))));
        foreach (int month in Enumerable.Range(1, 11).Reverse()) foreach (string id in (string[])["documents", "photos"]) copies[id].Add(new(new DateTime(year, month, 1).AddHours(7.5), 40 + month, month));
        foreach (int month in Enumerable.Range(2, 11).Reverse()) copies["documents"].Add(new(new DateTime(year - 1, month, 1).AddHours(7.5), 30 + month, month));
        // The work on the studio began in summer.
        foreach (int month in (int[])[11, 10, 9, 8, 7]) copies["drawings"].Add(new(new DateTime(year, month, 1).AddHours(7.5), 20 + month, 3));
        int autumn = copies["drawings"].Count(copy => copy.Time < new DateTime(year, 11, 1)), spring = copies["photos"].Count(copy => copy.Time < new DateTime(year, 7, 1)), past = copies["documents"].Count(copy => copy.Time.Year < year);
        old.Add(new("drawings", Lang.Say("Drawings for the new studio"), autumn, Lang.Count("{0} copies from before November", autumn), 41 * GB));
        old.Add(new("photos", Lang.Say("Photos"), spring, Lang.Count("{0} copies from before July", spring), 9 * GB));
        old.Add(new("documents", Lang.Say("Documents"), past, Lang.Count("{0} copies from last year", past), 2 * GB));
        static string New(int files, double size) => Lang.Count("{0} new files, {1} GB, compared", files, size);
        if (full)
        {
            history.Add(new(Morning, State.Error, Lang.Say("{0} wasn't saved", Lang.Say("Drawings for the new studio")), Lang.Say("The backup drive had no room for it.")));
            history.Add(new(Morning, State.Active, Lang.Count("{0} other folders saved", 4), New(214, 3.1)));
        }
        else history.Add(new(Morning, State.Active, Lang.Count("{0} folders saved", 5), New(214, 3.1)));
        history.AddRange(
        [
            new(Morning.AddDays(-1), State.Active, Lang.Count("{0} folders saved", 5), New(96, 1.4)),
            new(Morning.AddDays(-2), State.Caution, Lang.Say("Skipped"), Lang.Say("The backup drive wasn't connected. The next copy caught up.")),
            new(Morning.AddDays(-3), State.Active, Lang.Count("{0} folders saved", 5), New(341, 6.8)),
            new(Morning.AddDays(-4).AddHours(4), State.Active, Lang.Count("{0} files brought back", 3), Lang.Say("From {0}, into {1}", Lang.Say("Invoices"), Lang.Say(@"Desktop\Brought back"))),
            new(Morning.AddDays(-4), State.Active, Lang.Count("{0} folders saved", 5), New(58, 0.7))
        ]);
    }

    private bool Full { get; set; }
    public IReadOnlyList<Kept> Folders => folders;
    public BackupDrive Drive { get; private set; }
    public IReadOnlyList<Happened> History => history;
    public IReadOnlyList<OldCopies> Old => old;
    public IReadOnlyList<Copy> Copies(string folder) => copies[folder];
    public long Missing => Full ? Needed - Drive.Free : 0;
    public string Left { get; private set; } = "";
    public DateTime Next => Morning.AddDays(1);
    public event Action? Changed;

    public void Begin() => (round, saved) = (DateTime.Now, 0);

    public void Stopped(IReadOnlyList<Kept> waiting)
    {
        if (waiting.Count == 0) return;
        string who = waiting.Count == 1 ? Lang.Say("{0} wasn't copied.", waiting[0].Name) : Lang.Count("{1} and {0} more folders weren't copied.", waiting.Count - 1, waiting[0].Name);
        history.Insert(0, new(DateTime.Now, State.Caution, Lang.Say("Stopped by you"), who));
        saved = 0;
        Changed?.Invoke();
    }

    public async Task Save(Kept folder, Job job, CancellationToken stop)
    {
        long files = Math.Max(1, folder.Last is null ? folder.Files : folder.Files / 29);
        Left = folder.Bytes > 50 * GB ? Lang.Say("about {0} left", Lang.Duration(TimeSpan.FromMinutes(3))) : Lang.Say("less than a minute left");
        await job.AddStep(Lang.Say("Find what changed")).Run(() => Task.Delay(150, stop));
        await job.AddStep(Lang.Count("Copy {0:N0} files", files)).Run(async () =>
        {
            double all = folder.State switch { CopyState.Failed => Needed, CopyState.Never => folder.Bytes, _ => folder.Bytes / 12d };
            for (int part = 0; part <= 40; part++)
            {
                job.Report(all * part / 40, all);
                job.Say($"{folder.Name} {part * files / 40 + 1:000}");
                job.Write(Lang.Say("copied {0} of {1}", part * files / 40 + 1, files));
                if (folder.Id == hold && part == 17) await Task.Delay(Timeout.Infinite, stop);
                await Task.Delay(folder.Id == "photos" ? 60 : 12, stop);
            }
        });
        await job.AddStep(Lang.Say("Compare the copies")).Run(() => Task.Delay(200, stop));
        lock (folders)
        {
            // The first copy of a folder needs its whole size, a later one only what is new.
            Drive = Drive with { Used = Drive.Used + folder.State switch { CopyState.Failed => Needed, CopyState.Never => folder.Bytes, _ => 0 } };
            folders[folders.FindIndex(each => each.Id == folder.Id)] = folder with { State = CopyState.Saved, Last = round };
            copies[folder.Id].Insert(0, new(round, (int)files, 2));
            // One round is one line, however many folders it saves.
            if (saved++ > 0) history.RemoveAt(0);
            history.Insert(0, new(round, State.Active, saved == 1 ? Lang.Say("{0} saved", folder.Name) : Lang.Count("{0} folders saved", saved), Lang.Say("Every file was compared.")));
        }
        Changed?.Invoke();
        job.DoneWords = Lang.Say("{0} is saved. Every file was compared.", folder.Name);
    }

    public Task DeleteOld(IEnumerable<OldCopies> gone)
    {
        var all = gone.ToArray();
        foreach (var each in all)
        {
            old.Remove(each);
            copies[each.Folder].RemoveRange(copies[each.Folder].Count - each.Count, each.Count);
            Drive = Drive with { Used = Drive.Used - each.Bytes };
        }
        Full = false;
        history.Insert(0, new(DateTime.Now, State.Active, Lang.Count("{0} old copies deleted", all.Sum(each => each.Count)), Lang.Say("{0} are free again.", Lang.Size(all.Sum(each => each.Bytes)))));
        Changed?.Invoke();
        return Task.CompletedTask;
    }

    public Task<long> BringBack(IReadOnlyList<ContentEntry> files, DateTime copy)
    {
        long all = files.Sum(each => each.IsFolder ? each.Files ?? 0 : 1);
        history.Insert(0, new(DateTime.Now, State.Active, Lang.Count("{0} files brought back", all), Lang.Say("From the copy of {0}, into {1}", Lang.When(copy), Lang.Say(@"Desktop\Brought back"))));
        Changed?.Invoke();
        return Task.FromResult(all);
    }

    public async Task<IReadOnlyList<ContentEntry>> Look(string path, DateTime copy, CancellationToken stop)
    {
        await Task.Delay(50, stop);
        return path switch
        {
            "" => [.. folders.Where(each => copies[each.Id].Any(made => made.Time == copy)).Select(each => new ContentEntry(each.Id, each.Name, true, each.Bytes, copy, each.Files))],
            "photos" =>
            [
                .. Then(copy,
                    new("photos/2025", "2025", true, 48_200_000_000, Morning.AddDays(-359), 5_102), new("photos/2026", "2026", true, 37_900_000_000, Morning.AddDays(-2).AddHours(11), 4_205),
                    new("photos/harbour", Lang.Say("Harbour at dawn.jpg"), false, 14_200_000, Morning.AddDays(-9).AddHours(2.4)),
                    // Changed again yesterday afternoon, after the copy of that day.
                    copy < Morning ? new("photos/portrait", Lang.Say("Portrait for the exhibition.jpg"), false, 21_700_000, Morning.AddDays(-2).AddHours(10))
                        : new("photos/portrait", Lang.Say("Portrait for the exhibition.jpg"), false, 6_300_000, Morning.AddDays(-1).AddHours(9.2)),
                    new("photos/market", Lang.Say("Winter market.jpg"), false, 16_400_000, Morning.AddDays(-3).AddHours(5.7)))
            ],
            "invoices" =>
            [
                new("invoices/2024", "2024", true, 310_000_000, Morning.AddDays(-380), 402), new("invoices/2025", "2025", true, 402_000_000, Morning.AddDays(-15), 511), new("invoices/2026", "2026", true, 388_000_000, Morning, 291)
            ],
            _ => []
        };
    }

    /// <summary>What was there at the time of the copy. A folder that got something new later was older then.</summary>
    private static IEnumerable<ContentEntry> Then(DateTime copy, params ContentEntry[] all) =>
        all.Where(each => each.IsFolder || each.Date <= copy).Select(each => each.Date <= copy ? each : each with { Date = copy.AddHours(-13) });
}
