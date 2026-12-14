[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('List', 'Plan', 'Stop', 'Start')]
    [string] $Action,
    [string] $Key,
    [string] $Token
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$wsl = Join-Path $env:WINDIR 'System32\wsl.exe'
$docker = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'Docker\Docker\resources\bin\docker.exe'
$strataRoot = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Strata\Desktop'
if ($env:RAM_RECLAIM_STRATA_DESKTOP -match '^[A-Za-z]:\\') {
    $strataRoot = $env:RAM_RECLAIM_STRATA_DESKTOP
}
$strata = Join-Path $strataRoot 'control\bin\strata.cmd'

function New-Row($Key, $Kind, $Name, $State, $Memory, $Action, $Token, [bool] $CanStop, [string] $ChoiceUnavailable = '',
    [bool] $CanStart = $false, [string] $StartToken = '', [string] $StartAction = '') {
    [pscustomobject]@{ Key = $Key; Kind = $Kind; Name = $Name; State = $State; Memory = $Memory
        Action = $Action; Token = $Token; CanStop = $CanStop; ChoiceUnavailable = $ChoiceUnavailable
        CanStart = $CanStart; StartToken = $StartToken; StartAction = $StartAction }
}

. (Join-Path $PSScriptRoot 'WslWorkloads.ps1')
. (Join-Path $PSScriptRoot 'HyperVWorkloads.ps1')
. (Join-Path $PSScriptRoot 'WorkloadStarts.ps1')

