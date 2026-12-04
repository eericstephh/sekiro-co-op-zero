using System.Text;

namespace SekiroCoopHub.ModIntegration.Ini;

/// <summary>
/// A comment-preserving INI document. Sekiro Co-op treats section headers as cosmetic
/// grouping and looks keys up globally, so keys are updated wherever they occur.
/// </summary>
public sealed class IniDocument
{
    private readonly List<IniLine> _lines;
    private string _newLine;
    private bool _hasBom;
    private bool _endsWithNewLine;

    private IniDocument(List<IniLine> lines, string newLine, bool hasBom, bool endsWithNewLine)
    {
        _lines = lines;
        _newLine = newLine;
        _hasBom = hasBom;
        _endsWithNewLine = endsWithNewLine;
    }

    public static IniDocument Parse(string? text)
    {
        text ??= string.Empty;
        var hasBom = text.Length > 0 && text[0] == '\uFEFF';
        if (hasBom)
        {
            text = text[1..];
        }

        var newLine = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var endsWithNewLine = text.EndsWith('\n');
        var normalized = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var rawLines = normalized.Split('\n');
        var lines = new List<IniLine>(rawLines.Length);
        for (var i = 0; i < rawLines.Length; i++)
        {
            if (i == rawLines.Length - 1 && rawLines[i].Length == 0)
            {
                continue;
            }

            lines.Add(IniLine.Parse(rawLines[i]));
        }

        return new IniDocument(lines, newLine, hasBom, endsWithNewLine);
    }

    public IReadOnlyDictionary<string, string> Values
    {
        get
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in _lines)
            {
                if (line.Key is not null)
                {
                    result[line.Key] = line.Value ?? string.Empty;
                }
            }

            return result;
        }
    }

    public string? Get(string key)
    {
        for (var i = _lines.Count - 1; i >= 0; i--)
        {
            if (string.Equals(_lines[i].Key, key, StringComparison.OrdinalIgnoreCase))
            {
                return _lines[i].Value;
            }
        }

        return null;
    }

    public bool Contains(string key) => Get(key) is not null;

    public void Set(string key, string value, string? section = null)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("INI keys cannot be empty.", nameof(key));
        }

        if (key.Contains('=') || key.Contains('\r') || key.Contains('\n'))
        {
            throw new ArgumentException("INI keys cannot contain '=', CR or LF.", nameof(key));
        }

        value ??= string.Empty;
        if (value.Contains('\r') || value.Contains('\n'))
        {
            throw new ArgumentException("INI values cannot contain CR or LF.", nameof(value));
        }

        var updated = false;
        for (var i = 0; i < _lines.Count; i++)
        {
            if (string.Equals(_lines[i].Key, key, StringComparison.OrdinalIgnoreCase))
            {
                _lines[i] = _lines[i].WithValue(value.Trim());
                updated = true;
            }
        }

        if (updated)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(section))
        {
            var header = FindSection(section!);
            if (header >= 0)
            {
                var insertAt = header + 1;
                for (var i = header + 1; i < _lines.Count; i++)
                {
                    if (_lines[i].IsSectionHeader)
                    {
                        break;
                    }

                    if (!string.IsNullOrWhiteSpace(_lines[i].Text))
                    {
                        insertAt = i + 1;
                    }
                }

                _lines.Insert(insertAt, IniLine.NewKey(key, value.Trim()));
                return;
            }

            if (_lines.Count > 0 && !string.IsNullOrWhiteSpace(_lines[^1].Text))
            {
                _lines.Add(IniLine.FromRaw(string.Empty));
            }

            _lines.Add(IniLine.FromRaw($"[{section}]"));
            _lines.Add(IniLine.NewKey(key, value.Trim()));
            return;
        }

        if (_lines.Count > 0 && !string.IsNullOrWhiteSpace(_lines[^1].Text))
        {
            _lines.Add(IniLine.FromRaw(string.Empty));
        }

        _lines.Add(IniLine.NewKey(key, value.Trim()));
    }

    public void SetMany(IEnumerable<KeyValuePair<string, string>> values, string? section = null)
    {
        foreach (var pair in values)
        {
            Set(pair.Key, pair.Value, section);
        }
    }

    public string ToText()
    {
        var builder = new StringBuilder();
        for (var i = 0; i < _lines.Count; i++)
        {
            if (i > 0)
            {
                builder.Append(_newLine);
            }

            builder.Append(_lines[i].Text);
        }

        if (_endsWithNewLine || _lines.Count == 0)
        {
            builder.Append(_newLine);
        }

        return builder.ToString();
    }

    public Encoding GetEncoding() => _hasBom ? new UTF8Encoding(true) : new UTF8Encoding(false);

    private int FindSection(string section)
    {
        var needle = $"[{section.Trim()}]";
        for (var i = 0; i < _lines.Count; i++)
        {
            if (string.Equals(_lines[i].Text.Trim(), needle, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private sealed class IniLine
    {
        private IniLine(string text, string? key, string? value, string? valuePrefix, string? inlineSuffix, bool isSectionHeader)
        {
            Text = text;
            Key = key;
            Value = value;
            ValuePrefix = valuePrefix;
            InlineSuffix = inlineSuffix;
            IsSectionHeader = isSectionHeader;
        }

        public string Text { get; private set; }
        public string? Key { get; }
        public string? Value { get; }
        public string? ValuePrefix { get; }
        public string? InlineSuffix { get; }
        public bool IsSectionHeader { get; }

        public static IniLine FromRaw(string text) => new(text, null, null, null, null, false);

        public static IniLine NewKey(string key, string value) =>
            new($"{key} = {value}", key, value, string.Empty, string.Empty, false);

        public static IniLine Parse(string raw)
        {
            var trimmed = raw.TrimStart();
            if (trimmed.Length == 0 || trimmed.StartsWith(';') || trimmed.StartsWith('#'))
            {
                return FromRaw(raw);
            }

            if (trimmed.StartsWith('[') && trimmed.TrimEnd().EndsWith(']'))
            {
                return new IniLine(raw, null, null, null, null, true);
            }

            var equals = raw.IndexOf('=');
            if (equals < 0)
            {
                return FromRaw(raw);
            }

            var key = raw[..equals].Trim();
            if (key.Length == 0)
            {
                return FromRaw(raw);
            }

            var remainder = raw[(equals + 1)..];
            var leadingLength = remainder.Length - remainder.TrimStart().Length;
            var prefix = remainder[..leadingLength];
            var body = remainder[leadingLength..];

            var suffix = string.Empty;
            var commentIndex = FindInlineComment(body);
            if (commentIndex >= 0)
            {
                suffix = body[commentIndex..];
                body = body[..commentIndex].TrimEnd();
            }

            return new IniLine(raw, key, body.Trim(), prefix, suffix, false);
        }

        public IniLine WithValue(string value)
        {
            var prefix = ValuePrefix ?? string.Empty;
            var suffix = InlineSuffix ?? string.Empty;
            if (suffix.StartsWith(';'))
            {
                suffix = " " + suffix;
            }

            return new IniLine($"{KeyPrefix()}{prefix}{value}{suffix}", Key, value, prefix, suffix, false);

            string KeyPrefix()
            {
                var equals = Text.IndexOf('=');
                return equals >= 0 ? Text[..(equals + 1)] : $"{Key} =";
            }
        }

        private static int FindInlineComment(string body)
        {
            for (var i = 1; i < body.Length; i++)
            {
                if (body[i] == ';' && (body[i - 1] == ' ' || body[i - 1] == '\t'))
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
