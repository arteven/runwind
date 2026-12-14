using System.Globalization;
using System.Text;
using Runwind.Core.GameData.Db2;

namespace Runwind.Core.GameData;

/// <summary>A Lua table literal: the fields it names and the values it lists. Values are strings, numbers, booleans and tables.</summary>
internal sealed class LuaTable
{
    public Dictionary<string, object?> Fields { get; } = new(StringComparer.Ordinal);

    public List<object?> Items { get; } = [];

    public string? Text(string field) => Fields.GetValueOrDefault(field) as string;

    public double? Number(string field) => Fields.GetValueOrDefault(field) as double?;

    public LuaTable? Table(string field) => Fields.GetValueOrDefault(field) as LuaTable;
}

/// <summary>What the addon readers need of Lua source beside its tables.</summary>
internal static class LuaText
{
    /// <summary>The file with its comments blanked, so that none of them reads as a call or breaks a list off. Line breaks stay.</summary>
    public static string WithoutComments(string lua)
    {
        var text = new StringBuilder(lua.Length);
        for (var at = 0; at < lua.Length; at++)
        {
            var c = lua[at];
            if (c is '"' or '\'')
            {
                var close = EndOfString(lua, at);
                text.Append(lua, at, Math.Min(close + 1, lua.Length) - at);
                at = close;
            }
            else if (c == '-' && at + 1 < lua.Length && lua[at + 1] == '-')
            {
                var block = string.CompareOrdinal(lua, at + 2, "[[", 0, 2) == 0;
                var close = block ? lua.IndexOf("]]", at + 4, StringComparison.Ordinal) : lua.IndexOf('\n', at);
                var end = close < 0 ? lua.Length : block ? close + 2 : close;
                text.Append('\n', lua.AsSpan(at, end - at).Count('\n'));
                at = end - 1;
            }
            else
            {
                text.Append(c);
            }
        }

        return text.ToString();
    }

    /// <summary>Where the string that opens at <paramref name="quote"/> closes, or the last character of a text it never does in.</summary>
    public static int EndOfString(string text, int quote)
    {
        for (var at = quote + 1; at < text.Length; at++)
        {
            if (text[at] == '\\')
            {
                at++;
            }
            else if (text[at] == text[quote] || text[at] == '\n')
            {
                return at;
            }
        }

        return text.Length - 1;
    }
}

/// <summary>
/// Reads a table literal of an addon file, assigned to a name as <c>E.spell_db = { … }</c> or passed to a call. It reads data, not code: an expression it
/// doesn't know (a name, a call) is a value it passes over and reads as none, so a file that grows one still reads. A
/// download is untrusted, so how deep tables nest is bounded.
/// </summary>
internal sealed class LuaReader
{
    private const int MaxDepth = 16;

    private readonly string _text;
    private int _position;

    private LuaReader(string text) => _text = text;

    /// <summary>The table <paramref name="name"/> is assigned in <paramref name="text"/>, or null when it isn't assigned a table.</summary>
    /// <exception cref="GameDataRejectedException">The table breaks off or nests too deep.</exception>
    public static LuaTable? ReadAssigned(string text, string name)
    {
        var at = text.IndexOf(name, StringComparison.Ordinal);
        while (at >= 0)
        {
            var reader = new LuaReader(text) { _position = at + name.Length };
            reader.SkipSpace();
            if (reader.Take('=') && reader.SkipSpace() && reader.Peek() == '{')
            {
                return reader.ReadTable(0);
            }

            at = text.IndexOf(name, at + name.Length, StringComparison.Ordinal);
        }

        return null;
    }

    /// <summary>The table whose opening brace is at <paramref name="brace"/>.</summary>
    /// <exception cref="GameDataRejectedException">The table breaks off or nests too deep.</exception>
    public static LuaTable ReadAt(string text, int brace) => new LuaReader(text) { _position = brace }.ReadTable(0);

    private LuaTable ReadTable(int depth)
    {
        if (depth >= MaxDepth)
        {
            throw new GameDataRejectedException("a table in the file nests too deep");
        }

        _position++; // the opening brace
        var table = new LuaTable();
        while (true)
        {
            SkipSpace();
            switch (Peek())
            {
                case '\0':
                    throw new GameDataRejectedException("a table in the file breaks off");
                case '}':
                    _position++;
                    return table;
                case ',' or ';':
                    _position++;
                    continue;
            }

            var before = _position;
            if (ReadKey(depth) is { } key)
            {
                table.Fields[key] = ReadValue(depth);
            }
            else
            {
                table.Items.Add(ReadValue(depth));
            }

            if (_position == before)
            {
                throw new GameDataRejectedException($"a table in the file has something unreadable at {before}");
            }
        }
    }

