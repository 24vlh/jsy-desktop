using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Jsy.Desktop;

public enum SecretMode
{
    /// <summary>A secret that exists already.</summary>
    Enter,
    /// <summary>A new one. The field says how strong it is and can make a good one.</summary>
    New,
    /// <summary>The new one once more. Set <see cref="SecretField.Of"/>.</summary>
    Repeat
}

/// <summary>How long a secret would withstand someone who guesses.</summary>
public enum SecretStrength { None, Weak, Fair, Good, Strong }

/// <summary>
/// A password or another secret. It says when Caps Lock is on, how strong a new secret is and whether both entries are the same.
/// Take the secret with <see cref="Take"/>, which empties the field. A <see cref="SidePanel"/> empties it when it closes, so take it before that.
/// </summary>
public sealed class SecretField : Field, IHoldsSecret
{
    private static readonly TimeSpan CopyTime = TimeSpan.FromMinutes(1);
    private readonly PasswordBox box;
    private readonly SecretMode mode;
    private readonly FieldNote caps = new(null);
    private readonly Button? make, copy;
    private readonly Cluster? buttons;
    private SecretField? of, repeat;
    private KeyTime? keys;
    private Tries tries = new();
    private DispatcherTimer? clock;
    private string refusal = "";
    // Its panel closed over an entry that nobody had taken. An empty field would look like a person who wants no password.
    private bool making, gone;

    /// <param name="label">The visible name, for example "_Password". An underscore marks the letter that reaches it with Alt.</param>
    public SecretField(string label, SecretMode mode = SecretMode.Enter, string help = "") : base(label, new PasswordBox(), help)
    {
        (box, this.mode, KeepsGood) = ((PasswordBox)Input, mode, true);
        Children.Insert(2, caps);
        if (mode == SecretMode.New)
        {
            make = Small(Lang.Say("secret.make"), Make);
            copy = Small(Lang.Say("copy.copy"), Copy);
            copy.Visibility = Visibility.Collapsed;
            AutomationProperties.SetName(copy, $"{Lang.Say("copy.copy")} {Label}");
            buttons = new Cluster(make, copy) { Margin = new Thickness(0, 6, 0, 0) };
            Children.Add(buttons);
        }
        PreviewKeyDown += (_, _) => Caps();
        PreviewKeyUp += (_, _) => Caps();
        IsKeyboardFocusWithinChanged += (_, _) => Caps();
        Loaded += (_, _) =>
        {
            gone = false;
            if (keys is not null)
            {
                keys.Changed -= Offer;
                keys.Changed += Offer;
            }
            Offer();
            Wait();
        };
        Unloaded += (_, _) =>
        {
            if (keys is not null) keys.Changed -= Offer;
            clock?.Stop();
        };
    }

    private static Button Small(string words, Action press)
    {
        var button = new Button { Content = words };
        Fact.SmallLink(button);
        button.Click += (_, _) => press();
        return button;
    }

    /// <summary>The field with the first entry, for <see cref="SecretMode.Repeat"/>. Both are compared after the person leaves this one, not while they type.</summary>
    public SecretField? Of
    {
        get => of;
        set
        {
            if (mode != SecretMode.Repeat || value?.mode == SecretMode.Repeat) throw new InvalidOperationException("Only a field that repeats can have a first entry.");
            if (of is not null) of.repeat = null;
            of = value;
            if (of is not null) of.repeat = this;
        }
    }

    /// <summary>While these keys are open, nothing is asked and the field is not there. A <see cref="Form"/> then does not check it.</summary>
    public KeyTime? Keys
    {
        get => keys;
        set
        {
            if (keys is not null) keys.Changed -= Offer;
            keys = value;
            tries = keys?.Tries ?? new Tries();
            if (keys is not null && IsLoaded) keys.Changed += Offer;
            Offer();
        }
    }

    /// <summary>Wrong answers count together with those of other fields for the same secret, also of windows that are closed. Open <see cref="Keys"/> have their own count.</summary>
    internal void Share(Tries others)
    {
        if (keys is null) tries = others;
    }

