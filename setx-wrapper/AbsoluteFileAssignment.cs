using System.Globalization;
using System.Text;

internal static class AbsoluteFileAssignment
{
    private const int NativeValueLimit = 1024;
    private const int NativeFileArgumentLimit = 255;

    public static (string Name, string Value)? TryRead(string[] args)
    {
        if (args.Length is not (5 or 7) || args.Any(arg => arg.Length > NativeFileArgumentLimit))
        {
            return null;
        }

        string? name = null;
        string? file = null;
        string? coordinates = null;
        string? delimiters = null;
        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];
            switch (argument.ToUpperInvariant())
            {
                case "/F" when file is null && index + 1 < args.Length:
                    file = args[++index];
                    break;
                case "/A" when coordinates is null && index + 1 < args.Length:
                    coordinates = args[++index];
                    break;
                case "/D" when delimiters is null && index + 1 < args.Length:
                    delimiters = args[++index];
                    break;
                default:
                    if (name is not null || string.IsNullOrWhiteSpace(argument) ||
                        argument.StartsWith('/') || argument.StartsWith('-') ||
                        argument.IndexOfAny(['=', '?', '"']) >= 0 || argument.Any(char.IsControl))
                    {
                        return null;
                    }
                    name = argument;
                    break;
            }
        }

        if (name is null || string.IsNullOrEmpty(file) || LooksLikeSwitch(file) ||
            file.IndexOfAny(['?', '"']) >= 0 || coordinates is null ||
            delimiters is { Length: > 15 } ||
            (delimiters is not null && (LooksLikeSwitch(delimiters) ||
                delimiters.Any(character => character is < ' ' or > '~'))) ||
            !TryParseCoordinates(coordinates, out var row, out var column))
        {
            return null;
        }

        try
        {
            using var reader = new StreamReader(file, Encoding.Latin1, detectEncodingFromByteOrderMarks: false);
            var value = ReadLongField(reader, row, column, delimiters ?? "");
            return value is null ? null : (name, value);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or System.Security.SecurityException or NotSupportedException)
        {
            // Let the original report file and argument errors.
            return null;
        }
    }

    private static bool LooksLikeSwitch(string argument)
    {
        return argument.Length == 2 && argument[0] is '/' or '-' &&
            (char.IsAsciiLetter(argument[1]) || argument[1] == '?');
    }

    private static bool TryParseCoordinates(string coordinates, out int row, out int column)
    {
        row = column = 0;
        var text = coordinates.AsSpan().Trim(' ');
        var comma = text.IndexOf(',');
        return comma >= 0 &&
            int.TryParse(text[..comma], NumberStyles.None, CultureInfo.InvariantCulture, out row) &&
            int.TryParse(text[(comma + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out column);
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

            if (character is ' ' or '\t' or '\r' || delimiters.Contains((char)character))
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
        return value.Length > NativeValueLimit ? value.ToString() : null;
    }
}
