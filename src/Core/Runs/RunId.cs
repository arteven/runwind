using System.Security.Cryptography;

namespace Runwind.Core.Runs;

/// <summary>
/// A Run's identity in the Library: a ULID, so ids sort by when they were made and are safe as
/// folder names. Not the Raider.IO id: that is the Run's <see cref="RunOrigin"/>, the dedupe key.
/// </summary>
public readonly record struct RunId
{
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    private const int Length = 26;

    private static readonly Lock MonotonicLock = new();
    private static UInt128 _last;

    private RunId(string value) => Value = value;

    /// <summary>The 26-character Crockford base32 text.</summary>
    public string Value { get; }

    /// <summary>
    /// A new id: the time in milliseconds, then 80 random bits. Ids made by one process never go
    /// backwards, even within one millisecond or if the clock steps back: the Library sorts by them.
    /// </summary>
    public static RunId New(TimeProvider timeProvider)
    {
        Span<byte> random = stackalloc byte[10];
        RandomNumberGenerator.Fill(random);

        // The time, then each random byte shifted in below it: 48 + 80 bits.
        UInt128 value = (ulong)timeProvider.GetUtcNow().ToUnixTimeMilliseconds();
        foreach (var b in random)
        {
            value = (value << 8) | b;
        }

        lock (MonotonicLock)
        {
            if (value <= _last)
            {
                value = _last + 1;
            }

            _last = value;
        }

        var chars = new char[Length];
        for (var i = Length - 1; i >= 0; i--)
        {
            chars[i] = Alphabet[(int)(value & 31)];
            value >>= 5;
        }

        return new RunId(new string(chars));
    }

    /// <summary>Reads an id back. False for anything that is not a well-formed ULID.</summary>
    public static bool TryParse(string? text, out RunId id)
    {
        id = default;
        if (text is null || text.Length != Length)
        {
            return false;
        }

        // 26 base32 characters are 130 bits, so the first one may hold only the top 3 of them.
        if (text[0] > '7')
        {
            return false;
        }

        foreach (var c in text)
        {
            if (!Alphabet.Contains(c, StringComparison.Ordinal))
            {
                return false;
            }
        }

        id = new RunId(text);
        return true;
    }

    public static RunId Parse(string text) =>
        TryParse(text, out var id) ? id : throw new FormatException($"'{text}' is not a Run id.");

    public override string ToString() => Value;
}
