function Get-ExecutableStartToken([string] $Path) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { return '' }
    try { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256 -ErrorAction Stop).Hash }
    catch { return '' }
}

function Confirm-StartTarget([string] $Provider, [string] $Key, [string] $Token) {
    $matches = @(Get-Rows $Provider | Where-Object { $_.Key -ceq $Key })
    if ($matches.Count -ne 1 -or !$matches[0].CanStart -or !$Token -or $matches[0].StartToken -cne $Token) {
        throw 'The workload changed or is no longer eligible to start. Refresh and review.'
    }
    return $matches[0]
}

function Start-DockerDesktopWorkload($Target) {
    $current = Get-DockerRows
    if (!$current.CanStart -or $current.StartToken -cne $Target.StartToken) {
        throw 'Docker Desktop changed or is no longer stopped. Refresh and review.'
    }
    & $docker desktop start --timeout 75 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Docker Desktop did not confirm the start request. Refresh before retrying.' }
    $after = Get-DockerRows
    if ($after.State -ne 'running' -or !$after.Token) {
        throw 'Docker Desktop has not reported a running session. Refresh before retrying.'
    }
    'Docker Desktop reports a running session.'
}

function Start-StrataDesktopWorkload($Target) {
    $desktopPath = Join-Path $strataRoot 'strata-desktop.exe'
    $current = @(Get-Process -Name strata-desktop -ErrorAction SilentlyContinue | Where-Object Path -eq $desktopPath)
    if ($current.Count -or (Get-ExecutableStartToken -Path $desktopPath) -cne $Target.StartToken) {
        throw 'Strata Desktop changed or is already running. Refresh and review.'
    }
    Start-Process -FilePath $desktopPath -WindowStyle Normal -ErrorAction Stop
    $watch = [Diagnostics.Stopwatch]::StartNew()
    do {
        $current = @(Get-Process -Name strata-desktop -ErrorAction SilentlyContinue | Where-Object Path -eq $desktopPath)
        if ($current.Count -eq 1) { return 'The installed Strata Desktop is running.' }
        Start-Sleep -Milliseconds 500
    } while ($watch.Elapsed -lt [TimeSpan]::FromSeconds(15))
    throw 'The Strata Desktop launch was requested, but its process could not be verified. Refresh before retrying.'
}

function Invoke-StrataOwnerStartRequest(
    [ValidateSet('runtime.start.plan', 'runtime.start')][string] $Action,
    [string] $ProfileId,
    [hashtable] $Parameters,
    [int] $TimeoutMs
) {
    # Strata's installed owner-local protocol accepts one UTF-8 JSON request on stdin.
    $control = Join-Path $strataRoot 'control'
    $python = Join-Path $control 'python\python.exe'
    if (!(Test-Path -LiteralPath $python -PathType Leaf)) { throw 'Strata owner management is unavailable.' }
    $request = ConvertTo-Json -InputObject @{
        schema_version = 1
        action = $Action
        profile = $ProfileId
        params = $Parameters
    } -Depth 4 -Compress
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $python
    $info.Arguments = '-E -s -B -X utf8 -m strata_control.management'
    $info.WorkingDirectory = $control
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardInput = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.StandardOutputEncoding = [Text.Encoding]::UTF8
    $info.StandardErrorEncoding = [Text.Encoding]::UTF8
    $process = [Diagnostics.Process]::new()
    try {
        $process.StartInfo = $info
        if (!$process.Start()) { throw 'Strata owner management did not launch.' }
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $null = $process.StandardError.ReadToEndAsync()
        $process.StandardInput.WriteLine($request)
        $process.StandardInput.Close()
        if (!$process.WaitForExit($TimeoutMs) -or !$stdout.Wait(1500)) {
            throw 'Strata did not confirm the operation before the wait elapsed. Refresh before retrying.'
        }
        $result = $stdout.GetAwaiter().GetResult() | ConvertFrom-Json
        if ($process.ExitCode -ne 0 -or !$result.ok -or $result.schema_version -ne 1) {
            throw 'Strata refused the reviewed owner operation. Refresh and inspect the profile status.'
        }
        return $result
    }
    finally { $process.Dispose() }
}

