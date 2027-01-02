using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Threading;

namespace Jsy.Desktop;

public enum JobState
{
    /// <summary>Not started yet, or waiting for another job with the same record.</summary>
    Waiting,
    Running,
    /// <summary>Still running, but without a sign of life for longer than <see cref="Job.AnswerWithin"/>.</summary>
    NoAnswer,
    /// <summary>The person stopped it and the work has not ended yet.</summary>
    Stopping,
    Done, Stopped, Partly, Failed,
    /// <summary>The work ended and nobody can say how.</summary>
    Unknown,
    /// <summary>Interrupted, for example by a restart. It can go on.</summary>
    Unfinished
}

/// <summary>One line of the log of a job.</summary>
public readonly record struct JobLine(DateTime Time, string Text, bool IsError);

/// <summary>
/// One piece of work that takes time: its steps, how far it is, the time left, its log and its result.
/// The same object feeds a <see cref="JobView"/>, a row and the taskbar. The work runs beside the window and never holds it up,
/// so it does not touch controls. It reports with <see cref="Report"/>, <see cref="Say"/>, <see cref="Write"/> and the steps, from any thread.
/// </summary>
/// <example><code>
/// var job = new Job("Copy Ubuntu", async (job, stop) => await Copy(stop)) { StopWords = "Stop copying", DoneWords = "Ubuntu is copied.", Records = ["Ubuntu"] };
/// jobs.Start(job);
/// panel.Body = new JobView(job);
/// </code></example>
public sealed class Job : IWorkReport
{
    // In milliseconds: the least time between two changes that show, and how often the clock of a running job moves on.
    private const int Pause = 100, Beat = 1000;
    private const int LinesKept = 5000;

    private readonly Lock gate = new();
    private readonly Func<Job, CancellationToken, Task> work;
    private readonly Dispatcher window;
    private readonly Timer pulse;
    private readonly Queue<JobLine> log = new();
    private JobStep[] steps = [];
    private JobState state;
    private Measure? measure;
    private Pace pace = new();
    private (JobState State, string Words)? wanted;
    private TaskCompletionSource ended = Ending();
    private CancellationTokenSource stop = new();
    private string stopWords = "", stopBefore = "", mustFinish = "", stopEffect = "", laterWords = "", doneWords = "", stoppedWords = "", now = "", problem = "", hint = "";
    private long written, began, over, alive, shown;
    private bool queued, due, posted, started, later, endsHere;

