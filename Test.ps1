[CmdletBinding()]
param([switch] $Package, [switch] $ReleaseBaseline)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($ReleaseBaseline -and !$Package) { throw 'Use -ReleaseBaseline together with -Package.' }

# Parse the provider scripts without running them or querying the host.
foreach ($script in Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.ps1' -File) {
    $errors = $null
    $null = [Management.Automation.Language.Parser]::ParseFile($script.FullName, [ref] $null, [ref] $errors)
    if ($errors) { throw ($errors -join [Environment]::NewLine) }
}

function Read-BuiltVersion([string] $Executable, [string] $ReceiptVersion) {
    $version = [Reflection.AssemblyName]::GetAssemblyName($Executable).Version
    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($Executable)
    $embedded = [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($Executable))
    if ($version.ToString() -ne $ReceiptVersion -or $info.FileVersion -ne $ReceiptVersion -or
        $info.ProductVersion -ne $version.ToString(3) -or
        $embedded -notmatch ('<assemblyIdentity[^>]*\bversion="' + [regex]::Escape($ReceiptVersion) + '"')) {
        throw 'Assembly, file, product, manifest or receipt version differs.'
    }
    return $version
}

$root = Join-Path ([IO.Path]::GetTempPath()) ('ram-reclaim-' + [guid]::NewGuid().ToString('N'))
$build = Join-Path $root 'app'
$null = New-Item -ItemType Directory -Path $root
try {
    $buildScript = Join-Path $PSScriptRoot 'Build.ps1'
    $counter = Join-Path $root 'version-state'
    $app = & $buildScript -OutputDirectory $build -VersionStateDirectory $counter
    $receipt = Get-Content -LiteralPath (Join-Path $build 'build-info.json') -Raw | ConvertFrom-Json
    if ((Get-FileHash -LiteralPath $app).Hash -ne $receipt.executableSha256) { throw 'Executable hash mismatch.' }
    $version = Read-BuiltVersion $app $receipt.version
    [xml] $manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RamReclaim.manifest') -Raw
    if ($version.ToString() -ne $manifest.assembly.assemblyIdentity.version) { throw 'The first build did not use the base version.' }

    $blockedOutput = Join-Path $root 'blocked'
    $null = New-Item -ItemType Directory -Path (Join-Path $blockedOutput 'RAM Reclaim.exe') -Force
    $failed = $false
    try { $null = & $buildScript -OutputDirectory $blockedOutput -VersionStateDirectory $counter }
    catch [IO.IOException] { $failed = $true }
    if (!$failed) { throw 'The blocked output unexpectedly built.' }
    $secondOutput = Join-Path $root 'second'
    $second = & $buildScript -OutputDirectory $secondOutput -VersionStateDirectory $counter
    $secondReceipt = Get-Content -LiteralPath (Join-Path $secondOutput 'build-info.json') -Raw | ConvertFrom-Json
    $expected = [version]::new($version.Major, $version.Minor, ($version.Build + 1), 0)
    if ((Read-BuiltVersion $second $secondReceipt.version) -ne $expected) {
        throw 'Successful builds did not advance exactly one patch across output directories.'
    }

    $workers = 'Workloads.ps1', 'WorkloadWorker.ps1', 'WorkloadStarts.ps1', 'WslWorkloads.ps1', 'HyperVWorkloads.ps1'
    foreach ($name in $workers) {
        $source = Get-FileHash -LiteralPath (Join-Path $PSScriptRoot $name)
        $copy = Get-FileHash -LiteralPath (Join-Path $build $name)
        if ($source.Hash -ne $copy.Hash) { throw "Worker mismatch: $name" }
    }

    # Compile the same source with a test entry point and no elevation manifest.
    $tests = Join-Path $root 'Tests.exe'
    $sources = @($receipt.inputs | Where-Object { $_.file -like '*.cs' } | ForEach-Object { Join-Path $PSScriptRoot $_.file })
    $sources += Join-Path $PSScriptRoot 'tests\RegressionTests.cs'
    $refs = @($receipt.frameworkReferences | ForEach-Object { "/reference:$_" })
    & $receipt.compiler.path /nologo /platform:x64 /codepage:65001 /warnaserror+ /main:RamReclaim.RegressionTests "/out:$tests" @refs @sources
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
    & $tests $root
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }

    if ($Package) {
        # Official artifacts use the tested manifest version, independent of any machine's counter.
        if (!$ReleaseBaseline) {
            $build = Join-Path $root 'package'
            $app = & $buildScript -OutputDirectory $build
            $receipt = Get-Content -LiteralPath (Join-Path $build 'build-info.json') -Raw | ConvertFrom-Json
            $version = Read-BuiltVersion $app $receipt.version
        }
        if ((Get-FileHash -LiteralPath $app).Hash -ne $receipt.executableSha256) { throw 'Packaged executable hash mismatch.' }
        # Allowlist distribution files; never archive the checkout or user data.
        $name = "RAM-Reclaim-$($version.ToString(3))-win-x64.zip"
        $dist = Join-Path $PSScriptRoot 'dist'
        $null = [IO.Directory]::CreateDirectory($dist)
        $zip = Join-Path $dist $name
        $files = @($app) + @($workers | ForEach-Object { Join-Path $build $_ })
        $files += Join-Path $build 'build-info.json'
        $files += Join-Path $PSScriptRoot 'LICENSE'
        Compress-Archive -LiteralPath $files -DestinationPath $zip
        $extracted = Join-Path $root 'extracted'
        Expand-Archive -LiteralPath $zip -DestinationPath $extracted
        foreach ($file in $files) {
            $entry = Join-Path $extracted ([IO.Path]::GetFileName($file))
            if ((Get-FileHash -LiteralPath $entry).Hash -ne (Get-FileHash -LiteralPath $file).Hash) {
                throw "Packaged file differs: $file"
            }
        }
        $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
        "$hash  $name" | Set-Content -LiteralPath "$zip.sha256" -Encoding Ascii
        Write-Host "Created $zip and its SHA256 checksum."
    }
} finally {
    Remove-Item -LiteralPath $root -Recurse -Force
}