function Get-StrataStartToken([string] $ProfileId) {
    if ($ProfileId -cnotmatch '^[a-z0-9][a-z0-9-]{0,79}$') { return '' }
    try {
        $status = Invoke-StrataJson -Arguments @('runtime', 'status', '--profile', $ProfileId, '--json')
        if ($status.ExitCode -ne 0 -or !$status.Result.ok -or $status.Result.profile -cne $ProfileId -or
            $status.Result.state -ne 'stopped') { return '' }

        $preview = Invoke-StrataOwnerStartRequest -Action 'runtime.start.plan' -ProfileId $ProfileId `
            -Parameters @{ shutdown_timeout_s = 30 } -TimeoutMs 10000
        $plan = $preview.plan
        if ($plan.profile -cne $ProfileId -or
            $plan.launch.profile_revision -cnotmatch '^[a-f0-9]{16}$' -or
            $plan.source_sha256 -cnotmatch '^[a-f0-9]{64}$') { return '' }

        return ('{0}/{1}' -f $plan.launch.profile_revision, $plan.source_sha256)
    }
    catch { return '' }
}

function Invoke-StrataReviewedStart([string] $ProfileId, [string] $Revision, [string] $SourceDigest) {
    Invoke-StrataOwnerStartRequest -Action 'runtime.start' -ProfileId $ProfileId -Parameters @{
        wait_s = 60
        shutdown_timeout_s = 30
        if_profile_revision = $Revision
        if_source_sha256 = $SourceDigest
    } -TimeoutMs 70000
}

function Start-StrataOwnedProfile($Target) {
    $profileId = $Target.Key.Substring('strata:'.Length)
    if ($profileId -cnotmatch '^[a-z0-9][a-z0-9-]{0,79}$' -or
        $Target.StartToken -cnotmatch '^[a-f0-9]{16}/[a-f0-9]{64}$' -or
        (Get-StrataStartToken -ProfileId $profileId) -cne $Target.StartToken) {
        throw 'The Strata profile, source configuration or runtime state changed. Refresh and review.'
    }

    $revision, $digest = $Target.StartToken.Split('/')
    $started = Invoke-StrataReviewedStart -ProfileId $profileId -Revision $revision -SourceDigest $digest
    if (!$started.ok -or $started.owner_id -cnotmatch '^[a-f0-9]{32}$' -or
        $started.instance_id -cnotmatch '^[a-f0-9]{32}$') {
        throw 'Strata did not confirm starting an owned runtime. Refresh before retrying.'
    }
    $status = Invoke-StrataJson -Arguments @('runtime', 'status', '--profile', $profileId, '--json')
    $after = $status.Result
    if ($status.ExitCode -ne 0 -or !$after.ok -or $after.profile -cne $profileId -or
        $after.profile_revision -cne $revision -or $after.owner_id -cne $started.owner_id -or
        $after.instance_id -cne $started.instance_id -or $after.state -ne 'ready') {
        throw 'Strata has not verified the reviewed runtime instance as ready. Refresh before retrying.'
    }
    if ($after.model_state -eq 'unloaded') { return 'The owned Strata API is ready. The model is currently unloaded.' }
    'Strata reports the reviewed owned runtime ready.'
}

function Start-Target([string] $Provider, $Target) {
    switch ($Provider) {
        'wsl' { Start-WslDistribution $Target }
        'vm' { Start-HyperVGuest $Target }
        'docker' { Start-DockerDesktopWorkload $Target }
        'strata-desktop' { Start-StrataDesktopWorkload $Target }
        'strata' { Start-StrataOwnedProfile $Target }
        default { throw 'This workload has no supported start action.' }
    }
}