    /// <param name="title">What it does, for example "Copy Ubuntu".</param>
    /// <param name="work">The work. It ends early with an <see cref="OperationCanceledException"/> when the token asks for it.</param>
    public Job(string title, Func<Job, CancellationToken, Task> work)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        Title = title;
        this.work = work ?? throw new ArgumentNullException(nameof(work));
        window = Dispatcher.FromThread(Thread.CurrentThread) ?? Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
        pulse = new Timer(_ => Post(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public string Title { get; }

    /// <summary>
    /// What the stop button says, for example "Stop copying". Empty while the work can't be stopped.
    /// Before a step that can't be undone the work calls <see cref="MustFinish"/>, which takes the button away and says why. When a later part can be stopped again, set the words again.
    /// </summary>
    public string StopWords
    {
        get => stopWords;
        set
        {
            lock (gate)
            {
                if (!string.IsNullOrEmpty(value)) mustFinish = "";
                Put(ref stopWords, value);
            }
        }
    }

    /// <summary>Why the work can't be stopped any more, from <see cref="MustFinish"/>. Empty before that, after the end of the work, and while <see cref="StopWords"/> offer the stop again.</summary>
    public string MustFinishWords => mustFinish;

    /// <summary>
    /// What becomes of the part that runs when the person stops the work now, for example "What was copied of this disk is deleted. The finished disks stay."
    /// It stands below the progress while the work can be stopped, so the person knows it before the press.
    /// </summary>
    public string StopEffect { get => stopEffect; set => Put(ref stopEffect, value); }

    /// <summary>
    /// What the button of the second way to stop says, for example "Stop after Photos": the part that runs is still finished, and no other one begins.
    /// Set it for each part, and empty it when the last one begins. The work ends where it calls <see cref="StopHereIfAsked"/>.
    /// </summary>
    public string StopLaterWords
    {
        get => laterWords;
        set
        {
            lock (gate)
            {
                // Nothing comes after this part, so there is nothing left to stop.
                if (string.IsNullOrEmpty(value)) later = false;
                Put(ref laterWords, value);
            }
        }
    }

    /// <summary>The person asked with <see cref="StopLater"/> for the end after this part.</summary>
    public bool StopsLater { get { lock (gate) return later; } }

    /// <summary>The sentence when it is done, for example "40 files copied. They match the originals." The work can set it at its end.</summary>
    public string DoneWords { get => doneWords; set => Put(ref doneWords, value); }

    /// <summary>The sentence after it was stopped, also by a No to Windows in the middle. Say what is left behind. Without it the result names the steps that are finished and those that are not.</summary>
    public string StoppedWords { get => stoppedWords; set => Put(ref stoppedWords, value); }

    /// <summary>The records that it holds, by their identity. A <see cref="JobList"/> lets no other job start with one of them.</summary>
    public IReadOnlyList<string> Records { get; init; } = [];

    /// <summary>After this time without a report the state is <see cref="JobState.NoAnswer"/>. The work goes on. Null, the usual, never says so.</summary>
    public TimeSpan? AnswerWithin { get; set; }

    /// <summary>The person may start the work again after it failed, was stopped or did only a part. Steps that are done stay done.</summary>
    public bool CanRetry { get; set; } = true;

    /// <summary>What <see cref="Retry"/> does in place of starting the work again. It runs on the thread of the window.</summary>
    public Func<Task>? Continue { get; set; }

    /// <summary>Own words for the button that does <see cref="Continue"/>.</summary>
    public string ContinueWords { get; set; } = "";

    /// <summary>
    /// How an error of a job, a <see cref="Command"/> or a <see cref="Refresher"/> becomes a sentence for the person. Give null for an error that you don't know: a few usual ones have words, the rest show their own message.
    /// The message itself is always in the log.
    /// An error that only the code can have made, for example a control that the work read in its own thread, comes into the log of the application too, and a check with <c>JSY.Desktop.Testing</c> fails with it.
    /// </summary>
    public static Func<Exception, string?>? Explain { get; set; }

    public JobState State { get { lock (gate) return state; } }

    /// <summary>It runs, or it waits for another job.</summary>
    public bool IsActive { get { lock (gate) return Active; } }

    /// <summary>The state in words, for example "Not finished".</summary>
    public string StateText => Lang.Say("job." + State.ToString().ToLowerInvariant());

    /// <summary>How it ended, in a sentence. Empty until then.</summary>
    public string Result => State switch
    {
        JobState.Done => Or(DoneWords),
        JobState.Stopped => began == 0 ? Lang.Say("job.notstarted") : StoppedWords.Length > 0 ? StoppedWords : Error is { } no ? InWords(no) : Finished(),
        JobState.Partly or JobState.Failed or JobState.Unknown or JobState.Unfinished => Or(Problem),
        _ => ""
    };

    /// <summary>Which steps are finished and which are not.</summary>
    private string Finished()
    {
        const int named = 3;
        string[] Titles(bool complete) => [.. steps.Where(step => step.State == StepState.Complete == complete).Select(step => step.Title)];
        string List(string[] titles) => string.Join(", ", titles.Take(titles.Length == named + 1 ? named + 1 : named)) + (titles.Length > named + 1 ? " " + Lang.Count("job.more", titles.Length - named) : "");
        var (done, open) = (Titles(true), Titles(false));
        return steps.Length < 2 || open.Length == 0 ? StateText : done.Length == 0 ? Lang.Say("job.nothing") : Lang.Say("job.parts", List(done), List(open));
    }

    /// <summary>Why it did not end well, in words. Empty when there is nothing to say.</summary>
    public string Problem => problem.Length == 0 && Error is { } error ? InWords(error) : problem;

    public Exception? Error { get; private set; }

    /// <summary>What the button of the result says: Continue, Try again or Start again. Empty when nothing can be done again.</summary>
    public string RetryWords => (State, Continue) switch
    {
        (JobState.Waiting or JobState.Running or JobState.NoAnswer or JobState.Stopping or JobState.Done, _) => "",
        (_, null) when !CanRetry || State == JobState.Unknown => "",
        (_, not null) when ContinueWords.Length > 0 => ContinueWords,
        (JobState.Failed or JobState.Unknown or JobState.Partly, null) or (JobState.Failed or JobState.Unknown, _) => Lang.Say("job.retry"),
        (JobState.Stopped, null) => Lang.Say("job.restart"),
        _ => Lang.Say("job.continue")
    };

    /// <summary>The steps in their order.</summary>
    public IReadOnlyList<JobStep> Steps => steps;

    /// <summary>How far the present step is, in whole percent, or null while the whole is unknown.</summary>
    public int? Percent => measure?.Percent;

    /// <summary>For example "26.8 of 42.1 GB" or "12 of 40 files".</summary>
    public string Amount => measure?.Text ?? "";

    /// <summary>For example "about 2 minutes left". Empty until the speed is known.</summary>
    public string Left
    {
        get
        {
            lock (gate) return state == JobState.Running && measure is not null ? pace.Text : "";
        }
    }

    /// <summary>How long it has run, or how long it took.</summary>
    public TimeSpan Elapsed { get { lock (gate) return Between(began, over); } }

    /// <summary>What happens now, for example the name of a file.</summary>
    public string Now => now;

    /// <summary>What can help while the work waits for something outside, from <see cref="WaitFor"/>. Usually empty.</summary>
    public string Hint => hint;

    /// <summary>The last lines of the log, at most 5,000.</summary>
    public IReadOnlyList<JobLine> Log { get { lock (gate) return [.. log]; } }

    /// <summary>The job of the same list that has to end first, while this one waits.</summary>
    public Job? WaitsFor { get; private set; }

    /// <summary>Something changed. It comes on the thread of the window, about ten times a second at most, and always for the last change.</summary>
    public event Action? Changed;

    /// <summary>Ends together with the work, however that ended. It never throws, so look at <see cref="State"/>.</summary>
    public Task Ended { get { lock (gate) return ended.Task; } }

    /// <summary>
    /// Add a step at the end, best before the start, so the person sees what is coming.
    /// The same title gives the same step again, so the work can also ask for its steps itself.
    /// </summary>
    public JobStep AddStep(string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        lock (gate)
        {
            if (Array.Find(steps, step => step.Title == title) is { } known) return known;
            var added = new JobStep(this, title);
            steps = [.. steps, added];
            Touch();
            return added;
        }
    }

    /// <summary>
    /// How far the present step is. Report as often as you like. A new step begins without an amount.
    /// </summary>
    /// <param name="total">The whole, or 0 while it is unknown.</param>
    /// <param name="unit">"bytes", or a key of <see cref="Lang"/> with plural forms, for example "files", "folders", "items" or your own.</param>
    public void Report(double done, double total, string unit = "bytes")
    {
        var next = Measure.Of(done, total, unit);
        lock (gate)
        {
            measure = next;
            Live();
        }
    }

    /// <summary>Say what happens now. It is no news for a screen reader, so it can change often.</summary>
    public void Say(string words)
    {
        lock (gate)
        {
            now = words ?? "";
            Live();
        }
    }

    /// <summary>
    /// Wait in the work for something outside the computer, for example until a device answers. It looks once a second, and the hints appear when it takes longer than usual.
    /// Say with <see cref="Say"/> or a step what is waited for.
    /// </summary>
    /// <param name="there">True when it is there. An error in it ends the work, so catch what is normal while nothing is there.</param>
    /// <param name="hints">After how many seconds which hint shows, for example (30, "Not there yet. Is the cable in?").</param>
    public async Task WaitFor(Func<CancellationToken, Task<bool>> there, CancellationToken stop, params (int Seconds, string Words)[] hints)
    {
        ArgumentNullException.ThrowIfNull(there);
        long from = Environment.TickCount64;
        try
        {
            while (!await there(stop).ConfigureAwait(false))
            {
                long waited = (Environment.TickCount64 - from) / 1000;
                Help(hints.Where(one => one.Seconds <= waited).OrderBy(one => one.Seconds).LastOrDefault().Words ?? "");
                await Task.Delay(1000, stop).ConfigureAwait(false);
            }
        }
        finally { Help(""); }

        void Help(string words)
        {
            lock (gate)
            {
                hint = words;
                Live();
            }
        }
    }

    /// <summary>Add a line to the log, for example what a program printed.</summary>
    public void Write(string line, bool isError = false)
    {
        ArgumentNullException.ThrowIfNull(line);
        lock (gate)
        {
            foreach (string part in line.TrimEnd('\r', '\n').Split('\n'))
            {
                log.Enqueue(new JobLine(Lang.Now, part.TrimEnd('\r'), isError));
                written++;
            }
            while (log.Count > LinesKept) log.Dequeue();
            Live();
        }
    }

    /// <summary>
    /// How the job ends when the work returns, for example Partly, Unknown or Unfinished. Without it that is Done, or Partly when a step failed.
    /// On a job that was not started it counts at once. So the application shows what was left unfinished when it ended the last time.
    /// </summary>
    /// <param name="words">Why, or what is missing.</param>
    public void EndAs(JobState end, string words = "")
    {
        if (end < JobState.Done) throw new ArgumentOutOfRangeException(nameof(end));
        ArgumentNullException.ThrowIfNull(words);
        lock (gate)
        {
            if (Active) wanted = (end, words);
            else Settle(end, words);
        }
    }

    /// <summary>Start the work, also again after it ended. Nothing happens while it runs. A job of a <see cref="JobList"/> takes its turn there.</summary>
    public void Start()
    {
        if (List is { } list) list.Start(this);
        else Begin();
    }

    /// <summary>What the button of the result does: <see cref="Continue"/> when there is one, otherwise the work again.</summary>
    public async Task Retry()
    {
        if (IsActive) return;
        if (Continue is not { } go)
        {
            Start();
            return;
        }
        try { await go(); }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            Mistake.Look(error);
            lock (gate)
                if (!Active) Fail(error);
        }
    }

    /// <summary>Stop the work. It then has to end by itself. Nothing happens while <see cref="StopWords"/> is empty, but a waiting job can always be taken back.</summary>
    public void Stop()
    {
        lock (gate)
        {
            if (queued)
            {
                Settle(JobState.Stopped);
                return;
            }
            if (state is not (JobState.Running or JobState.NoAnswer) || stopWords.Length == 0) return;
            Become(JobState.Stopping);
            // Within the lock, so work that has emptied StopWords sees in its token whether somebody was faster. What it does when it is stopped does not hold up the window.
            _ = stop.CancelAsync();
        }
    }

    /// <summary>
    /// Call it in the work directly before a step that can't be undone. The stop button goes, and the reason stands in its place until the work ends, whatever the work says meanwhile with <see cref="Say"/>.
    /// Whoever pressed the button before that has ended the work here, and the step never begins. After it no press counts. <see cref="StopLaterWords"/> stay as they are.
    /// </summary>
    /// <param name="why">One sentence, for example "The disk is being changed. This has to finish, otherwise nobody can read it."</param>
    /// <exception cref="OperationCanceledException">Somebody stopped the work. Let it through. It ends the work, as the token does.</exception>
    public void MustFinish(string why)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(why);
        lock (gate)
        {
            stop.Token.ThrowIfCancellationRequested();
            if (stopWords.Length > 0) stopBefore = stopWords;
            (stopWords, mustFinish) = ("", why);
            Touch(atOnce: true);
        }
    }

