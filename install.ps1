<#
.SYNOPSIS
Installs the setx wrapper and optionally renames the Windows copy.
.EXAMPLE
.\install.ps1
.EXAMPLE
.\install.ps1 -Quiet -RenameOriginal -AddToPath -ScheduleAtStartup
.EXAMPLE
.\install.ps1 -Uninstall
.NOTES
Build the wrapper with: dotnet publish .\setx-wrapper\setx.csproj -c Release -o .\setx-wrapper\publish
The wrapper is installed in ProgramData. All installation actions require elevation.
The PATH entry applies to the account running the installer.
#>
#Requires -Version 5.1
[CmdletBinding(DefaultParameterSetName = 'Install')]
param(
    [Parameter(ParameterSetName = 'Install')]
    [switch]$RenameOriginal,
    [Parameter(ParameterSetName = 'Install')]
    [switch]$AddToPath,
    [Parameter(ParameterSetName = 'Install')]
    [switch]$ScheduleAtStartup,
    [Parameter(ParameterSetName = 'Install')]
    [Alias('Quiet')]
    [switch]$Silent,
    [Parameter(Mandatory, ParameterSetName = 'Uninstall')]
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'
$taskName = 'SetxWrapper-RenameAtStartup'
$publishDir = Join-Path $PSScriptRoot 'setx-wrapper\publish'
$wrapperDir = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'SetxWrapper'
$requiredFiles = @('setx.exe', 'setx.dll', 'setx.deps.json', 'setx.runtimeconfig.json')
$payloadFiles = $requiredFiles + 'setx.pdb'

function Get-WrapperDirectorySecurity {
    $security = [Security.AccessControl.DirectorySecurity]::new()
    $security.SetAccessRuleProtection($true, $false)
    $administrators = [Security.Principal.SecurityIdentifier]::new('S-1-5-32-544')
    $system = [Security.Principal.SecurityIdentifier]::new('S-1-5-18')
    $users = [Security.Principal.SecurityIdentifier]::new('S-1-5-32-545')
    $security.SetOwner($administrators)
    foreach ($identity in @($administrators, $system, $users)) {
        $rights = if ($identity -eq $users) { 'ReadAndExecute' } else { 'FullControl' }
        $security.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new(
            $identity, $rights, 'ContainerInherit, ObjectInherit', 'None', 'Allow'))
    }
    return $security
}

function Assert-WrapperDirectory {
    param([Security.AccessControl.DirectorySecurity]$Expected)

    $directory = Get-Item -LiteralPath $wrapperDir -Force
    if (-not $directory.PSIsContainer -or ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Expected a real installation directory at $wrapperDir."
    }
    $actual = Get-Acl -LiteralPath $wrapperDir
    $sidType = [Security.Principal.SecurityIdentifier]
    $actualRules = @($actual.GetAccessRules($true, $true, $sidType) | ForEach-Object {
        "$($_.IdentityReference)|$($_.FileSystemRights)|$($_.InheritanceFlags)|$($_.PropagationFlags)|$($_.AccessControlType)"
    } | Sort-Object)
    $expectedRules = @($Expected.GetAccessRules($true, $true, $sidType) | ForEach-Object {
        "$($_.IdentityReference)|$($_.FileSystemRights)|$($_.InheritanceFlags)|$($_.PropagationFlags)|$($_.AccessControlType)"
    } | Sort-Object)
    if (-not $actual.AreAccessRulesProtected -or $actual.GetOwner($sidType) -ne $Expected.GetOwner($sidType) -or
        ($actualRules -join ';') -ne ($expectedRules -join ';')) {
        throw "Unexpected owner or permissions on $wrapperDir. Inspect the directory before proceeding."
    }
}

function Install-WrapperFiles {
    foreach ($name in $requiredFiles) {
        if (-not (Test-Path -LiteralPath (Join-Path $publishDir $name) -PathType Leaf)) {
            throw "Build the wrapper into $publishDir before installing it. Missing: $name"
        }
    }

    $security = Get-WrapperDirectorySecurity
    $directory = [IO.DirectoryInfo]::new($wrapperDir)
    if (-not (Test-Path -LiteralPath $wrapperDir)) {
        if ($PSVersionTable.PSEdition -eq 'Desktop') {
            $directory.Create($security)
        } else {
            [IO.FileSystemAclExtensions]::Create($directory, $security)
        }
    }
    Assert-WrapperDirectory -Expected $security

    foreach ($name in $payloadFiles) {
        $source = Join-Path $publishDir $name
        if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { continue }
        $destination = Join-Path $wrapperDir $name
        $staged = Join-Path $wrapperDir ([Guid]::NewGuid().ToString('N') + '.tmp')
        try {
            [IO.File]::Copy($source, $staged)
            Move-Item -LiteralPath $staged -Destination $destination -Force
        } finally {
            if (Test-Path -LiteralPath $staged) { Remove-Item -LiteralPath $staged }
        }
    }
}

