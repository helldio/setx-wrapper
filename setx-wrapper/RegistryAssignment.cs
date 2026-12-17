using Microsoft.Win32;
using System.Runtime.InteropServices;

internal static class RegistryAssignment
{
    public static (string Name, string Value, bool IsExpandable)? TryRead(string[] args)
    {
        if (args.Length != 3 || args.Any(argument => argument.Length > SetxArguments.NativeSourceArgumentLimit))
        {
            return null;
        }

        var option = IsRegistryOption(args[0]) ? 0 : 1;
        if (!IsRegistryOption(args[option]))
        {
            return null;
        }

        var name = args[option == 0 ? 2 : 0];
        var path = args[option + 1];
        if (!SetxArguments.IsSourceVariableName(name) || path.Contains(@"\\", StringComparison.Ordinal))
        {
            return null;
        }

        var firstSlash = path.IndexOf('\\');
        var lastSlash = path.LastIndexOf('\\');
        if (firstSlash < 0)
        {
            return null;
        }

        var root = path[..firstSlash].ToUpperInvariant() switch
        {
            "HKEY_CURRENT_USER" or "HKCU" => Registry.CurrentUser,
            "HKEY_LOCAL_MACHINE" or "HKLM" => Registry.LocalMachine,
            _ => null
        };
        if (root is null)
        {
            return null;
        }

        try
        {
            var valueName = path[(lastSlash + 1)..];
            using var subKey = firstSlash == lastSlash ? null : root.OpenSubKey(path[(firstSlash + 1)..lastSlash]);
            var key = firstSlash == lastSlash ? root : subKey;
            var value = key?.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (value is string { Length: > SetxArguments.NativeValueLimit } text && !text.Contains('\0'))
            {
                var kind = key!.GetValueKind(valueName);
                if (kind is RegistryValueKind.String or RegistryValueKind.ExpandString)
                {
                    return (name, text, kind == RegistryValueKind.ExpandString);
                }
            }
            if (value is string[] { Length: > 0 } items && items[0].Length > SetxArguments.NativeValueLimit)
            {
                return (name, items[0], false);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or System.Security.SecurityException)
        {
            // Let the native executable report Registry errors.
        }
        return null;
    }

    private static bool IsRegistryOption(string argument)
    {
        return argument.ToUpperInvariant() is "/K" or "-K";
    }

    public static void SaveExpandableUserVariable(string name, string value)
    {
        using (var key = Registry.CurrentUser.CreateSubKey("Environment"))
        {
            key.SetValue(name, value, RegistryValueKind.ExpandString);
        }

        // The environment API always writes REG_SZ. Broadcast after writing REG_EXPAND_SZ.
        const uint wmSettingChange = 0x001A;
        const uint abortIfHung = 0x0002;
        SendMessageTimeout(new IntPtr(0xFFFF), wmSettingChange, 0, "Environment", abortIfHung, 1000, out _);
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, nuint wParam,
        string lParam, uint flags, uint timeout, out nuint result);
}
