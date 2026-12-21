using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Runwind.ViewModels;

namespace Runwind.App.Controls;

/// <summary>
/// The Library's Footage column as one line of text: the platform names, an unavailable one struck
/// through, an hourglass after a Recording that is Temporary, "—" for none. One text block, so that a long list is trimmed like any other cell.
/// </summary>
public static class FootageCellsText
{
    public static readonly AttachedProperty<IReadOnlyList<FootageCell>?> CellsProperty =
        AvaloniaProperty.RegisterAttached<TextBlock, IReadOnlyList<FootageCell>?>("Cells", typeof(FootageCellsText));

    static FootageCellsText() => CellsProperty.Changed.AddClassHandler<TextBlock>((text, change) => Show(text, change.GetNewValue<IReadOnlyList<FootageCell>?>()));

    public static IReadOnlyList<FootageCell>? GetCells(TextBlock text) => text.GetValue(CellsProperty);

    public static void SetCells(TextBlock text, IReadOnlyList<FootageCell>? cells) => text.SetValue(CellsProperty, cells);

    private static void Show(TextBlock text, IReadOnlyList<FootageCell>? cells)
    {
        var inlines = new InlineCollection();
        foreach (var cell in cells ?? [])
        {
            if (inlines.Count > 0)
            {
                inlines.Add(new Run(", "));
            }

            var name = new Run(cell.Platform);
            if (cell.IsUnavailable)
            {
                name.TextDecorations = TextDecorations.Strikethrough;
            }

            inlines.Add(name);
            if (cell.IsTemporary)
            {
                inlines.Add(Hourglass(text));
            }
        }

        if (inlines.Count == 0)
        {
            inlines.Add(new Run("—"));
        }

        text.Inlines = inlines;
    }

    // The muted hourglass of a Temporary Recording, in the colour of the text it follows. Its meaning is in the cell's tooltip.
    private static InlineUIContainer Hourglass(TextBlock text)
    {
        var icon = new PathIcon { Width = 9, Height = 9, Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        if (text.TryFindResource("Icon.Hourglass", text.ActualThemeVariant, out var resource) && resource is Geometry geometry)
        {
            icon.Data = geometry;
        }

        icon.Bind(TemplatedControl.ForegroundProperty, text.GetObservable(TextBlock.ForegroundProperty));
        return new InlineUIContainer(icon) { BaselineAlignment = BaselineAlignment.Center };
    }
}
