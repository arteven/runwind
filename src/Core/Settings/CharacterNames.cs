namespace Runwind.Core.Settings;

/// <summary>
/// How character names are told apart: by name alone, ignoring case, because a recorded Run's roster has a realm only where two
/// names repeat. The one place the rule is written, for Your characters and the settings that keep the ones added by hand.
/// </summary>
public static class CharacterNames
{
    public static StringComparer Comparer => StringComparer.OrdinalIgnoreCase;
}
