if (args is ["/?"] or ["--help"])
{
    Console.WriteLine("Usage: setx NAME VALUE [/M]");
    return 0;
}

if (args.Length is < 2 or > 3 ||
    (args.Length == 3 && !args[2].Equals("/M", StringComparison.OrdinalIgnoreCase)) ||
    string.IsNullOrWhiteSpace(args[0]) || args[0].StartsWith('/') ||
    args[0].StartsWith('-') || args[0].Contains('=') ||
    string.IsNullOrEmpty(args[1]))
{
    Console.Error.WriteLine("Usage: setx NAME VALUE [/M]. Only local assignment with a nonempty value is supported.");
    return 2;
}

var target = args.Length == 3 ? EnvironmentVariableTarget.Machine : EnvironmentVariableTarget.User;

try
{
    Environment.SetEnvironmentVariable(args[0], args[1], target);
    Console.WriteLine("SUCCESS: Specified value was saved.");
    return 0;
}
catch (Exception error) when (error is ArgumentException or UnauthorizedAccessException
    or System.Security.SecurityException or IOException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
