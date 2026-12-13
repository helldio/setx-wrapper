# Windows setx wrapper

Windows' built-in `setx.exe` saves only the first 1,024 characters of a value that exceeds its limit. It prints a warning but still returns success. On this machine, the user PATH was cut in the middle of a WinGet package path, leaving Kanata installed but unavailable by command name.

This wrapper uses the Windows environment API via .NET for plain, nonempty user assignments such as `setx MY_VARIABLE "my value"`. It saves the argument as received, including values longer than 1,024 characters. The value applies to future sessions. The wrapper does not expand variable references in that argument.

All other invocations are forwarded to the Windows executable using absolute paths and individual arguments. The wrapper tries `%SystemRoot%\System32\setx.exe` first, then `setx.bkp` in the same directory. It preserves the native program's output and exit code. This includes help, file and registry modes, and `/s`, `/u`, `/p`, and `/m`. Forwarded invocations retain native behavior, including the truncation limit.

## Build

Run from this directory with the .NET 10 SDK. The published executable requires the .NET 10 runtime and its companion files.

```powershell
dotnet publish .\setx-wrapper\setx.csproj -c Release -o .\setx-wrapper\publish
```

## Install and remove

Use a native PowerShell session running as administrator. Run it as the account whose user PATH should change. Run `./install.ps1` for a menu. Use the arrow keys to move, Space to toggle an action, Enter to apply, and Escape to cancel.

| Option | Effect |
| --- | --- |
| `-AddToPath` | Copies the wrapper to `%ProgramData%\SetxWrapper` and adds the directory to the current user's PATH. Administrators and SYSTEM can write there. Standard users can read and execute. |
| `-RenameOriginal` | Renames the Windows executable to `setx.bkp` and copies its language resources under the matching backup name. If the backup already exists, the script archives the newly restored executable under a unique backup name. |
| `-ScheduleAtStartup` | Registers `SetxWrapper-RenameAtStartup` to run as SYSTEM at boot without a visible console. If selected together with `-AddToPath`, the task skips the rename when a required wrapper file is missing. |
| `-Silent` or `-Quiet` | Skips the menu and applies the explicitly selected actions. |

```powershell
.\install.ps1 -Quiet -AddToPath -RenameOriginal -ScheduleAtStartup
```

Open a new terminal and run `Get-Command setx.exe -All` to check which copy resolves first. Adding the wrapper to the user PATH alone may leave the system copy first.

```powershell
.\install.ps1 -Uninstall
```

`-Uninstall` is a separate parameter set. It removes the scheduled task, restores `setx.bkp` if the Windows executable is absent, removes the wrapper's user PATH entry, and deletes the installed wrapper files. An existing Windows executable, additional backups, and copies of language resources are preserved.

## Validation

The wrapper saved a 1,500-character user value intact. Forwarding was compared with the native executable for `/?`, `/k`, and the `/f` modes using `/x`, `/a`, `/r`, and `/d`. The comparisons covered output, exit status, and saved values where applicable. Remote and machine-scope options were excluded from execution tests. The installer has been exercised with test files and task definitions. Renaming the actual protected Windows binary and running the registered task at boot remain untested.