function Assert-NativeAdministrator {
    $principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) -or
        ([Environment]::Is64BitOperatingSystem -and -not [Environment]::Is64BitProcess)) {
        throw 'Run this script from a native PowerShell session as Administrator.'
    }
}

function Rename-OriginalSetx {
    param([switch]$Restore)

    $executable = Join-Path $env:SystemRoot 'System32\setx.exe'
    $primaryBackup = [IO.Path]::ChangeExtension($executable, '.bkp')
    if ($Restore) {
        if (Test-Path -LiteralPath $executable) { return }
        $source = $primaryBackup
        $destination = $executable
    } else {
        $source = $executable
        $destination = $primaryBackup
        if (Test-Path -LiteralPath $destination) {
            $destination = Join-Path (Split-Path $source) "setx.$([Guid]::NewGuid().ToString('N')).bkp"
        }
    }

    if (-not $Restore -and ((Test-Path -LiteralPath $source -PathType Leaf) -or
            (Test-Path -LiteralPath $primaryBackup -PathType Leaf))) {
        # MUI lookup uses the executable's current filename, including its extension.
        foreach ($locale in Get-ChildItem -LiteralPath (Split-Path $executable) -Directory) {
            if ($locale.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
            $mui = Join-Path $locale.FullName 'setx.exe.mui'
            $backupMui = Join-Path $locale.FullName 'setx.bkp.mui'
            if ([IO.File]::Exists($mui) -and -not [IO.File]::Exists($backupMui)) {
                [IO.File]::Copy($mui, $backupMui)
            }
        }
    }
    if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
        if ($Restore) { throw "Cannot restore setx.exe because the backup is missing: $source" }
        return
    }
    $destinationName = Split-Path $destination -Leaf

    try {
        Rename-Item -LiteralPath $source -NewName $destinationName -ErrorAction Stop
        return
    } catch [UnauthorizedAccessException] {
        # Windows grants TrustedInstaller ownership of this system file.
    }

    if (-not ('SetxInstaller.RestorePrivilege' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
namespace SetxInstaller {
    public static class RestorePrivilege {
        [StructLayout(LayoutKind.Sequential)]
        private struct TokenPrivileges {
            public uint Count;
            public uint LuidLow;
            public int LuidHigh;
            public uint Attributes;
        }
        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool LookupPrivilegeValue(string system, string name, out long luid);
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll,
            ref TokenPrivileges state, int size, IntPtr previous, IntPtr returnLength);

        public static void Set(bool enabled) {
            IntPtr token;
            if (!OpenProcessToken(GetCurrentProcess(), 0x28, out token))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            try {
                long luid;
                if (!LookupPrivilegeValue(null, "SeRestorePrivilege", out luid))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                var state = new TokenPrivileges {
                    Count = 1, LuidLow = unchecked((uint)luid), LuidHigh = (int)(luid >> 32),
                    Attributes = enabled ? 2u : 0u
                };
                bool success = AdjustTokenPrivileges(token, false, ref state, 0, IntPtr.Zero, IntPtr.Zero);
                int error = Marshal.GetLastWin32Error();
                if (!success || error != 0) throw new Win32Exception(error);
            } finally {
                CloseHandle(token);
            }
        }
    }
}
'@
    }

    $sections = [Security.AccessControl.AccessControlSections]'Access, Owner, Group'
    $originalSddl = (Get-Acl -LiteralPath $source).GetSecurityDescriptorSddlForm($sections)
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent().User
    $temporaryAcl = Get-Acl -LiteralPath $source
    $temporaryAcl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($identity, 'Delete', 'Allow'))

    [SetxInstaller.RestorePrivilege]::Set($true)
    $permissionsChanged = $false
    $renamed = $false
    try {
        Set-Acl -LiteralPath $source -AclObject $temporaryAcl
        $permissionsChanged = $true
        Rename-Item -LiteralPath $source -NewName $destinationName
        $renamed = $true
    } finally {
        try {
            if ($permissionsChanged) {
                $file = if ($renamed) { $destination } else { $source }
                $restoredAcl = Get-Acl -LiteralPath $file
                $restoredAcl.SetSecurityDescriptorSddlForm($originalSddl, $sections)
                Set-Acl -LiteralPath $file -AclObject $restoredAcl
            }
        } finally {
            [SetxInstaller.RestorePrivilege]::Set($false)
        }
    }
}

