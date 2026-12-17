# Working on the setx wrapper

- Write project documentation and user-facing program text in English.
- The project consists of the C# sources and .NET project under `setx-wrapper/` and the `install.ps1` installer. Build with `dotnet publish .\setx-wrapper\setx.csproj -c Release -o .\setx-wrapper\publish`.
- Keep plain and supported long file or Registry assignments in the user scope. Preserve `REG_EXPAND_SZ` and broadcast environment changes when writing expandable values. Forward other invocations to the native executable or its backup using an absolute path and `ProcessStartInfo.ArgumentList`. Preserve argument order and the native exit code. Do not resolve the original through PATH because that can call the wrapper again.
- The wrapper currently implements no parameters absent from Windows `setx.exe`. Adding an extension is allowed only if the wrapper remains 100% compatible with every script that uses Windows `setx.exe`. This is a non-negotiable requirement. New parameters must never reinterpret an existing invocation or change the behavior a script relies on.
- Keep `-Uninstall` in its own PowerShell parameter set. Keep the SYSTEM task independent of files from the user workspace and preserve the ProgramData directory's restricted write permissions.
- For routine validation, use unique temporary user variables, remove them in a finally block, and compare forwarded local options against the native executable. Keep remote and machine-scope options out of those tests. Use disposable files or task definitions to exercise the installer during development.
- Update the README when command routing, installation options, or validation coverage changes.