    /// <summary>
    /// The second way to stop: the part that runs is finished and no other one begins. The work goes on until then, so the person can take it back.
    /// Nothing happens while <see cref="StopLaterWords"/> is empty.
    /// </summary>
    /// <param name="wanted">False takes it back.</param>
    public void StopLater(bool wanted = true)
    {
        lock (gate)
        {
            if (queued || state is not (JobState.Running or JobState.NoAnswer) || laterWords.Length == 0 || later == wanted) return;
            later = wanted;
            Touch(atOnce: true);
        }
    }

    /// <summary>
    /// Call it in the work where one part is finished and before the next one begins. It ends the work there as stopped when the person asked for that with <see cref="StopLater"/>, and does nothing otherwise.
    /// </summary>
    /// <exception cref="OperationCanceledException">Let it through. It ends the work, as the token does.</exception>
    public void StopHereIfAsked()
    {
        lock (gate)
        {
            if (!later) return;
            endsHere = true;
        }
        throw new OperationCanceledException();
    }

    internal JobList? List { get; set; }

    internal bool IsQueued { get { lock (gate) return queued; } }

    private bool Active => queued || state is JobState.Running or JobState.NoAnswer or JobState.Stopping;

    /// <summary>Take a place in the list. Before says which job has to end first.</summary>
    internal void Wait(Job? before)
    {
        lock (gate)
        {
            if (Active && !queued) return;
            Renew();
            queued = true;
            WaitsFor = before;
            Become(JobState.Waiting);
        }
    }