    // The key an entry names (`["spec"]=` or `spec=`), moving past its `=`; null for a value that is just listed.
    private string? ReadKey(int depth)
    {
        if (Peek() == '[' && PeekAt(1) != '[')
        {
            _position++;
            SkipSpace();
            var key = ReadValue(depth);
            SkipSpace();
            if (!Take(']') || !SkipSpace() || !Take('='))
            {
                throw new GameDataRejectedException("a table in the file has a key with no value");
            }

            return Convert.ToString(key, CultureInfo.InvariantCulture) ?? string.Empty;
        }

        if (!IsNameStart(Peek()))
        {
            return null;
        }

        var start = _position;
        var end = start;
        while (end < _text.Length && IsNameChar(_text[end]))
        {
            end++;
        }

        var after = end;
        while (after < _text.Length && char.IsWhiteSpace(_text[after]))
        {
            after++;
        }

        // `name = value`, not `name == value` or a name that is itself the value.
        if (after < _text.Length && _text[after] == '=' && (after + 1 >= _text.Length || _text[after + 1] != '='))
        {
            _position = after + 1;
            return _text[start..end];
        }

        return null;
    }

    private object? ReadValue(int depth)
    {
        SkipSpace();
        var next = Peek();
        if (next == '{')
        {
            return ReadTable(depth + 1);
        }

        if (next is '"' or '\'')
        {
            return ReadString(next);
        }

        // Anything else up to the next comma or closing brace at this level: a number, a word, or an expression.
        var start = _position;
        var nesting = 0;
        while (_position < _text.Length)
        {
            var c = _text[_position];
            if (c is '"' or '\'')
            {
                ReadString(c);
                continue;
            }

            if (c is '(' or '[' or '{')
            {
                nesting++;
            }
            else if (c is ')' or ']' or '}')
            {
                if (nesting == 0)
                {
                    break;
                }

                nesting--;
            }
            else if (nesting == 0 && c is ',' or ';')
            {
                break;
            }
            else if (c == '-' && PeekAt(1) == '-')
            {
                break;
            }

            _position++;
        }

        var token = _text[start.._position].Trim();
        return token switch
        {
            "true" => true,
            "false" => false,
            _ when double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) => number,
            _ => null,
        };
    }

    private string ReadString(char quote)
    {
        _position++;
        var text = new StringBuilder();
        while (_position < _text.Length)
        {
            var c = _text[_position++];
            if (c == quote)
            {
                return text.ToString();
            }

            if (c == '\\' && _position < _text.Length)
            {
                var escaped = _text[_position++];
                text.Append(escaped switch { 'n' => '\n', 't' => '\t', _ => escaped });
            }
            else
            {
                text.Append(c);
            }
        }

        throw new GameDataRejectedException("a string in the file breaks off");
    }

    // True so that it reads in a condition after a Take.
    private bool SkipSpace()
    {
        while (_position < _text.Length)
        {
            if (char.IsWhiteSpace(_text[_position]))
            {
                _position++;
            }
            else if (_text[_position] == '-' && PeekAt(1) == '-')
            {
                SkipComment();
            }
            else
            {
                break;
            }
        }

        return true;
    }

    private void SkipComment()
    {
        _position += 2;
        if (Peek() == '[' && PeekAt(1) == '[')
        {
            var end = _text.IndexOf("]]", _position, StringComparison.Ordinal);
            _position = end < 0 ? _text.Length : end + 2;
            return;
        }

        var line = _text.IndexOf('\n', _position);
        _position = line < 0 ? _text.Length : line + 1;
    }

    private bool Take(char c)
    {
        if (Peek() != c)
        {
            return false;
        }

        _position++;
        return true;
    }

    private char Peek() => PeekAt(0);

    private char PeekAt(int ahead) => _position + ahead < _text.Length ? _text[_position + ahead] : '\0';

    private static bool IsNameStart(char c) => char.IsAsciiLetter(c) || c == '_';

    private static bool IsNameChar(char c) => char.IsAsciiLetterOrDigit(c) || c == '_';
}
