using System.ComponentModel;
using System.Diagnostics;

try
{
    if (IsLocalAssignment(args))
    {
        var value = args[1];
        var firstPercent = value.IndexOf('%');
        var isExpandable = firstPercent >= 0 && value.LastIndexOf('%') - firstPercent > 1;
        return SaveUserVariable(args[0], value, isExpandable);
    }

    var fileAssignment = FileAssignment.TryRead(args);
    if (fileAssignment is { } assignment)
    {
        return SaveUserVariable(assignment.Name, assignment.Value);
    }

    if (RegistryAssignment.TryRead(args) is { } registryAssignment)
    {
        return SaveUserVariable(registryAssignment.Name, registryAssignment.Value, registryAssignment.IsExpandable);
    }

    return RunOriginalSetx(args);
}
catch (Exception error) when (error is ArgumentException or UnauthorizedAccessException
    or System.Security.SecurityException or IOException or Win32Exception)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

static int SaveUserVariable(string name, string value, bool isExpandable = false)
{
    if (isExpandable)
    {
        RegistryAssignment.SaveExpandableUserVariable(name, value);
    }
    else
    {
        Environment.SetEnvironmentVariable(name, value, EnvironmentVariableTarget.User);
    }

    Console.WriteLine("SUCCESS: Specified value was saved.");
    return 0;
}

static bool IsLocalAssignment(string[] args)
{
    return args.Length == 2 &&
        !string.IsNullOrWhiteSpace(args[0]) &&
        !args[0].StartsWith('/') &&
        !args[0].StartsWith('-') &&
        !args[0].Contains('=') &&
        !string.IsNullOrEmpty(args[1]) &&
        !SetxArguments.IsOption(args[1]);
}

static int RunOriginalSetx(string[] args)
{
    var original = Path.Combine(Environment.SystemDirectory, "setx.exe");
    if (!File.Exists(original))
    {
        original = Path.ChangeExtension(original, ".bkp");
    }

    var startInfo = new ProcessStartInfo(original) { UseShellExecute = false };
    foreach (var argument in args)
    {
        startInfo.ArgumentList.Add(argument);
    }

    using var process = Process.Start(startInfo)
        ?? throw new IOException($"Could not start {original}.");
    process.WaitForExit();
    return process.ExitCode;
}

internal static class SetxArguments
{
    public const int NativeValueLimit = 1024;
    public const int NativeSourceArgumentLimit = 255;

    public static bool IsOption(string argument)
    {
        return argument.Length == 2 && argument[0] is '/' or '-' &&
            char.ToUpperInvariant(argument[1]) is '?' or 'A' or 'D' or 'F' or 'K' or 'M' or 'P' or 'R' or 'S' or 'U' or 'X';
    }

    public static bool IsSourceVariableName(string argument)
    {
        return !string.IsNullOrWhiteSpace(argument) && !argument.StartsWith('/') && !argument.StartsWith('-') &&
            argument.IndexOfAny(['=', '?', '"']) < 0 && !argument.Any(char.IsControl);
    }
}
