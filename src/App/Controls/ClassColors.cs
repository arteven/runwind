using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Runwind.App.Controls;

/// <summary>The colour of a World of Warcraft class, from its slug ("death-knight"). Used for the 3 px bar beside a name.</summary>
public sealed class ClassColors : IValueConverter
{
    public static readonly ClassColors Brush = new();

    private static readonly Dictionary<string, IBrush> Brushes = new(StringComparer.Ordinal)
    {
        ["death-knight"] = Make("#c41e3a"),
        ["demon-hunter"] = Make("#a330c9"),
        ["druid"] = Make("#ff7c0a"),
        ["evoker"] = Make("#33937f"),
        ["hunter"] = Make("#aad372"),
        ["mage"] = Make("#3fc7eb"),
        ["monk"] = Make("#00ff98"),
        ["paladin"] = Make("#f48cba"),
        ["priest"] = Make("#ffffff"),
        ["rogue"] = Make("#fff468"),
        ["shaman"] = Make("#0070dd"),
        ["warlock"] = Make("#8788ee"),
        ["warrior"] = Make("#c69b6d"),
    };

    private static readonly IBrush Unknown = Make("#93a0a8");

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string slug && Brushes.TryGetValue(slug, out var brush) ? brush : Unknown;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static IBrush Make(string hex) => new ImmutableSolidColorBrush(Color.Parse(hex));
}
