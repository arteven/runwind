namespace Runwind.Core.GameData;

/// <summary>
/// The name of a spell's icon file, without its extension, as a Log names it: "spell_holy_flashheal". It goes into a
/// URL and a file path, so only a plain lowercase file name is one.
/// </summary>
public sealed record IconName
{
    private const string Extension = ".jpg";
    private const int Longest = 128;

    private IconName(string value) => Value = value;

    public string Value { get; }

    /// <summary>The file the icon is, on the host and in the cache.</summary>
    public string FileName => Value + Extension;

    /// <summary>
    /// The icon a Log's file name stands for ("Spell_Holy_FlashHeal.jpg"), or null for one that names none. The host's
    /// names are lowercase only.
    /// </summary>
    public static IconName? Of(string? fileName)
    {
        var name = fileName?.ToLowerInvariant();
        if (name is not null && name.EndsWith(Extension, StringComparison.Ordinal))
        {
            name = name[..^Extension.Length];
        }

        return name is { Length: > 0 and <= Longest } && char.IsAsciiLetterOrDigit(name[0]) && name.All(IsAllowed)
            ? new IconName(name)
            : null;
    }

    public override string ToString() => Value;

    private static bool IsAllowed(char letter) => char.IsAsciiLetterOrDigit(letter) || letter is '_' or '-' or '.' or '(' or ')' or '\'';
}
