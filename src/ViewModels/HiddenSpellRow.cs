using System.Windows.Input;
using Runwind.Core.Settings;

namespace Runwind.ViewModels;

/// <summary>A line of Settings → Hidden spells.</summary>
/// <param name="ShowCommand">Shows the spell again; it takes <paramref name="Spell"/>.</param>
public sealed record HiddenSpellRow(SpellKey Spell, ICommand ShowCommand)
{
    public string Name => Spell.Label;

    /// <summary>"Player" or "Enemy": whose spell it is.</summary>
    public string Side => Spell.Side switch
    {
        SpellSide.Player => "Player",
        SpellSide.Enemy => "Enemy",
        _ => throw new InvalidOperationException($"Unhandled side {Spell.Side}"),
    };
}
