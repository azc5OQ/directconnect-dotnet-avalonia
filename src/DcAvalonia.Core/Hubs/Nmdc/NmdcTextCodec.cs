using System.Globalization;
using System.Text;

namespace DcAvalonia.Core.Hubs.Nmdc;

/// <summary>
/// Class that decodes and encodes NMDC text. NMDC has no fixed encoding: hubs use UTF-8 or a regional code page
/// such as windows-1251 for Russian hubs and windows-1250 for Central European hubs.
/// In automatic mode each line that is valid UTF-8 is read as UTF-8. Other lines are read as windows-1251 when most of their
/// letters are in the Cyrillic byte range or when runs that look like Russian words outweigh other runs of such bytes, otherwise
/// in the regional fallback code page. The choice locks once enough text was seen.
/// </summary>
public sealed class NmdcTextCodec
{
    /// <summary>
    /// Setting value that selects automatic detection.
    /// </summary>
    public const String AutoName = "auto";

    private const Int32 LockThreshold = 60;
    private const Double CyrillicRatio = 0.45;
    private const Int32 MinWordLength = 3;

    /// <summary>
    /// Constructor that registers the code page encodings, which .NET does not load by default.
    /// </summary>
    static NmdcTextCodec()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    /// <summary>
    /// Constructor that selects automatic mode for "auto" or an empty name, and a fixed encoding for any other name.
    /// </summary>
    public NmdcTextCodec(String encodingName)
    {
        String trimmed = encodingName.Trim();
        this.IsAuto = trimmed.Length == 0 || String.Equals(trimmed, AutoName, StringComparison.OrdinalIgnoreCase);
        this._fallback = GetRegionalFallback();
        this._cyrillic = Resolve("windows-1251");
        this._fixed = this.IsAuto ? this._fallback : Resolve(trimmed);
        this._eightBit = this._fallback;
    }

    /// <summary>
    /// Method that returns the encoding with the given name, or UTF-8 when the name is unknown.
    /// </summary>
    public static Encoding Resolve(String name)
    {
        try
        {
            return Encoding.GetEncoding(name);
        }
        catch (ArgumentException)
        {
            return _utf8;
        }
    }

    /// <summary>
    /// Method that picks the 8-bit code page for non-Cyrillic text from the system culture, for example windows-1252 on a Western European system.
    /// </summary>
    public static Encoding GetRegionalFallback()
    {
        Int32 codePage = CultureInfo.CurrentCulture.TextInfo.ANSICodePage;
        bool isUsable = codePage >= 1250 && codePage <= 1258 && codePage != 1251;
        return Resolve(isUsable ? $"windows-{codePage}" : "windows-1252");
    }

    /// <summary>
    /// Method that decodes one line.
    /// </summary>
    public String Decode(Byte[] data)
    {
        if (!this.IsAuto)
        {
            return this._fixed.GetString(data);
        }
        Int32 firstHigh = data.AsSpan().IndexOfAnyInRange((Byte)0x80, (Byte)0xFF);
        if (firstHigh < 0)
        {
            return Encoding.ASCII.GetString(data);
        }
        String? utf8Text = TryDecodeUtf8(data);
        if (utf8Text != null)
        {
            this._utf8Lines++;
            return utf8Text;
        }
        this._eightBitLines++;
        if (!this.IsLocked)
        {
            this.CountLetters(data);
        }
        return this._eightBit.GetString(data);
    }

    /// <summary>
    /// Method that encodes text for sending, in the encoding the hub was seen to use.
    /// </summary>
    public Byte[] Encode(String text)
    {
        return this.Encoding.GetBytes(text);
    }