    internal void Begin()
    {
        CancellationToken token;
        lock (gate)
        {
            if (Active && !queued) return;
            Renew();
            (queued, WaitsFor, later, endsHere) = (false, null, false, false);
            if (started) Write(Lang.Say("job.again", Lang.When(Lang.Now)));
            started = true;
            began = alive = Environment.TickCount64;
            stop = new CancellationTokenSource();
            token = stop.Token;
            Become(JobState.Running);
        }
        _ = Task.Run(() => Work(token), CancellationToken.None);
    }

    private async Task Work(CancellationToken token)
    {
        Exception? error = null;
        try { await work(this, token).ConfigureAwait(false); }
        catch (Exception caught) { Mistake.Look(error = caught); }
        lock (gate)
        {
            if (error is not null && !((token.IsCancellationRequested || endsHere) && WasStopped(error))) Fail(error);
            else if (wanted is { } end) Settle(end.State, end.Words);
            else if (error is not null) Settle(JobState.Stopped);
            else if (Array.Find(steps, step => step.IsFailed) is { } step) Settle(JobState.Partly, step.Words, step.Error);
            else Settle(JobState.Done);
        }
    }

    private static bool WasStopped(Exception? error)
    {
        for (; error is not null; error = error.InnerException)
            if (error is OperationCanceledException) return true;
        return false;
    }

