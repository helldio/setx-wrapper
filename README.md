# Windows setx wrapper

**Experimental.** The installer can rename a protected Windows executable and register a startup task that runs as SYSTEM. Try the install and uninstall in Windows Sandbox before using those options on a machine you rely on.

Windows' built-in `setx.exe` saves only the first 1,024 characters of a value that exceeds its limit. It prints a warning but still returns success. On this machine, the user PATH was cut in the middle of a WinGet package path, leaving Kanata installed but unavailable by command name.

This wrapper saves plain, nonempty user assignments such as `setx MY_VARIABLE "my value"` through Windows APIs. It stores the argument as received, including values longer than 1,024 characters. Direct assignments containing references like `%TEMP%` are stored as expandable Registry strings, as in native `setx`. Windows can expand those references when loading a future environment.

For local user assignments from a file or the Registry, the wrapper also saves the full value when it exceeds 1,024 characters:

- `setx NAME /f file /a 0,0` selects a zero-based row and field. `setx NAME /f file /r 0,1 MARKER` selects a field relative to the first whole-field marker match, ignoring case. Both use the native byte-to-character mapping and support up to 15 additional ASCII delimiters via `/d`.
- `setx NAME /k HKCU\Software\Example\Value` reads from `HKCU` or `HKLM`. The wrapper preserves expandable strings and takes the first entry of a multi-string value.

These paths report success without echoing the long value. File and Registry values of 1,024 characters or fewer, file inspection with `/x`, machine-scope assignments with `/m`, and remote options `/s`, `/u`, and `/p` go to the original executable. The wrapper tries `%SystemRoot%\System32\setx.exe` first, then `setx.bkp` in the same directory. Forwarded invocations retain native output, exit status, and truncation behavior.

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
| `-ScheduleAtStartup` | Registers `SetxWrapper-RenameAtStartup` to run as SYSTEM at boot, including on battery power, without a visible console. If selected together with `-AddToPath`, the task skips the rename when a required wrapper file is missing. |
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

Windows Sandbox validation covered installation, renaming the protected executable, resolving the wrapper through the user PATH, saving long values in all supported local modes, and forwarding help and short file values to the renamed backup. For the reboot test, a copy of the native executable was put back in place to simulate a Windows repair. The task left it in place when a required wrapper file was missing. Once the wrapper files were restored, the startup task renamed the copy at boot and preserved the original backup. The task passed on AC power and on battery power, with the Sandbox reporting a discharging battery before and after the battery-powered reboot. Uninstall restored the original executable and removed the task, user PATH entry, and installed wrapper files.

Compatibility with existing `setx` scripts is a project requirement. Tests compared native output, exit status, and saved values for forwarded cases. They also verified that long local `/f /a`, `/f /r`, and `/k` values survive intact, including relative offsets, custom file delimiters, expandable Registry values, and the first entry of multi-string values. The Registry comparison used temporary keys under `HKCU`. Remote and machine-scope switches (`/s`, `/u`, `/p`, and `/m`) are forwarded and have not been exercised.

## License

[MIT](LICENSE)