    /// <summary>The fewest characters of a new secret, 8 at first.</summary>
    public int Least { get; set; } = 8;

    /// <summary>It can stay empty, for example the passphrase of a key that has none.</summary>
    public bool IsOptional { get; set; }

    /// <summary>A new secret has a button that makes a good one. Set it to false when the person has to know it by heart.</summary>
    public bool CanMake
    {
        get => make is { Visibility: Visibility.Visible };
        set
        {
            if (make is null) throw new InvalidOperationException("Only a field for a new secret can make one.");
            make.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    public bool IsEmpty => Length == 0;
    public int Length => LengthOf(box);

    /// <summary>How strong the present entry is.</summary>
    public SecretStrength Strength
    {
        get
        {
            using var secret = Entry();
            return secret.Strength;
        }
    }

    /// <summary>The secret, once. The field and the one that repeats it are empty afterwards. Write "using var", then it is wiped when you are done.</summary>
    /// <exception cref="InvalidOperationException">Its panel closed before, and what the person entered is gone. The message says so to them.</exception>
    public Secret Take()
    {
        var secret = Read();
        Clear();
        return secret;
    }

    /// <summary>A copy for a check. The field keeps its entry.</summary>
    /// <exception cref="InvalidOperationException">As with <see cref="Take"/>.</exception>
    public Secret Read() => gone ? throw new InvalidOperationException(Lang.Say("secret.gone")) : Entry();

    private Secret Entry()
    {
        using var held = box.SecurePassword;
        nint place = Marshal.SecureStringToGlobalAllocUnicode(held);
        char[] text = new char[held.Length];
        try
        {
            Marshal.Copy(place, text, 0, text.Length);
            return new Secret(text);
        }
        finally
        {
            Marshal.ZeroFreeGlobalAllocUnicode(place);
            Array.Clear(text);
        }
    }

    /// <summary>
    /// The secret was not right. The field becomes empty and says so. After the third time in a row the person has to wait a moment, longer each time.
    /// </summary>
    /// <param name="words">Without them it is "This password is wrong."</param>
    public void Wrong(string words = "")
    {
        tries.Add();
        Clear();
        refusal = string.IsNullOrEmpty(words) ? Lang.Say("secret.wrong") : words;
        Error = Refusal;
        Wait();
        if (Form.Around(this) is null && IsVisible) Go();
    }

    /// <summary>Empty the field, and the one that repeats it.</summary>
    public void Clear()
    {
        box.Clear();
        Untouched();
        if (repeat is not null)
        {
            repeat.box.Clear();
            repeat.Untouched();
        }
        if (copy is not null) copy.Visibility = Visibility.Collapsed;
    }

    /// <summary>The work with the secret went well.</summary>
    void IHoldsSecret.Accepted()
    {
        tries.Clear();
        Clear();
    }

    void IHoldsSecret.Forget()
    {
        // A form and its panel both come here. A check of the application can read the field while it becomes empty, and nobody waits for that answer.
        bool lost = gone || !IsEmpty;
        gone = false;
        Clear();
        Clean();
        gone = lost;
    }

    internal static int LengthOf(PasswordBox box)
    {
        using var held = box.SecurePassword;
        return held.Length;
    }

    private string Refusal => tries.Seconds is > 0 and var seconds ? $"{refusal} {Lang.Count("secret.wait", seconds)}" : refusal;

    /// <summary>Count the seconds of the pause. Without a pause no clock runs.</summary>
    private void Wait()
    {
        if (tries.Seconds == 0) return;
        if (refusal.Length == 0) refusal = Lang.Say("secret.wrong");
        if (clock is null)
        {
            clock = Clocks.New(TimeSpan.FromSeconds(1));
            clock.Tick += (_, _) =>
            {
                bool over = tries.Seconds == 0;
                Say(over && !IsEmpty ? "" : Refusal);
                if (over) clock.Stop();
            };
        }
        Say(Refusal);
        clock.Start();
    }

    private void Offer()
    {
        bool open = keys is { IsOpen: true };
        if (open && IsKeyboardFocusWithin) Accessibility.FocusPast(this);
        if (open) Clear();
        Visibility = open ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Caps() => caps.Warning = box.IsKeyboardFocusWithin && Keyboard.IsKeyToggled(Key.CapsLock) ? Lang.Say("secret.caps") : "";

    private protected override bool ChecksItself => true;

    private protected override string? Own(bool typing)
    {
        // The person can type during the pause, only the main button waits.
        if (tries.Seconds > 0) return Refusal;
        int length = Length;
        if (mode == SecretMode.Repeat)
        {
            if (of is null || of.Length == 0 && length == 0) return null;
            if (length == 0) return typing ? null : Lang.Say("secret.again");
            using Secret first = of.Entry(), second = Entry();
            return second.Is(first) || typing && first.Text.StartsWith(second.Text) ? null : Lang.Say("secret.differs");
        }
        if (typing) return null;
        if (length == 0) return IsOptional ? null : Lang.Say("secret.empty");
        return mode == SecretMode.New && length < Least ? Lang.Count("secret.short", Least) : null;
    }

    private protected override void Typed()
    {
        if (!IsEmpty) gone = false;
        if (copy is not null && !making) copy.Visibility = Visibility.Collapsed;
        if (mode == SecretMode.New)
        {
            var strength = Strength;
            Good = strength >= SecretStrength.Good ? Lang.Say(strength == SecretStrength.Good ? "secret.good" : "secret.strong") : "";
            Warning = strength == SecretStrength.Weak ? Lang.Say("secret.weak") : "";
            Hint = strength == SecretStrength.Fair ? Lang.Say("secret.fair") : "";
            repeat?.Again();
            repeat?.Typed();
        }
        else if (mode == SecretMode.Repeat && of is not null)
        {
            using Secret first = of.Entry(), second = Entry();
            Good = second.Length > 0 && second.Is(first) ? Lang.Say("secret.same") : "";
        }
    }

    private protected override void Left()
    {
        if (repeat is { IsEmpty: false }) repeat.Test(true);
    }

    private void Make()
    {
        using var made = Secret.Make();
        making = true;
        // WPF takes a password only as a string.
        string text = made.ToText();
        box.Password = text;
        if (repeat is not null) repeat.box.Password = text;
        making = false;
        copy!.Visibility = Visibility.Visible;
        make!.Content = Lang.Say("secret.makeOther");
        Error = "";
        Show();
    }

    /// <summary>A secret that the person has not seen is of no use to them, so it shows until they hide it.</summary>
    private void Show()
    {
        UpdateLayout();
        if (box.Template?.FindName("PART_Shown", box) is Decorator { Child: null } && box.Template.FindName("Reveal", box) is PasswordReveal { IsVisible: true, IsEnabled: true } eye &&
            UIElementAutomationPeer.CreatePeerForElement(eye)?.GetPattern(PatternInterface.Invoke) is IInvokeProvider press) press.Invoke();
    }

    private void Copy()
    {
        using var secret = Entry();
        bool copied = !secret.IsEmpty && SafeClipboard.Copy(secret.ToText(), CopyTime);
        Good = copied ? Lang.Say("secret.copied", Lang.Duration(CopyTime)) : "";
        Warning = copied ? "" : Lang.Say("list.notCopied");
    }
}

/// <summary>
/// A secret outside its field. It stands in one place in memory and is wiped when it is disposed, so write "using var".
/// </summary>
public sealed class Secret : IDisposable
{
    // Without 0, O, 1, l and I, which look alike.
    private const string Signs = "abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private readonly char[] text;
    private bool wiped;

    public Secret(ReadOnlySpan<char> text)
    {
        // Memory that moves would leave copies behind.
        this.text = GC.AllocateUninitializedArray<char>(text.Length, true);
        text.CopyTo(this.text);
    }

    public int Length => text.Length;
    public bool IsEmpty => text.Length == 0;

    public ReadOnlySpan<char> Text
    {
        get
        {
            ObjectDisposedException.ThrowIf(wiped, this);
            return text;
        }
    }

    /// <summary>The bytes that most programs expect. Wipe them with <see cref="CryptographicOperations.ZeroMemory"/>.</summary>
    public byte[] ToUtf8()
    {
        byte[] bytes = GC.AllocateUninitializedArray<byte>(Encoding.UTF8.GetByteCount(Text), true);
        Encoding.UTF8.GetBytes(Text, bytes);
        return bytes;
    }

    /// <summary>A string, which nobody can wipe. Only for something that takes nothing else.</summary>
    public string ToText() => new(Text);

    /// <summary>Both are the same. The time that this takes says nothing about them.</summary>
    public bool Is(Secret other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return CryptographicOperations.FixedTimeEquals(MemoryMarshal.AsBytes(Text), MemoryMarshal.AsBytes(other.Text));
    }

    /// <summary>A new secret in groups of four that are easy to read and to type, for example "k7Fw-9qRt-Xm3P-vT6h-2nLc".</summary>
    /// <param name="groups">Five are far beyond every guess.</param>
    public static Secret Make(int groups = 5)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(groups, 3);
        Span<char> text = stackalloc char[groups * 5 - 1];
        // Many places ask for every kind of character.
        do
            for (int i = 0; i < text.Length; i++) text[i] = i % 5 == 4 ? '-' : Signs[RandomNumberGenerator.GetInt32(Signs.Length)];
        while (!(text.ContainsAnyInRange('a', 'z') && text.ContainsAnyInRange('A', 'Z') && text.ContainsAnyInRange('0', '9')));
        var made = new Secret(text);
        CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(text));
        return made;
    }

    /// <summary>
    /// A careful estimate. A word counts as a word and not by its letters, a year or "1234" counts little, and what comes twice counts once.
    /// </summary>
    public SecretStrength Strength
    {
        get
        {
            var text = Text;
            if (text.IsEmpty) return SecretStrength.None;
            int pool = (text.ContainsAnyInRange('a', 'z') ? 26 : 0) + (text.ContainsAnyInRange('A', 'Z') ? 26 : 0) + (text.ContainsAnyInRange('0', '9') ? 10 : 0);
            foreach (char sign in text)
                if (!char.IsAsciiLetterOrDigit(sign))
                {
                    pool += 33;
                    break;
                }
            double each = Math.Log2(pool), bits = 0;
            for (int i = 0; i < text.Length;)
            {
                int end = i + 1;
                if (char.IsLetter(text[i]))
                {
                    // "summer", "Summer" and "SUMMER" are words, "kFwR" is none.
                    bool large = char.IsUpper(text[i]) && end < text.Length && char.IsUpper(text[end]);
                    while (end < text.Length && (large ? char.IsUpper(text[end]) : char.IsLower(text[end]))) end++;
                    int length = end - i;
                    if (length >= 3) bits += Seen(text, i, end) ? 1 : Math.Min(length * 4.7, 13 + 2 * Math.Max(0, length - 9));
                    else bits += length * each;
                }
                else if (char.IsDigit(text[i]))
                {
                    while (end < text.Length && char.IsDigit(text[end])) end++;
                    var number = text[i..end];
                    if (Seen(text, i, end) && number.Length > 1) bits++;
                    else if (number.Length == 4 && (number.StartsWith("19") || number.StartsWith("20"))) bits += 6;
                    else
                        for (int k = 0; k < number.Length; k++)
                            bits += k > 0 && Math.Abs(number[k] - number[k - 1]) <= 1 ? 1 : number.Length > 2 ? 3.3 : each;
                }
                else bits += i > 0 && text[i] == text[i - 1] || text[i] is ' ' or '-' or '_' or '.' ? 1 : 5;
                i = end;
            }
            return bits switch { < 36 => SecretStrength.Weak, < 50 => SecretStrength.Fair, < 65 => SecretStrength.Good, _ => SecretStrength.Strong };
        }
    }

    private static bool Seen(ReadOnlySpan<char> text, int start, int end) => text[..start].Contains(text[start..end], StringComparison.OrdinalIgnoreCase);

    /// <summary>Never the secret, so it cannot get into a log by accident.</summary>
    public override string ToString() => nameof(Secret);

    public void Dispose()
    {
        Array.Clear(text);
        wiped = true;
    }
}
