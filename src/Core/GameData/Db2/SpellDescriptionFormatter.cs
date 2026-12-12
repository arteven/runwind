using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Runwind.Core.GameData.Db2;

/// <summary>
/// Fills in the <c>$</c> tokens of a spell's description template. A value the tables don't settle (an
/// amount that scales, a zero, a token that isn't known) comes out as <see cref="Unknown"/>: never a
/// number that might be wrong. A condition on the player's talents takes its "without them" branch.
/// </summary>
internal sealed partial class SpellDescriptionFormatter(SpellTemplates templates)
{
    private readonly SpellTemplates _templates = templates;

    public const string Unknown = "X";

    // Descriptions that quote one another stop here, so a pair that quote each other ends.
    private const int MaxDepth = 4;

    // The difficulty a Mythic+ Run is played on: a condition on it is one that can be answered.
    private const int MythicKeystone = 8;

    private readonly Dictionary<(int Spell, bool Aura), string> _done = [];

    public string Description(int spell) => Of(spell, aura: false, depth: 0);

    public string AuraDescription(int spell) => Of(spell, aura: true, depth: 0);

    private string Of(int spell, bool aura, int depth)
    {
        if (_done.TryGetValue((spell, aura), out var done))
        {
            return done;
        }

        var written = aura ? _templates.AuraDescriptions : _templates.Descriptions;
        if (depth > MaxDepth || !written.TryGetValue(spell, out var template))
        {
            return string.Empty;
        }

        var text = Tidy(new Filling(this, spell, depth).Fill(StripMarkup(template)));
        // One filled in deep inside another may have had its own quotes cut off: only a whole one is kept.
        if (depth == 0)
        {
            _done[(spell, aura)] = text;
        }

        return text;
    }

    // The game's colours, links and textures mean nothing here; its plural form becomes the other one.
    private static string StripMarkup(string text) => text.Contains('|', StringComparison.Ordinal)
        ? Markup().Replace(PipePlural().Replace(text, "$$l$1:$2;").Replace("|n", "\n", StringComparison.OrdinalIgnoreCase), string.Empty)
        : text;