    private void Fail(Exception error)
    {
        bool isNo = AdministratorStep.IsNo(error);
        if (!isNo) Write(error.Message, isError: true);
        if (error is AdministratorException { Details: { Length: > 0 } details }) Write(details, isError: true);
        // A No to Windows is no failure. After a program was lost in the middle nobody can say what it did.
        Settle(isNo ? JobState.Stopped : error is AdministratorException { Fault: AdministratorFault.Lost } ? JobState.Unknown : JobState.Failed, "", error);
    }

    /// <summary>Forget the last attempt before the next one. What it finished stays, unless all of it was done.</summary>
    private void Renew()
    {
        if (queued) return;
        foreach (var step in steps) step.Renew(all: state == JobState.Done);
        (measure, pace, now, problem, Error, wanted, began, over) = (null, new Pace(), "", "", null, null, 0, 0);
        if (ended.Task.IsCompleted) ended = Ending();
    }

    private void Settle(JobState end, string words = "", Exception? error = null)
    {
        over = Environment.TickCount64;
        (queued, WaitsFor, wanted, Error, problem) = (false, null, null, error, "");
        // Another attempt can be stopped again, until it comes to the same step.
        if (mustFinish.Length > 0) (stopWords, mustFinish) = (stopBefore, "");
        if (words.Length > 0 && end == JobState.Done) doneWords = words;
        else if (words.Length > 0 && end == JobState.Stopped) stoppedWords = words;
        else problem = words;
        foreach (var step in steps) step.Close(end switch { JobState.Done => StepState.Complete, JobState.Failed or JobState.Partly => StepState.Failed, _ => StepState.Cancelled });
        Become(end);
        ended.TrySetResult();
    }