function Select-InstallActions {
    param([string[]]$Labels, [bool[]]$Checked)

    if ([Console]::IsInputRedirected -or [Console]::IsOutputRedirected) {
        throw 'Use -Silent with explicit actions when running without an interactive console.'
    }
    $cursor = 0
    for ($i = 0; $i -le $Labels.Count; $i++) { [Console]::WriteLine() }
    $top = [Console]::CursorTop - $Labels.Count - 1

    try {
        while ($true) {
            [Console]::SetCursorPosition(0, $top)
            [Console]::WriteLine('Up/Down: move   Space: toggle   Enter: apply   Esc: cancel')
            for ($i = 0; $i -lt $Labels.Count; $i++) {
                $pointer = if ($i -eq $cursor) { '>' } else { ' ' }
                $mark = if ($Checked[$i]) { 'X' } else { ' ' }
                [Console]::WriteLine("$pointer [$mark] $($Labels[$i])")
            }

            switch ([Console]::ReadKey($true).Key) {
                'UpArrow' { $cursor = ($cursor + $Labels.Count - 1) % $Labels.Count }
                'DownArrow' { $cursor = ($cursor + 1) % $Labels.Count }
                'Spacebar' { $Checked[$cursor] = -not $Checked[$cursor] }
                'Enter' { return $Checked }
                'Escape' { return }
            }
        }
    } finally {
        [Console]::SetCursorPosition(0, ($top + $Labels.Count + 1))
    }
}

if ($PSCmdlet.ParameterSetName -eq 'Uninstall') {
    if (-not $Uninstall) { throw 'Specify -Uninstall without a false value.' }
    Assert-NativeAdministrator
    $task = Get-ScheduledTask -TaskPath '\' | Where-Object TaskName -eq $taskName
    if ($task) {
        Disable-ScheduledTask -InputObject $task | Out-Null
        Stop-ScheduledTask -InputObject $task
        Unregister-ScheduledTask -InputObject $task -Confirm:$false
    }

    Rename-OriginalSetx -Restore

    $userPath = [Environment]::GetEnvironmentVariable('Path', 'User')
    $remaining = ($userPath -split ';' | Where-Object {
        $_.Trim().TrimEnd('\') -notin @($wrapperDir, $publishDir)
    }) -join ';'
    if ($userPath -and $remaining -cne $userPath) {
        [Environment]::SetEnvironmentVariable('Path', $remaining, 'User')
    }
    if (Test-Path -LiteralPath $wrapperDir) {
        Assert-WrapperDirectory -Expected (Get-WrapperDirectorySecurity)
        foreach ($name in $payloadFiles) {
            $file = Join-Path $wrapperDir $name
            if (Test-Path -LiteralPath $file -PathType Leaf) { Remove-Item -LiteralPath $file }
        }
        if (-not (Get-ChildItem -LiteralPath $wrapperDir -Force | Select-Object -First 1)) {
            [IO.Directory]::Delete($wrapperDir, $false)
        }
    }
    return
}

if (-not $Silent) {
    $selection = @(Select-InstallActions -Labels @(
        'Rename the Windows setx.exe to setx.bkp'
        'Install the wrapper in ProgramData and add it to the user PATH'
        'Schedule the rename at Windows startup'
    ) -Checked @($RenameOriginal.IsPresent, $AddToPath.IsPresent, $ScheduleAtStartup.IsPresent))
    if ($selection.Count -eq 0) { return }
    $RenameOriginal, $AddToPath, $ScheduleAtStartup = $selection
}

if (-not ($RenameOriginal -or $AddToPath -or $ScheduleAtStartup)) {
    if ($Silent) { throw 'Specify at least one action with -Silent or -Quiet.' }
    return
}

Assert-NativeAdministrator

if ($AddToPath) {
    Install-WrapperFiles
    $userPath = [Environment]::GetEnvironmentVariable('Path', 'User')
    $otherPaths = @($userPath -split ';' | Where-Object {
        $_ -and $_.Trim().TrimEnd('\') -notin @($wrapperDir, $publishDir)
    })
    $newPath = (@($wrapperDir) + $otherPaths) -join ';'
    if ($newPath -cne $userPath) {
        [Environment]::SetEnvironmentVariable('Path', $newPath, 'User')
    }
    Write-Verbose "Wrapper folder in user PATH: $wrapperDir"
}

if ($RenameOriginal) {
    Rename-OriginalSetx
    Write-Verbose 'The Windows setx.exe is absent from System32.'
}

if ($ScheduleAtStartup) {
    # Embed the action so SYSTEM never loads a script from the user's workspace.
    $body = (Get-Command Rename-OriginalSetx -CommandType Function).Definition
    $guard = ''
    if ($AddToPath) {
        $names = ($requiredFiles | ForEach-Object { "'$_'" }) -join ', '
        $guard = @"
`$dir = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'SetxWrapper'
foreach (`$name in @($names)) {
    if (-not (Test-Path -LiteralPath (Join-Path `$dir `$name) -PathType Leaf)) { exit 0 }
}
"@
    }
    $script = "`$ErrorActionPreference = 'Stop'`n$guard`n& {`n$body`n}"
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($script))
    $powershell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $action = New-ScheduledTaskAction -Execute $powershell -Argument "-NoLogo -NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand $encoded"
    $trigger = New-ScheduledTaskTrigger -AtStartup
    $taskPrincipal = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
    $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
    Register-ScheduledTask -TaskName $taskName -TaskPath '\' -Action $action -Trigger $trigger -Principal $taskPrincipal -Settings $settings -Force | Out-Null
    Write-Verbose 'Registered SetxWrapper-RenameAtStartup.'
}