    private static string Tidy(string text) => string.Join(
        '\n',
        text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => Spaces().Replace(line, " ").Trim())
            .Where(line => line.Length > 0));

    private static string Number(double value, int? decimals = null) =>
        Math.Abs(value).ToString(decimals is { } places ? "F" + places.ToString(CultureInfo.InvariantCulture) : "0.##", CultureInfo.InvariantCulture);

    private static string Length(double seconds) => seconds switch
    {
        < 60 => $"{Number(seconds)} sec",
        < 3600 => $"{Number(seconds / 60)} min",
        _ => $"{Number(seconds / 3600)} hr",
    };

    // A token's value with its sign, or null when the tables don't settle it. A duration is in seconds.
    private double? Value(int spell, char letter, int effect)
    {
        letter = char.ToLowerInvariant(letter);
        var has = _templates.Effects.TryGetValue((spell, effect), out var found);
        var fixedValue = has && !found.IsAmount && !found.IsScaled && found.Points != 0 ? found.Points : (double?)null;
        return letter switch
        {
            's' or 'm' or 'w' => fixedValue,
            'o' => fixedValue is { } each && found.PeriodMs > 0 && Duration(spell) is { } lasts ? each * lasts / (found.PeriodMs / 1000.0) : null,
            't' => has && found.PeriodMs > 0 ? found.PeriodMs / 1000.0 : null,
            'a' => has && found.Radius > 0 ? found.Radius : null,
            'x' => has && found.ChainTargets > 0 ? found.ChainTargets : null,
            'e' => has && found.Amplitude != 0 ? found.Amplitude : null,
            'd' => Duration(spell),
            'u' => Positive(_templates.MaxStacks, spell),
            'n' => Positive(_templates.ProcCharges, spell),
            'h' => Positive(_templates.ProcChances, spell) is { } chance and <= 100 ? chance : null,
            _ => null,
        };
    }

    private double? Duration(int spell) => Positive(_templates.Durations, spell) is { } milliseconds ? milliseconds / 1000.0 : null;

    private static double? Positive(Dictionary<int, int> values, int spell) =>
        values.TryGetValue(spell, out var value) && value > 0 ? value : null;

    // One template being filled in: whose tokens they are, and the last number written, for a plural after it.
    private sealed class Filling(SpellDescriptionFormatter formatter, int spell, int depth)
    {
        private readonly StringBuilder _text = new();
        private double? _last;

        private SpellDescriptionFormatter Formatter => formatter;

        public string Fill(string template)
        {
            var position = 0;
            while (position < template.Length)
            {
                var dollar = template.IndexOf('$', position);
                if (dollar < 0)
                {
                    _text.Append(template, position, template.Length - position);
                    break;
                }

                _text.Append(template, position, dollar - position);
                position = Expand(template, dollar);
            }

            return _text.ToString();
        }

        // Writes what the token at `dollar` stands for and returns where the template goes on.
        private int Expand(string template, int dollar)
        {
            var next = dollar + 1;
            if (next >= template.Length)
            {
                return next;
            }

            switch (template[next])
            {
                case '?':
                    var (chosen, after) = Choose(template, dollar);
                    Fill(chosen, keep: true);
                    return after;
                case '{':
                    return Expression(template, next);
                case '@':
                    return Reference(template, next);
                case '<':
                    // A variable the tables define elsewhere, in a language of its own.
                    var close = template.IndexOf('>', next);
                    _text.Append(Unknown);
                    _last = null;
                    return close < 0 ? template.Length : close + 1;
                case '/' or '*':
                    return Scaled(template, next);
            }

            if (Plural().Match(template, next) is { Success: true } plural && plural.Index == next)
            {
                _text.Append(_last == 1 ? plural.Groups[1].Value : plural.Groups[2].Value);
                return next + plural.Length;
            }

            if (Gender().Match(template, next) is { Success: true } gender && gender.Index == next)
            {
                _text.Append(gender.Groups[1].Value);
                return next + gender.Length;
            }

            if (Token().Match(template, next) is not { Success: true } token || token.Index != next)
            {
                return next;
            }

            Write(token, factor: 1);
            return next + token.Length;
        }

        // Fills a piece of this template onto the same text.
        private void Fill(string piece, bool keep)
        {
            var position = 0;
            while (keep && position < piece.Length)
            {
                var dollar = piece.IndexOf('$', position);
                if (dollar < 0)
                {
                    _text.Append(piece, position, piece.Length - position);
                    return;
                }

                _text.Append(piece, position, dollar - position);
                position = Expand(piece, dollar);
            }
        }

        private void Write(Match token, double factor)
        {
            var (of, letter, effect) = Parts(token);
            if (char.ToLowerInvariant(letter) == 'd' && factor == 1)
            {
                var lasts = formatter._templates.Durations.GetValueOrDefault(of);
                _text.Append(lasts > 0 ? Length(lasts / 1000.0) : lasts < 0 ? "until cancelled" : Unknown);
                _last = null;
                return;
            }

            _last = formatter.Value(of, letter, effect) is { } value ? Math.Abs(value * factor) : null;
            _text.Append(_last is { } number ? Number(number) : Unknown);
        }

        // Only a variable of one letter is read: a longer one ("$proccooldown", "$MW", "$ec2s1") is another thing
        // altogether, and comes back as no letter, which has no value.
        private (int Spell, char Letter, int Effect) Parts(Match token) => (
            int.TryParse(token.Groups[1].Value, CultureInfo.InvariantCulture, out var other) ? other : spell,
            token.Groups[2].Length == 1 && token.Groups[4].Length == 0 ? token.Groups[2].Value[0] : default,
            int.TryParse(token.Groups[3].Value, CultureInfo.InvariantCulture, out var effect) ? effect : 1);

        // "$/1000;s1" and "$*2;s1": the value divided or multiplied.
        private int Scaled(string template, int at)
        {
            var semicolon = template.IndexOf(';', at);
            if (semicolon < 0
                || !double.TryParse(template.AsSpan(at + 1, semicolon - at - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out var by)
                || by == 0
                || Token().Match(template, semicolon + 1) is not { Success: true } token
                || token.Index != semicolon + 1)
            {
                _text.Append(Unknown);
                return template.Length;
            }

            Write(token, template[at] == '/' ? 1 / by : by);
            return semicolon + 1 + token.Length;
        }

        // "${$s1*2}.1": arithmetic on values, then how many decimals to write.
        private int Expression(string template, int open)
        {
            var (inner, after) = Enclosed(template, open, '{', '}');
            int? decimals = null;
            if (after + 1 < template.Length && template[after] == '.' && char.IsAsciiDigit(template[after + 1]))
            {
                decimals = template[after + 1] - '0';
                after += 2;
            }

            _last = new Arithmetic(this, inner).Evaluate() is { } value && double.IsFinite(value) ? Math.Abs(value) : null;
            _text.Append(_last is { } number ? Number(number, decimals) : Unknown);
            return after;
        }

        // "$@spellname123" and its like.
        private int Reference(string template, int at)
        {
            var match = At().Match(template, at);
            if (!match.Success || match.Index != at)
            {
                return at + 1;
            }

            var other = int.TryParse(match.Groups[2].Value, CultureInfo.InvariantCulture, out var id) ? id : spell;
            _text.Append(match.Groups[1].Value switch
            {
                "spelldesc" or "spelltooltip" => formatter.Of(other, aura: false, depth + 1),
                "spellaura" or "auradesc" => formatter.Of(other, aura: true, depth + 1),
                "spellname" => formatter._templates.Names.GetValueOrDefault(other, Unknown),
                "auracaster" => "the caster",
                _ => string.Empty,
            });
            _last = null;
            return at + match.Length;
        }

        // "$?cond[then]?cond[then][else]": the branch that holds, and where the template goes on.
        private static (string Chosen, int After) Choose(string template, int dollar)
        {
            var position = dollar + 2;
            string? chosen = null;
            while (true)
            {
                var open = template.IndexOf('[', position);
                if (open < 0)
                {
                    return (chosen ?? string.Empty, position);
                }

                var holds = Holds(template[position..open]);
                var (body, after) = Enclosed(template, open, '[', ']');
                chosen ??= holds ? body : null;
                position = after;
                if (position < template.Length && template[position] == '?')
                {
                    position++;
                    continue;
                }

                if (position < template.Length && template[position] == '[')
                {
                    var (otherwise, end) = Enclosed(template, position, '[', ']');
                    return (chosen ?? otherwise, end);
                }

                return (chosen ?? string.Empty, position);
            }
        }

        // Only the difficulty is known. What depends on talents, auras or values is taken not to hold.
        private static bool Holds(string condition) => condition
            .Replace("?", string.Empty, StringComparison.Ordinal)
            .Split('|')
            .Any(either => either.Split('&').All(term =>
                Difficulty().Match(term) is { Success: true } match
                && int.TryParse(match.Groups[2].Value, CultureInfo.InvariantCulture, out var difficulty)
                && (difficulty == MythicKeystone) == (match.Groups[1].Length == 0)));

        // What is between the bracket at `open` and the one that closes it, and where the template goes on.
        private static (string Inner, int After) Enclosed(string template, int open, char opening, char closing)
        {
            var depth = 0;
            for (var index = open; index < template.Length; index++)
            {
                if (template[index] == opening)
                {
                    depth++;
                }
                else if (template[index] == closing && --depth == 0)
                {
                    return (template[(open + 1)..index], index + 1);
                }
            }

            return (template[(open + 1)..], template.Length);
        }

        // + - * / and brackets over numbers and tokens. Anything else makes the whole of it unknown.
        private sealed class Arithmetic(Filling filling, string text)
        {
            private int _position;

            public double? Evaluate() => Sum() is { } value && Peek() == '\0' ? value : null;

            private double? Sum()
            {
                var value = Product();
                while (value is not null && Peek() is '+' or '-')
                {
                    var sign = text[_position++] == '+' ? 1 : -1;
                    value += sign * Product();
                }

                return value;
            }

            private double? Product()
            {
                var value = Factor();
                while (value is not null && Peek() is '*' or '/')
                {
                    var times = text[_position++] == '*';
                    var other = Factor();
                    value = times ? value * other : value / other;
                }

                return value;
            }

            private double? Factor()
            {
                switch (Peek())
                {
                    case '-':
                        _position++;
                        return -Factor();
                    case '(':
                        _position++;
                        return Closed(')');
                    case '$':
                        return Variable();
                }

                var start = _position;
                while (_position < text.Length && (char.IsAsciiDigit(text[_position]) || text[_position] == '.'))
                {
                    _position++;
                }

                return double.TryParse(text.AsSpan(start, _position - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
            }

            private double? Variable()
            {
                var next = _position + 1;
                if (next < text.Length && text[next] == '{')
                {
                    _position = next + 1;
                    return Closed('}');
                }

                if (Token().Match(text, next) is not { Success: true } token || token.Index != next)
                {
                    return null;
                }

                _position = next + token.Length;
                var (of, letter, effect) = filling.Parts(token);
                return filling.Formatter.Value(of, letter, effect);
            }

            private double? Closed(char closing)
            {
                var value = Sum();
                if (Peek() != closing)
                {
                    return null;
                }

                _position++;
                return value;
            }

            private char Peek()
            {
                while (_position < text.Length && char.IsWhiteSpace(text[_position]))
                {
                    _position++;
                }

                return _position < text.Length ? text[_position] : '\0';
            }
        }
    }

    [GeneratedRegex(@"\|c[0-9A-F]{8}|\|cn[^:|]*:|\|H[^|]*\|h|\|T[^|]*\|t|\|A[^|]*\|a|\|[rh]", RegexOptions.IgnoreCase)]
    private static partial Regex Markup();

    [GeneratedRegex(@"\|4([^:;|]*):([^:;|]*);")]
    private static partial Regex PipePlural();

    [GeneratedRegex(@"[ \t ]+")]
    private static partial Regex Spaces();

    // "$s1", "$d" and "$123456s2": whose, which kind of value, and of which effect. The whole of a longer name.
    [GeneratedRegex(@"\G(\d*)([a-zA-Z]+)(\d*)((?:[a-zA-Z]+\d+)*)")]
    private static partial Regex Token();

    [GeneratedRegex(@"\G[lL]([^:;$\[\]]*):([^:;$\[\]]*);")]
    private static partial Regex Plural();

    [GeneratedRegex(@"\G[gG]([^:;$\[\]]*):([^:;$\[\]]*);")]
    private static partial Regex Gender();

    [GeneratedRegex(@"\G@([a-z]+)(\d*)")]
    private static partial Regex At();

    [GeneratedRegex(@"^\(*\s*(!?)DIFF(\d+)\s*\)*$")]
    private static partial Regex Difficulty();
}