    private static TaskCompletionSource Ending() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private string Or(string words) => words.Length > 0 ? words : StateText;

    internal static TimeSpan Between(long began, long over) => began == 0 ? TimeSpan.Zero : TimeSpan.FromMilliseconds((over > 0 ? over : Environment.TickCount64) - began);

    /// <summary>The words are made when they are shown, so they have the language of the window.</summary>
    internal static string InWords(Exception error)
    {
        if (Explain?.Invoke(error) is { Length: > 0 } words) return words;
        int code = (uint)error.HResult >> 16 == 0x8007 ? error.HResult & 0xffff : 0;
        return (error, code) switch
        {
            // What the work did before that only the application knows.
            _ when AdministratorStep.IsNo(error) => Lang.Say("admin.no"),
            (OperationCanceledException or TimeoutException, _) => Lang.Say("job.toolong"),
            (UnauthorizedAccessException, _) => Lang.Say("job.noaccess"),
            (IOException, 39 or 112) => Lang.Say("job.full"),
            (IOException, 32 or 33) => Lang.Say("job.inuse"),
            (HttpRequestException { StatusCode: null } or SocketException, _) => Lang.Say("job.offline"),
            _ => error.Message
        };
    }

    internal bool HasLog { get { lock (gate) return written > 0; } }

    /// <summary>The lines after the first ones that were seen, as far as they are still there.</summary>
    internal JobLine[] LogAfter(ref long seen)
    {
        lock (gate)
        {
            long wanted = written - seen;
            seen = written;
            return wanted <= 0 ? [] : [.. log.Skip((int)Math.Max(0, log.Count - wanted))];
        }
    }

    /// <summary>Change a step.</summary>
    internal void Step(Action change, bool begins = false)
    {
        lock (gate)
        {
            change();
            if (begins) (measure, pace, now) = (null, new Pace(), "");
            Live();
        }
    }

    private void Put(ref string place, string value)
    {
        lock (gate)
        {
            if (place == value) return;
            place = value ?? "";
            Touch();
        }
    }

    /// <summary>A sign of life of the work.</summary>
    private void Live()
    {
        alive = Environment.TickCount64;
        if (state == JobState.NoAnswer) Become(JobState.Running);
        else Touch();
    }

    private void Become(JobState next)
    {
        state = next;
        Touch(atOnce: true);
    }

    /// <summary>
    /// One timer does everything: it shows a change soon, a new state at once, and it moves the clock of a running job on. Without a job that runs it stands still.
    /// </summary>
    private void Touch(bool atOnce = false)
    {
        if (posted || due && !atOnce) return;
        due = true;
        pulse.Change(atOnce ? 0 : Math.Max(0, shown + Pause - Environment.TickCount64), Timeout.Infinite);
    }

    private void Post()
    {
        lock (gate)
        {
            if (posted) return;
            posted = true;
        }
        window.BeginInvoke(Show, Clocks.Late);
    }