function Get-DockerRows {
    if (!(Test-Path -LiteralPath $docker -PathType Leaf)) { return }
    $description = 'Stop Docker Desktop and its running containers through Docker. Other WSL distributions have separate controls.'
    $startAction = 'Start Docker Desktop. Docker may bring up its own WSL backend and containers configured to restart.'
    if (!(Get-Process -Name 'Docker Desktop','com.docker.backend' -ErrorAction SilentlyContinue)) {
        $startToken = Get-ExecutableStartToken -Path $docker
        New-Row 'docker:desktop' 'Docker' 'Docker Desktop' 'Stopped' 'See WSL' $description '' $false `
            -CanStart ([bool] $startToken) -StartToken $startToken -StartAction $startAction
        return
    }
    $reply = $null
    try { $reply = & $docker desktop status --format json | ConvertFrom-Json }
    catch { }
    if ($LASTEXITCODE -ne 0 -or !$reply.Status) {
        New-Row 'docker:desktop' 'Docker' 'Docker Desktop' 'Unavailable' 'See WSL' $description '' $false
        return
    }
    $startToken = if ($reply.Status -eq 'stopped') { Get-ExecutableStartToken -Path $docker } else { '' }
    New-Row 'docker:desktop' 'Docker' 'Docker Desktop' $reply.Status 'See WSL' $description $reply.SessionID `
        ($reply.Status -in @('running','paused') -and [bool] $reply.SessionID) `
        -CanStart ([bool] $startToken) -StartToken $startToken -StartAction $startAction
}

function Invoke-StrataJson([string[]] $Arguments) {
    $result = & $strata @Arguments | ConvertFrom-Json
    [pscustomobject]@{ Result = $result; ExitCode = $LASTEXITCODE }
}

function Get-StrataPlan([string] $ProfileId) {
    if ($ProfileId -cnotmatch '^[a-z0-9][a-z0-9-]{0,79}$') { throw 'The Strata profile ID is invalid.' }
    (Invoke-StrataJson -Arguments @('runtime', 'stop', '--profile', $ProfileId, '--plan', '--json')).Result
}

function Get-StrataPlanState($Plan) {
    $state = if ($Plan.state) { [string] $Plan.state } else { 'Unavailable' }
    $identity = ''
    if ($Plan.ok -and $Plan.plan) {
        $state = [string] $Plan.plan.state
        if ($Plan.plan.owner_id -cmatch '^[0-9a-f]{32}$' -and $Plan.plan.instance_id -cmatch '^[0-9a-f]{32}$') {
            $identity = "$($Plan.plan.owner_id)/$($Plan.plan.instance_id)"
        }
    }
    [pscustomobject]@{ State = $state; Token = $identity }
}

function Get-StrataRows {
    if (!(Test-Path -LiteralPath $strata -PathType Leaf)) { return }
    $desktopPath = Join-Path $strataRoot 'strata-desktop.exe'
    $desktopProcesses = @(Get-Process -Name strata-desktop -ErrorAction SilentlyContinue | Where-Object Path -eq $desktopPath)
    $description = 'Close the Strata Desktop window. Owned model runtimes have separate stop controls.'
    if ($desktopProcesses.Count -eq 1) {
        $desktop = $desktopProcesses[0]
        $identity = "{0}/{1}" -f $desktop.Id, $desktop.StartTime.ToUniversalTime().Ticks
        New-Row 'strata-desktop:window' 'Strata' 'Strata Desktop' 'Running' ('{0:N0} MiB' -f ($desktop.WorkingSet64 / 1MB)) $description $identity ($desktop.MainWindowHandle -ne 0)
    }
    elseif ($desktopProcesses.Count -eq 0) {
        $startToken = Get-ExecutableStartToken -Path $desktopPath
        New-Row 'strata-desktop:window' 'Strata' 'Strata Desktop' 'Stopped' '-' $description '' $false `
            -CanStart ([bool] $startToken) -StartToken $startToken -StartAction 'Open the installed Strata Desktop app.'
    }
    else {
        New-Row 'strata-desktop:window' 'Strata' 'Strata Desktop' 'Several copies' '-' 'A single Strata Desktop process must be identifiable before closing.' '' $false
    }
    $pythonPath = Join-Path $strataRoot 'control\python\python.exe'
    foreach ($task in Get-CimInstance Win32_Process -Filter "Name = 'python.exe'" -ErrorAction SilentlyContinue) {
        if ($task.ExecutablePath -ine $pythonPath -or $task.CommandLine -notmatch '\bqwen4_split_gguf\.py\b') { continue }
        $process = Get-Process -Id $task.ProcessId -ErrorAction SilentlyContinue
        if (!$process) { continue }
        $description = 'Model conversion is running outside the Strata model server. Use the console that started it to cancel it.'
        New-Row "strata:preparation-$($task.ProcessId)" 'Strata' 'Qwen4 model preparation' 'Running' ('{0:N1} GiB' -f ($process.WorkingSet64 / 1GB)) $description '' $false 'Console'
    }
    $profiles = Invoke-StrataJson -Arguments @('profile', 'list', '--output', 'json')
    if ($profiles.ExitCode -ne 0 -or !$profiles.Result) { throw 'Strata did not return its managed profile list.' }
    foreach ($profile in $profiles.Result.profiles) {
        if ($profile.id -cnotmatch '^[a-z0-9][a-z0-9-]{0,79}$') { continue }
        $state = Get-StrataPlanState (Get-StrataPlan -ProfileId $profile.id)
        $name = if ($profile.display_name) { $profile.display_name } elseif ($profile.label) { $profile.label } else { $profile.id }
        $description = 'Drain and stop this owned model runtime. Inference clients will lose this endpoint.'
        $startToken = if (!$state.Token) { Get-StrataStartToken -ProfileId $profile.id } else { '' }
        New-Row "strata:$($profile.id)" 'Strata' $name $state.State 'RAM / VRAM' $description $state.Token ([bool] $state.Token) `
            -CanStart ([bool] $startToken) -StartToken $startToken `
            -StartAction 'Start the installed model from its current saved Strata profile. It will allocate RAM and may allocate GPU memory.'
    }
}

function Get-Rows([string] $Provider) {
    switch ($Provider) {
        'wsl' { Get-WslRows }
        'vm' { if (Get-Command Get-VM -ErrorAction SilentlyContinue) { Get-HyperVRows } }
        'docker' { Get-DockerRows }
        { $_ -in 'strata','strata-desktop' } { Get-StrataRows }
    }
}

function Confirm-Target([string] $Provider, [string] $Key, [string] $Token) {
    $targets = @(Get-Rows $Provider | Where-Object { $_.Key -ceq $Key })
    if ($targets.Count -ne 1 -or !$targets[0].CanStop -or !$Token -or $targets[0].Token -cne $Token) {
        throw 'The workload changed or is no longer eligible. Refresh and review.'
    }
    $targets[0]
}

