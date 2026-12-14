[CmdletBinding()]
param(
    [string] $OutputDirectory,
    [string] $VersionStateDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Resolve-BuildPath([string] $Path, [int] $Depth = 0) {
    if ($Depth -gt 16) { throw "Too many redirected directories in '$Path'." }
    $absolute = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
    $root = [IO.Path]::GetPathRoot($absolute)
    if ($root -notmatch '^[a-zA-Z]:\\$') { throw "Choose a local Windows drive for '$Path'." }

    $current = $root
    $parts = @($absolute.Substring($root.Length).Split('\') | Where-Object { $_ })
    for ($index = 0; $index -lt $parts.Count; $index++) {
        $candidate = Join-Path $current $parts[$index]
        if (Test-Path -LiteralPath $candidate) {
            $item = Get-Item -LiteralPath $candidate -Force
            if (!$item.PSIsContainer) { throw "'$candidate' is not a directory." }
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
                $targets = @($item.Target | Where-Object { $_ })
                if ($targets.Count -ne 1) { throw "Could not resolve the build location '$candidate'." }
                $target = $targets[0]
                if (!$target.StartsWith('\\')) {
                    $target = [IO.Path]::GetFullPath([IO.Path]::Combine($current, $target))
                }
                for ($next = $index + 1; $next -lt $parts.Count; $next++) {
                    $target = Join-Path $target $parts[$next]
                }
                return Resolve-BuildPath $target ($Depth + 1)
            }
        }
        $current = $candidate
    }
    return $current
}

function Assert-OutsideOneDrive([string] $Path) {
    if ($Path -match '\\OneDrive(?: - [^\\]+)?(?:\\|$)') {
        throw "Choose a location outside OneDrive for '$Path'."
    }
}

$sourceRoot = Resolve-BuildPath $PSScriptRoot
Assert-OutsideOneDrive $PSScriptRoot
Assert-OutsideOneDrive $sourceRoot
if (!$OutputDirectory) {
    $scratchRoot = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'RamReclaim\build'
    $run = 'build-{0}-{1}' -f (Get-Date -Format 'yyyyMMdd-HHmmss'), [guid]::NewGuid().ToString('N').Substring(0, 8)
    $OutputDirectory = Join-Path $scratchRoot $run
}
Assert-OutsideOneDrive $OutputDirectory
$output = Resolve-BuildPath $OutputDirectory
Assert-OutsideOneDrive $output

$volume = [IO.DriveInfo]::new([IO.Path]::GetPathRoot($output))
if ($volume.DriveType -ne 'Fixed' -or !$volume.IsReady) {
    throw "Build output requires a ready local fixed drive. Resolved location is '$output'."
}
if ($volume.AvailableFreeSpace -lt 64MB) {
    throw "The build needs at least 64 MiB free on '$($volume.Name)'."
}

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The 64-bit .NET Framework C# compiler was not found.'
}
$sourceNames = @(
    'RamReclaim.cs', 'WorkloadPanel.cs', 'BackgroundPanel.cs', 'StandardWorkloadProcess.cs',
    'RegisteredDesktopApps.cs', 'ServicesPanel.cs', 'HyperVManagementPanel.cs',
    'TabInventoryExport.cs', 'TabExport.cs', 'ServiceAdvice.cs', 'ProcessAdvice.cs',
    'InventoryWebSearch.cs', 'RunningServiceAdvice.cs', 'OtherServiceAdvice.cs',
    'InstalledProcessAdvice.cs', 'ResizablePane.cs', 'HelpTips.cs', 'KeepColumnSort.cs',
    'AdviceKnowledge.cs', 'AdviceResearchPrompt.cs', 'InventoryPalettes.cs', 'InventoryVisuals.cs', 'InventoryColumns.cs', 'WindowsInterfaceRecovery.cs'
)
$workerNames = @(
    'Workloads.ps1', 'WorkloadWorker.ps1', 'WorkloadStarts.ps1', 'WslWorkloads.ps1', 'HyperVWorkloads.ps1'
)
$sourceFiles = @($sourceNames | ForEach-Object { Join-Path $sourceRoot $_ })
$workerFiles = @($workerNames | ForEach-Object { Join-Path $sourceRoot $_ })
$manifest = Join-Path $sourceRoot 'RamReclaim.manifest'
$icon = Join-Path $sourceRoot 'RamReclaimIcon.ico'
$inputs = @($sourceFiles + $workerFiles + $manifest + $icon)
foreach ($file in $inputs) {
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing build input '$file'." }
}

# Keep the counter outside the checkout and any individual output directory, including WSL staging.
if (!$VersionStateDirectory) {
    $VersionStateDirectory = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'RamReclaim'
}
Assert-OutsideOneDrive $VersionStateDirectory
$versionDirectory = Resolve-BuildPath $VersionStateDirectory
Assert-OutsideOneDrive $versionDirectory
$null = [IO.Directory]::CreateDirectory($versionDirectory)
$versionState = Join-Path $versionDirectory 'build-version.txt'
$lockPath = Join-Path $versionDirectory 'build-version.lock'
$wait = [Diagnostics.Stopwatch]::StartNew()
while ($true) {
    try {
        $versionLock = [IO.File]::Open($lockPath, 'OpenOrCreate', 'ReadWrite', 'None')
        break
    } catch [IO.IOException] {
        if (($_.Exception.HResult -band 0xffff) -notin 32, 33 -or $wait.Elapsed.TotalSeconds -ge 60) { throw }
        Start-Sleep -Milliseconds 250
    }
}

$scratch = $null
$nextState = $null
try {
    [xml] $buildManifest = Get-Content -LiteralPath $manifest -Raw
    $identity = $buildManifest.assembly.assemblyIdentity
    $version = [version] $identity.version
    if (Test-Path -LiteralPath $versionState) {
        $last = [version] ([IO.File]::ReadAllText($versionState).Trim())
        if ($last -ge $version) {
            if ($last.Build -ge 65534) { throw 'The patch counter reached its limit. Raise the base version in RamReclaim.manifest.' }
            $version = [version]::new($last.Major, $last.Minor, ($last.Build + 1), 0)
        }
    }

    $null = [IO.Directory]::CreateDirectory($output)
    $scratch = Join-Path $output ('compile-' + [guid]::NewGuid().ToString('N'))
    $null = [IO.Directory]::CreateDirectory($scratch)
    $stagedExecutable = Join-Path $scratch 'RAM Reclaim.exe'
    $stagedManifest = Join-Path $scratch 'RamReclaim.manifest'
    $versionSource = Join-Path $scratch 'BuildVersion.cs'
    $identity.version = $version.ToString()
    $buildManifest.Save($stagedManifest)
    @"
[assembly: System.Reflection.AssemblyVersion("$version")]
[assembly: System.Reflection.AssemblyFileVersion("$version")]
[assembly: System.Reflection.AssemblyInformationalVersion("$($version.ToString(3))")]
"@ | Set-Content -LiteralPath $versionSource -Encoding ASCII

    $references = @(
        'Microsoft.CSharp.dll', 'System.Windows.Forms.dll', 'System.Drawing.dll',
        'System.Web.Extensions.dll', 'System.Management.dll', 'System.IO.Compression.dll'
    )
    $options = @('/nologo', '/target:winexe', '/platform:x64', '/codepage:65001', '/optimize+', '/warnaserror+',
        "/out:$stagedExecutable", "/win32manifest:$stagedManifest", "/win32icon:$icon", "/resource:$icon,RamReclaim.WindowIcon.ico")
    $options += @($references | ForEach-Object { "/reference:$_" })
    $info = [ordered]@{
        project = 'ram-reclaim'
        version = $version.ToString()
        startedUtc = [DateTime]::UtcNow.ToString('o')
        rebuildCommand = '.\Build.ps1 [-OutputDirectory <path>]'
        compiler = [ordered]@{ path = $compiler; sha256 = (Get-FileHash -LiteralPath $compiler).Hash }
        frameworkReferences = $references
        inputs = @(Get-FileHash -LiteralPath $inputs | ForEach-Object {
            [ordered]@{ file = [IO.Path]::GetFileName($_.Path); sha256 = $_.Hash }
        })
    }

    $previousTemp = $env:TEMP
    $previousTmp = $env:TMP
    try {
        $env:TEMP = $scratch
        $env:TMP = $scratch
        & $compiler @options @sourceFiles $versionSource | Write-Host
        if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $stagedExecutable -PathType Leaf)) {
            throw 'RAM Reclaim compilation failed.'
        }
    } finally {
        $env:TEMP = $previousTemp
        $env:TMP = $previousTmp
    }

    # Stage the new counter on its own volume before publishing the build.
    $nextState = Join-Path $versionDirectory ('build-version-' + [guid]::NewGuid().ToString('N') + '.tmp')
    [IO.File]::WriteAllText($nextState, $version.ToString())
    foreach ($worker in $workerFiles) {
        $destination = Join-Path $output ([IO.Path]::GetFileName($worker))
        if ($worker -ne $destination) { Copy-Item -LiteralPath $worker -Destination $destination }
    }
    $executable = Join-Path $output 'RAM Reclaim.exe'
    if ([IO.File]::Exists($executable)) {
        [IO.File]::Replace($stagedExecutable, $executable, [NullString]::Value)
    } else {
        [IO.File]::Move($stagedExecutable, $executable)
    }
    $info.completedUtc = [DateTime]::UtcNow.ToString('o')
    $info.executableSha256 = (Get-FileHash -LiteralPath $executable).Hash
    $receipt = Join-Path $output 'build-info.json'
    $info | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $receipt -Encoding UTF8
    if ([IO.File]::Exists($versionState)) {
        [IO.File]::Replace($nextState, $versionState, [NullString]::Value)
    } else {
        [IO.File]::Move($nextState, $versionState)
    }
    Write-Output $executable
} finally {
    $versionLock.Dispose()
    if ($nextState -and [IO.File]::Exists($nextState)) { Remove-Item -LiteralPath $nextState -Force }
    if ($scratch -and [IO.Directory]::Exists($scratch)) { Remove-Item -LiteralPath $scratch -Recurse -Force }
}