    private void Show()
    {
        lock (gate)
        {
            shown = Environment.TickCount64;
            due = posted = false;
            if (state == JobState.Running)
            {
                if (measure is { Total: > 0 } amount) pace.Look(amount.Done, amount.Total, shown);
                if (AnswerWithin is { } limit && shown - alive > limit.TotalMilliseconds) state = JobState.NoAnswer;
            }
            if (Active && !queued) pulse.Change(Beat, Timeout.Infinite);
        }
        Changed?.Invoke();
    }
}

/// <summary>One step of a <see cref="Job"/>. All of it can be called from any thread.</summary>
public sealed class JobStep
{
    private readonly Job job;
    private StepState state;
    private long began, over;

    internal JobStep(Job job, string title) => (this.job, Title) = (job, title);

    public string Title { get; }

    /// <summary>A running step is stopping while its job is. One that still waited when the job ended does not come any more.</summary>
    public StepState State => state switch
    {
        StepState.Running when job.State == JobState.Stopping => StepState.Stopping,
        StepState.Waiting when job.State >= JobState.Done => StepState.NotRun,
        _ => state
    };

    /// <summary>Why it ended this way. What happens while it runs is <see cref="Job.Now"/>.</summary>
    public string Message => state == StepState.Cancelled ? StoppedWords : Words.Length == 0 && Error is { } error ? Job.InWords(error) : Words;

    /// <summary>
    /// What becomes of the step when the job ends in the middle of it, for example "Begins again when you continue." It stands below the title of that step.
    /// The line itself says "Stopped" at its end.
    /// </summary>
    public string StoppedWords { get; set; } = "";

    /// <summary>How long it has run, or how long it took.</summary>
    public TimeSpan Elapsed => Job.Between(began, over);

    internal string Words { get; private set; } = "";
    internal Exception? Error { get; private set; }
    internal bool IsFailed => state == StepState.Failed;

    /// <summary>
    /// Do the work of the step: it begins, and it ends or fails with the work. A step that an earlier attempt finished is left out,
    /// so Try again goes on where it failed.
    /// </summary>
    public async Task Run(Func<Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (state == StepState.Complete) return;
        Begin();
        try { await work().ConfigureAwait(false); }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            Mistake.Look(error);
            job.Step(() => Finish(StepState.Failed, "", error));
            throw;
        }
        if (state == StepState.Running) End();
    }

    public void Begin() => job.Step(() => (state, Words, Error, began, over) = (StepState.Running, "", null, Environment.TickCount64, 0), begins: true);

    /// <param name="words">Optional, for example "40 files".</param>
    public void End(string words = "") => job.Step(() => Finish(StepState.Complete, words));

    /// <summary>This step failed. When the work goes on and returns, the job is done partly.</summary>
    public void Fail(string words) => job.Step(() => Finish(StepState.Failed, words));

    internal void Renew(bool all)
    {
        if (all || state != StepState.Complete) (state, Words, Error, began, over) = (StepState.Waiting, "", null, 0, 0);
    }

    /// <summary>The job ended while the step ran.</summary>
    internal void Close(StepState end)
    {
        if (state == StepState.Running) Finish(end, "");
    }

    private void Finish(StepState end, string words, Exception? error = null) =>
        (state, Words, Error, over) = (end, words ?? "", error, Environment.TickCount64);
}

/// <summary>
/// The jobs of an application. They run side by side. One that needs a record which another one holds waits until that one ended.
/// An ended job stays with its result until the next one for the same record, or until <see cref="Remove"/>. Use the list on the thread of the window.
/// </summary>
public sealed class JobList
{
    private readonly List<Job> jobs = [];
    private readonly Dictionary<Job, Entry> entries = [];

    private sealed class Entry
    {
        public JobState Seen;
        public required Action Look;
    }

    /// <summary>All jobs, the one that was started last at the end.</summary>
    public IReadOnlyList<Job> All => [.. jobs];

