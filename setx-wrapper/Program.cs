using System.ComponentModel;
using System.Diagnostics;

try
{
    if (IsLocalAssignment(args))
    {
        return SaveUserVariable(args[0], args[1]);
    }

    var fileAssignment = AbsoluteFileAssignment.TryRead(args);
    if (fileAssignment is { } assignment)
    {
        return SaveUserVariable(assignment.Name, assignment.Value);
    }

    return RunOriginalSetx(args);
}
catch (Exception error) when (error is ArgumentException or UnauthorizedAccessException
    or System.Security.SecurityException or IOException or Win32Exception)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

static int SaveUserVariable(string name, string value)
{
    Environment.SetEnvironmentVariable(name, value, EnvironmentVariableTarget.User);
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
        !IsSetxOption(args[1]);
}

static bool IsSetxOption(string argument)
{
    return argument.ToUpperInvariant() is
        "/?" or "/A" or "/D" or "/F" or "/K" or "/M" or "/P" or "/R" or "/S" or "/U" or "/X";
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