function Stop-Target([string] $Provider, $Target) {
    switch ($Provider) {
        'wsl' {
            & $wsl --terminate $Target.Name | Out-Null
            if ($LASTEXITCODE -ne 0) { throw 'WSL did not confirm termination.' }
            if ($Target.Name -cin @(Get-WslNames -Running)) { throw 'The distribution is still running.' }
            'Distribution stopped.'
        }
        'vm' {
            $vm = Get-VM -Id ([guid] $Target.Token)
            if ($vm.State.ToString() -ne 'Running') { throw 'The VM changed state before shutdown.' }
            Stop-VM -VM $vm -Confirm:$false -ErrorAction Stop | Out-Null
            $state = (Get-VM -Id $vm.Id).State.ToString()
            if ($state -ne 'Off') { throw ("Hyper-V reports {0}. Refresh before retrying." -f $state) }
            'Guest shut down.'
        }
        'docker' {
            & $docker desktop stop --timeout 90 | Out-Null
            if ($LASTEXITCODE -ne 0) { throw 'Docker Desktop did not confirm the stop.' }
            if ((Get-DockerRows).State -ne 'Stopped') { throw 'Docker Desktop shutdown could not be verified.' }
            'Docker Desktop stopped.'
        }
        'strata-desktop' {
            $desktopId = [int] ($Target.Token.Split('/')[0])
            $desktop = Get-Process -Id $desktopId
            $expected = "{0}/{1}" -f $desktop.Id, $desktop.StartTime.ToUniversalTime().Ticks
            if ($expected -cne $Target.Token -or $desktop.Path -ine (Join-Path $strataRoot 'strata-desktop.exe')) {
                throw 'The Strata Desktop process changed.'
            }
            if (!$desktop.CloseMainWindow()) { throw 'The Strata Desktop window did not accept the close request.' }
            if (!$desktop.WaitForExit(4500)) { return 'Close requested. Strata Desktop is still running.' }
            'Strata Desktop exited.'
        }
        'strata' {
            $ids = $Target.Token.Split('/')
            $profileId = $Target.Key.Substring('strata:'.Length)
            $arguments = @('runtime','stop','--profile',$profileId,'--if-owner-id',$ids[0],'--if-instance-id',$ids[1],'--wait','60','--json')
            $reply = Invoke-StrataJson -Arguments $arguments
            if ($reply.ExitCode -ne 0 -or !$reply.Result.ok) { throw 'Strata did not confirm the stop.' }
            $status = Invoke-StrataJson -Arguments @('runtime','status','--profile',$profileId,'--json')
            if ($status.ExitCode -ne 0 -or $status.Result.state -ne 'stopped') { throw 'Strata did not report the runtime stopped.' }
            'Owned runtime stopped.'
        }
    }
}

if ($Action -eq 'List') {
    $rows = [Collections.Generic.List[object]]::new()
    $messages = [Collections.Generic.List[string]]::new()
    foreach ($provider in @('wsl','vm','strata','docker')) {
        try { Get-Rows $provider | ForEach-Object { $rows.Add($_) } }
        catch { $messages.Add(("{0}: {1}" -f $provider, $_.Exception.Message)) }
    }
    [pscustomobject]@{ Rows = $rows.ToArray(); Messages = $messages.ToArray() } | ConvertTo-Json -Depth 5 -Compress
    return
}
try {
    if ($Action -eq 'Start') {
        $separator = $Key.IndexOf(':')
        if ($separator -lt 1) { throw 'The workload key is invalid.' }
        $provider = $Key.Substring(0, $separator)
        $target = Confirm-StartTarget $provider $Key $Token
        (Start-Target $provider $target) | ConvertTo-Json -Compress
        return
    }
    if ($Key -ceq 'wsl-host:shutdown') {
        if ($Action -eq 'Plan') { (Confirm-WslShutdown -Token $Token) | ConvertTo-Json -Depth 3 -Compress }
        else { (Stop-WslShutdown -Token $Token) | ConvertTo-Json -Compress }
        return
    }
    if ($Key -ceq 'vm:all') {
        if ($Action -eq 'Plan') { (Confirm-HyperVShutdown -Token $Token) | ConvertTo-Json -Depth 3 -Compress }
        else { (Stop-HyperVShutdown -Token $Token) | ConvertTo-Json -Compress }
        return
    }
    $separator = $Key.IndexOf(':')
    if ($separator -lt 1) { throw 'The workload key is invalid.' }
    $provider = $Key.Substring(0, $separator)
    $target = Confirm-Target $provider $Key $Token
    if ($Action -eq 'Plan') { $target | ConvertTo-Json -Depth 3 -Compress }
    else { (Stop-Target $provider $target) | ConvertTo-Json -Compress }
}
catch {
    if ($Action -eq 'Plan') { throw }
    (("{0} not confirmed. " -f $Action) + $_.Exception.Message) | ConvertTo-Json -Compress
}