    /// <summary>
    /// Method that strictly decodes UTF-8. It returns null when the bytes are not valid UTF-8.
    /// </summary>
    private static String? TryDecodeUtf8(Byte[] data)
    {
        try
        {
            return _strictUtf8.GetString(data);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>
    /// Method that counts the bytes in the Cyrillic letter range of windows-1251 against ASCII letters and updates the 8-bit choice.
    /// Two rules choose windows-1251. The first: more than CyrillicRatio of all letters are in the Cyrillic range. The second covers a
    /// Russian name inside an English line, as hub bots write it: the runs of Cyrillic range bytes that look like Russian words
    /// outweigh all other runs of such bytes. The second rule must not take ASCII art for words, because welcome messages of
    /// Western and Central European hubs draw with runs of bytes such as Û, Ü and ß, which are Cyrillic capitals in windows-1251.
    /// </summary>
    private void CountLetters(Byte[] data)
    {
        Int32 runStart = -1;
        for (Int32 index = 0; index <= data.Length; index++)
        {
            Byte value = index < data.Length ? data[index] : (Byte)0;
            bool isCyrillicByte = index < data.Length && (value >= 0xC0 || value == 0xA8 || value == 0xB8);
            if (isCyrillicByte)
            {
                this._highLetters++;
                runStart = runStart < 0 ? index : runStart;
                continue;
            }
            bool isAsciiLetter = (value >= (Byte)'A' && value <= (Byte)'Z') || (value >= (Byte)'a' && value <= (Byte)'z');
            if (isAsciiLetter)
            {
                this._asciiLetters++;
            }
            if (runStart >= 0)
            {
                this.CountRun(data.AsSpan(runStart, index - runStart));
                runStart = -1;
            }
        }
        Double ratio = (Double)this._highLetters / Math.Max(1, this._highLetters + this._asciiLetters);
        bool isCyrillic = ratio > CyrillicRatio || this._lettersInWords > this._lettersInOtherRuns;
        Encoding chosen = isCyrillic ? this._cyrillic : this._fallback;
        bool changed = chosen.CodePage != this._eightBit.CodePage;
        this._eightBit = chosen;
        if (this._highLetters >= LockThreshold)
        {
            this.IsLocked = true;
            this.Detected?.Invoke(this, EventArgs.Empty);
            return;
        }
        if (changed)
        {
            this.Detected?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Method that adds a finished run of Cyrillic range bytes to the bytes in word-like runs or in other runs. A run looks like a
    /// Russian word when it has at least MinWordLength bytes, not all the same, and at least half of them are lowercase letters in
    /// windows-1251 (0xE0 to 0xFF, and 0xB8 for ё). Runs of one repeated byte and runs of capitals only are left out, since ASCII
    /// art is made of them, and so are shorter runs, since accented letters of Central and Western European words stand alone.
    /// </summary>
    private void CountRun(ReadOnlySpan<Byte> run)
    {
        Int32 lowercase = 0;
        bool isRepeated = true;
        foreach (Byte value in run)
        {
            if (value >= 0xE0 || value == 0xB8)
            {
                lowercase++;
            }
            if (value != run[0])
            {
                isRepeated = false;
            }
        }
        bool isWord = run.Length >= MinWordLength && !isRepeated && lowercase * 2 >= run.Length;
        if (isWord)
        {
            this._lettersInWords += run.Length;
        }
        else
        {
            this._lettersInOtherRuns += run.Length;
        }
    }

    /// <summary>
    /// Event raised when automatic mode changes or locks its choice.
    /// </summary>
    public event EventHandler? Detected;

    /// <summary>
    /// Whether the encoding is detected automatically.
    /// </summary>
    public bool IsAuto { get; }

    /// <summary>
    /// Whether automatic mode stopped counting because it saw enough text.
    /// </summary>
    public bool IsLocked { get; private set; }

    /// <summary>
    /// Setting value: "auto" or the encoding name.
    /// </summary>
    public String SettingName => this.IsAuto ? AutoName : this._fixed.WebName;

    /// <summary>
    /// Encoding used for sending: UTF-8 when the hub sends more UTF-8 lines than 8-bit lines, otherwise the 8-bit choice.
    /// </summary>
    public Encoding Encoding
    {
        get
        {
            if (!this.IsAuto)
            {
                return this._fixed;
            }
            return this._utf8Lines > this._eightBitLines ? _utf8 : this._eightBit;
        }
    }

    /// <summary>
    /// Text for display, for example "Auto: windows-1251" or "utf-8".
    /// </summary>
    public String DisplayName => this.IsAuto ? $"Auto: {this.Encoding.WebName}" : this._fixed.WebName;

    private static readonly Encoding _utf8 = new UTF8Encoding(false);
    private static readonly Encoding _strictUtf8 = new UTF8Encoding(false, true);
    private readonly Encoding _fixed;
    private readonly Encoding _cyrillic;
    private readonly Encoding _fallback;
    private Encoding _eightBit;
    private Int32 _utf8Lines;
    private Int32 _eightBitLines;
    private Int32 _highLetters;
    private Int32 _asciiLetters;
    private Int32 _lettersInWords;
    private Int32 _lettersInOtherRuns;
}
