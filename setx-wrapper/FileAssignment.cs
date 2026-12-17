using System.Globalization;
using System.Text;

internal static class FileAssignment
{
    public static (string Name, string Value)? TryRead(string[] args)
    {
        if (args.Length is < 5 or > 8 || args.Any(arg => arg.Length > SetxArguments.NativeSourceArgumentLimit))
        {
            return null;
        }

        string? name = null;
        string? file = null;
        string? coordinates = null;
        string? delimiters = null;
        string? marker = null;
        var relative = false;
        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];
            switch (argument.ToUpperInvariant())
            {
                case "/F" or "-F" when file is null && index + 1 < args.Length:
                    file = args[++index];
                    break;
                case "/A" or "-A" when coordinates is null && index + 1 < args.Length:
                    coordinates = args[++index];
                    break;
                case "/R" or "-R" when coordinates is null && index + 1 < args.Length:
                    coordinates = args[++index];
                    relative = true;
                    break;
                case "/D" or "-D" when delimiters is null && index + 1 < args.Length:
                    delimiters = args[++index];
                    break;
                default:
                    if (name is null && SetxArguments.IsSourceVariableName(argument))
                    {
                        name = argument;
                    }
                    else if (name is not null && marker is null && !SetxArguments.IsOption(argument))
                    {
                        marker = argument;
                    }
                    else
                    {
                        return null;
                    }
                    break;
            }
        }

        if (name is null || string.IsNullOrEmpty(file) || SetxArguments.IsOption(file) ||
            file.IndexOfAny(['?', '"']) >= 0 || coordinates is null ||
            delimiters is { Length: > 15 } ||
            (delimiters is not null && (SetxArguments.IsOption(delimiters) ||
                delimiters.Any(character => character is '\0' or > '\u007F'))) ||
            relative != (marker is not null) ||
            (marker is not null && (marker.Length == 0 ||
                marker.Any(character => character is '\0' or '\u001A' or > '\u00FF'))) ||
            !TryParseCoordinates(coordinates, relative, out var row, out var column))
        {
            return null;
        }

        try
        {
            using var reader = new StreamReader(file, Encoding.Latin1, detectEncodingFromByteOrderMarks: false);
            var separators = delimiters ?? "";
            if (marker is not null)
            {
                var origin = FindMarker(reader, marker, separators);
                if (origin is null ||
                    (long)origin.Value.Row + row is < 0 or > int.MaxValue ||
                    (long)origin.Value.Column + column is < 0 or > int.MaxValue)
                {
                    return null;
                }
                row += origin.Value.Row;
                column += origin.Value.Column;

                // Negative offsets may refer to fields before the marker.
                reader.DiscardBufferedData();
                reader.BaseStream.Position = 0;
            }

            var value = ReadLongField(reader, row, column, separators);
            return value is null ? null : (name, value);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or System.Security.SecurityException or NotSupportedException)
        {
            // Let the original report file and argument errors.
            return null;
        }
    }

    private static bool TryParseCoordinates(string coordinates, bool relative, out int row, out int column)
    {
        row = column = 0;
        var text = coordinates.AsSpan().Trim(' ');
        var comma = text.IndexOf(',');
        return comma >= 0 &&
            TryParseCoordinate(text[..comma], relative, out row) &&
            TryParseCoordinate(text[(comma + 1)..], relative, out column);
    }

    private static bool TryParseCoordinate(ReadOnlySpan<char> text, bool relative, out int value)
    {
        var signed = relative && !text.IsEmpty && text[0] is '+' or '-';
        var style = signed ? NumberStyles.AllowLeadingSign : NumberStyles.None;
        return int.TryParse(text, style, CultureInfo.InvariantCulture, out value) &&
            (!signed || value != 0);
    }

    private static bool IsSeparator(int character, string delimiters)
    {
        return character is ' ' or '\t' or '\r' || delimiters.Contains((char)character);
    }

    private static (int Row, int Column)? FindMarker(TextReader reader, string marker, string delimiters)
    {
        var row = 0;
        var column = 0;
        var fieldLength = 0;
        var matches = true;
        for (var character = reader.Read(); ; character = reader.Read())
        {
            if (character is 0 or 26)
            {
                return null;
            }

            if (character is -1 or '\n' || IsSeparator(character, delimiters))
            {
                if (matches && fieldLength == marker.Length)
                {
                    return (row, column);
                }
                if (character == -1)
                {
                    return null;
                }
                if (character == '\n')
                {
                    row++;
                    column = 0;
                }
                else if (fieldLength > 0)
                {
                    column++;
                }

                matches = true;
                fieldLength = 0;
                continue;
            }

            if (matches)
            {
                matches = fieldLength < marker.Length &&
                    char.ToUpperInvariant((char)character) == char.ToUpperInvariant(marker[fieldLength]);
            }
            // The exact length no longer matters once the field exceeds the marker.
            if (fieldLength <= marker.Length)
            {
                fieldLength++;
            }
        }
    }

    private static string? ReadLongField(TextReader reader, int row, int column, string delimiters)
    {
        // The native file reader maps each input byte to a character. LF advances the
        // row and CR separates fields, including when it appears without LF.
        for (var currentRow = 0; currentRow < row;)
        {
            var character = reader.Read();
            if (character is -1 or 0 or 26)
            {
                return null;
            }
            if (character == '\n')
            {
                currentRow++;
            }
        }

        var value = new StringBuilder();
        var currentColumn = 0;
        var inField = false;
        for (var character = reader.Read(); character != -1 && character != '\n'; character = reader.Read())
        {
            if (character is 0 or 26)
            {
                return null;
            }

            if (IsSeparator(character, delimiters))
            {
                if (inField)
                {
                    if (currentColumn == column)
                    {
                        break;
                    }
                    currentColumn++;
                    inField = false;
                }
                continue;
            }

            inField = true;
            if (currentColumn == column)
            {
                value.Append((char)character);
            }
        }
        return value.Length > SetxArguments.NativeValueLimit ? value.ToString() : null;
    }
}
