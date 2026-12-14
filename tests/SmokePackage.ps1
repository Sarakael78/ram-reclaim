[CmdletBinding()]
param([Parameter(Mandatory)][string] $Package)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or !$env:RUNNER_TEMP) {
    throw 'Use this package smoke test on a disposable GitHub-hosted Windows runner.'
}

$zip = Get-Item -LiteralPath $Package
$checksum = (Get-Content -LiteralPath ($zip.FullName + '.sha256') -Raw).Trim() -split '\s+'
if ($checksum.Length -ne 2 -or $checksum[1] -cne $zip.Name -or
    $checksum[0] -ne (Get-FileHash -LiteralPath $zip.FullName).Hash) {
    throw 'The package checksum did not match.'
}

$scratch = Join-Path $env:RUNNER_TEMP ('ram-reclaim-smoke-' + [guid]::NewGuid().ToString('N'))
Expand-Archive -LiteralPath $zip.FullName -DestinationPath $scratch
$executable = Join-Path $scratch 'RAM Reclaim.exe'
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo($executable).ProductVersion
if ($zip.Name -cne "RAM-Reclaim-$version-win-x64.zip") { throw 'The package version did not match.' }

$app = Start-Process -FilePath $executable -WorkingDirectory $scratch -PassThru
try {
    $deadline = [DateTime]::UtcNow.AddSeconds(45)
    do {
        $app.Refresh()
        if ($app.HasExited) { throw "RAM Reclaim exited before showing a window ($($app.ExitCode))." }
        if ($app.MainWindowTitle -eq 'RAM Reclaim (Administrator)' -and $app.Responding) { break }
        Start-Sleep -Milliseconds 500
    } while ([DateTime]::UtcNow -lt $deadline)

    if ($app.MainWindowTitle -ne 'RAM Reclaim (Administrator)' -or !$app.Responding) {
        throw 'The packaged administrator window did not become responsive.'
    }
    Write-Host "RAM Reclaim $version launched its administrator window on a disposable Windows runner."
}
finally {
    $app.Refresh()
    if (!$app.HasExited) {
        if ($app.CloseMainWindow()) { $null = $app.WaitForExit(5000) }
        if (!$app.HasExited) { $app.Kill(); $app.WaitForExit() }
    }
    $app.Dispose()
}
