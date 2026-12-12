using System.Globalization;

namespace Runwind.Core.GameData.Db2;

/// <summary>
/// Reads one table as wago.tools serves it: comma-separated, its first row the column names, a field
/// with a comma, a quote or a line break in quotes. Columns are asked for by name, so ones that are
/// added or moved change nothing. One row is held at a time.
/// </summary>
internal sealed class CsvTable : IDisposable
{
    private readonly TextReader _reader;
    private readonly char[] _buffer = new char[1 << 16];
    private readonly List<int> _ends = [];
    private readonly string _name;
    private readonly Dictionary<string, int> _columns;
    private char[] _row = new char[4096];
    private int _length;
    private int _position;
    private int _filled;

    public CsvTable(string name, Stream stream)
    {
        _name = name;
        _reader = new StreamReader(stream);
        if (!ReadFields())
        {
            throw new GameDataRejectedException($"{name} is empty");
        }

        _columns = new Dictionary<string, int>(_ends.Count, StringComparer.Ordinal);
        for (var index = 0; index < _ends.Count; index++)
        {
            var column = Field(index).ToString();
            if (!_columns.TryAdd(column, index))
            {
                throw new GameDataRejectedException($"{name} has two {column} columns");
            }
        }
    }

    /// <summary>How many rows have been read, without the column names.</summary>
    public int Rows { get; private set; }

    public bool Has(string column) => _columns.ContainsKey(column);

    /// <exception cref="GameDataRejectedException">The table has no such column.</exception>
    public int Column(string column) => _columns.TryGetValue(column, out var index)
        ? index
        : throw new GameDataRejectedException($"{_name} has no {column} column");

    /// <summary>Goes on to the next row.</summary>
    public bool Read()
    {
        do
        {
            if (!ReadFields())
            {
                return false;
            }
        }
        while (_ends.Count == 1 && _length == 0);

        if (_ends.Count < _columns.Count)
        {
            throw new GameDataRejectedException($"{_name} breaks off in row {Rows + 1}");
        }

        Rows++;
        return true;
    }

    public ReadOnlySpan<char> Field(int column)
    {
        var start = column == 0 ? 0 : _ends[column - 1];
        return _row.AsSpan(start, _ends[column] - start);
    }

    public string Text(int column) => Field(column).ToString();

    public int Integer(int column) => int.TryParse(Field(column), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
        ? value
        : throw new GameDataRejectedException($"{_name} has \"{Field(column)}\" where a whole number belongs, in row {Rows}");

    public double Number(int column) => double.TryParse(Field(column), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
        ? value
        : throw new GameDataRejectedException($"{_name} has \"{Field(column)}\" where a number belongs, in row {Rows}");

    public void Dispose() => _reader.Dispose();

    // One record: its fields end to end in _row, each ending where _ends says. False at the end of the file.
    private bool ReadFields()
    {
        _ends.Clear();
        _length = 0;
        var quoted = false;
        var any = false;
        while (true)
        {
            var next = Next();
            if (next < 0)
            {
                if (quoted)
                {
                    throw new GameDataRejectedException($"{_name} breaks off inside a quoted field");
                }

                if (!any)
                {
                    return false;
                }

                _ends.Add(_length);
                return true;
            }

            var character = (char)next;
            any = true;
            if (quoted)
            {
                if (character != '"')
                {
                    Append(character);
                }
                else if (Peek() == '"')
                {
                    Append((char)Next());
                }
                else
                {
                    quoted = false;
                }

                continue;
            }

            switch (character)
            {
                case '"':
                    quoted = true;
                    break;
                case ',':
                    _ends.Add(_length);
                    break;
                case '\r':
                    break;
                case '\n':
                    _ends.Add(_length);
                    return true;
                default:
                    Append(character);
                    break;
            }
        }
    }

    private void Append(char character)
    {
        if (_length == _row.Length)
        {
            Array.Resize(ref _row, _row.Length * 2);
        }

        _row[_length++] = character;
    }

    private int Next()
    {
        var next = Peek();
        if (next >= 0)
        {
            _position++;
        }

        return next;
    }

    private int Peek()
    {
        if (_position == _filled)
        {
            _filled = _reader.Read(_buffer, 0, _buffer.Length);
            _position = 0;
            if (_filled == 0)
            {
                return -1;
            }
        }

        return _buffer[_position];
    }
}

/// <summary>A download that failed its check: the message says on what.</summary>
internal sealed class GameDataRejectedException(string message) : Exception(message);