    /// <summary>
    /// The jobs that run or wait for another one. Each read makes a new list, and work ends in its own thread. So read it once and keep it:
    /// whoever asks for the number and then reads the first one again can meet an empty list.
    /// </summary>
    public IReadOnlyList<Job> Active => [.. jobs.Where(job => job.IsActive)];

    /// <summary>The job that ended last.</summary>
    public Job? Last { get; private set; }

    /// <summary>A job came, went, has a new state or got further.</summary>
    public event Action? Changed;

    /// <summary>A job came, went or has a new state. Enough for a list of records, whose rows follow their own job.</summary>
    public event Action? StateChanged;

    /// <summary>The job of a record: the one that runs, otherwise the last one that waits or ended.</summary>
    public Job? Find(string record) => jobs.Find(job => job.IsActive && !job.IsQueued && job.Records.Contains(record)) ?? jobs.FindLast(job => job.Records.Contains(record));

    /// <summary>A job runs or waits with this record, so another change of it has to wait.</summary>
    public bool IsHeld(string record) => jobs.Exists(job => job.IsActive && job.Records.Contains(record));

    /// <summary>Start a job, also one that ended before. Nothing happens while it is active.</summary>
    public void Start(Job job)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (job.IsActive) return;
        Take(job);
        job.Wait(null);
        Next();
        Moved();
    }

    /// <summary>Show a job that is not started, for example one that was left unfinished when the application ended.</summary>
    public void Add(Job job)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (job.IsActive) return;
        Take(job);
        Moved();
    }

    /// <summary>Take out a job that ended. False while it is active or when it is not here.</summary>
    public bool Remove(Job job)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (job.IsActive || !Drop(job)) return false;
        Moved();
        return true;
    }

    /// <summary>Stop everything that can be stopped. The task ends when no job is active any more, so wait for it before the application ends.</summary>
    public Task StopAll()
    {
        var active = Active;
        // The last first, so none that waits starts now.
        foreach (var job in active.Reverse()) job.Stop();
        return Task.WhenAll(active.Select(job => job.Ended));
    }

    private void Take(Job job)
    {
        if (job.List is { } other && other != this) throw new ArgumentException("The job belongs to another list.", nameof(job));
        foreach (var old in jobs.Where(old => old == job || !old.IsActive && Replaces(job, old)).ToArray()) Drop(old);
        var entry = new Entry { Seen = job.State, Look = () => Look(job) };
        jobs.Add(job);
        entries.Add(job, entry);
        job.List = this;
        job.Changed += entry.Look;
    }

    private bool Drop(Job job)
    {
        if (!entries.Remove(job, out var entry)) return false;
        jobs.Remove(job);
        job.Changed -= entry.Look;
        job.List = null;
        if (Last == job) Last = null;
        return true;
    }

    /// <summary>The new result is the one that counts now.</summary>
    private static bool Replaces(Job next, Job old) => next.Records.Count + old.Records.Count == 0 ? next.Title == old.Title : Share(next, old);

    private static bool Share(Job one, Job other) => one.Records.Any(other.Records.Contains);

    private void Look(Job job)
    {
        if (!entries.TryGetValue(job, out var entry)) return;
        var state = job.State;
        if (entry.Seen == state)
        {
            Changed?.Invoke();
            return;
        }
        entry.Seen = state;
        if (state >= JobState.Done)
        {
            Last = job;
            Next();
        }
        Moved();
    }

    private void Moved()
    {
        StateChanged?.Invoke();
        Changed?.Invoke();
    }

    /// <summary>Start every job whose records are free. The one that came first goes first.</summary>
    private void Next()
    {
        for (int i = 0; i < jobs.Count; i++)
        {
            var job = jobs[i];
            if (!job.IsQueued) continue;
            var before = jobs.Take(i).FirstOrDefault(earlier => earlier.IsActive && Share(job, earlier));
            if (before is null) job.Begin();
            else if (job.WaitsFor != before) job.Wait(before);
        }
    }
}
