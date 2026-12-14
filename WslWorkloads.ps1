function Get-WslNames([switch] $Running) {
    $arguments = @('--list', '--quiet')
    if ($Running) { $arguments += '--running' }
    $reply = @(& $wsl @arguments)
    $exitCode = $LASTEXITCODE
    $names = @($reply | ForEach-Object { ($_ -replace '\x00', '').Trim() } | Where-Object { $_ })
    if ($Running -and $names.Count -eq 1 -and $names[0] -eq 'There are no running distributions.') { return }
    if ($exitCode -ne 0) { throw 'WSL did not return its distribution list.' }
    $names
}

function Get-WslSnapshot {
    $registered = @(Get-WslNames)
    $running = @(Get-WslNames -Running)
    $registrations = @{}
    $key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Lxss'
    foreach ($entry in Get-ChildItem -LiteralPath $key -ErrorAction SilentlyContinue) {
        $name = (Get-ItemProperty -LiteralPath $entry.PSPath -Name DistributionName -ErrorAction SilentlyContinue).DistributionName
        if ($name) { $registrations[$name] = $entry.PSChildName }
    }

    $active = @(foreach ($name in $running) {
        if ($name -cnotin $registered) { throw 'WSL returned a running distribution that could not be matched to its inventory.' }
        [pscustomobject]@{ Name = $name; Id = $registrations[$name] }
    })
    $memoryProcesses = @(Get-Process -Name vmmemWSL -ErrorAction SilentlyContinue)
    [pscustomobject]@{
        Registered = $registered
        Registrations = $registrations
        Active = $active
        VmmemCount = $memoryProcesses.Count
        Resident = ($memoryProcesses | Measure-Object -Property WorkingSet64 -Sum).Sum
    }
}

function New-WslShutdownRow($Snapshot, [string] $Token) {
    $active = @($Snapshot.Active)
    $running = $active.Count -gt 0 -or $Snapshot.VmmemCount -gt 0
    $state = if ($running) { 'Running' } else { 'Stopped' }
    $canStop = $running -and (@($active | Where-Object { !$_.Id }).Count -eq 0)
    $description = 'Shut down the entire WSL virtual machine and release its vmmemWSL memory. This immediately stops all running WSL distributions and their jobs.'
    if ($active.Count) {
        $description += ' Running now: ' + (($active | Select-Object -ExpandProperty Name) -join ', ') + '.'
    }
    if ($active.Name -contains 'docker-desktop') {
        $description += ' Docker containers using this WSL VM will also stop.'
    }
    if ($running -and !$canStop) {
        $description = 'One or more running distributions could not be verified. Refresh before shutting down the whole WSL virtual machine.'
    }
    if (!$Token -and $canStop) {
        $json = ConvertTo-Json -InputObject $active -Depth 3 -Compress
        $Token = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($json))
    }
    New-Row 'wsl-host:shutdown' 'WSL' 'WSL virtual machine (vmmemWSL)' $state ('{0:N1} GiB' -f ($Snapshot.Resident / 1GB)) $description $Token $canStop
}

function Get-WslRows {
    $snapshot = Get-WslSnapshot
    New-WslShutdownRow $snapshot
    $running = @($snapshot.Active | Select-Object -ExpandProperty Name)
    foreach ($name in $snapshot.Registered) {
        $active = $name -cin $running
        $managed = $name -in @('docker-desktop', 'docker-desktop-data') -and (Test-Path -LiteralPath $docker -PathType Leaf)
        $state = if ($active) { 'Running' } else { 'Stopped' }
        $description = if ($managed) { 'Use the Docker Desktop row to stop Docker and its containers.' } else {
            'Terminate this distribution immediately. Its Linux processes, sessions and services will stop.'
        }
        $lock = ''
        if ($managed) { $lock = 'Docker' }
        elseif (!$snapshot.Registrations.ContainsKey($name) -or $name.StartsWith('-')) {
            $lock = 'Protected'
            $description = 'The distribution registration could not be verified for a stop action.'
        }
        $startToken = ''
        if (!$active -and !$lock -and $name -notin @('docker-desktop', 'docker-desktop-data')) {
            $id = [guid]::Empty
            if ([guid]::TryParse($snapshot.Registrations[$name], [ref] $id) -and $id -ne [guid]::Empty) {
                $startToken = $id.ToString('D')
            }
        }
        New-Row "wsl:$name" 'WSL' $name $state 'Shared' $description $snapshot.Registrations[$name] ($active -and !$lock) $lock `
            -CanStart ([bool] $startToken) -StartToken $startToken `
            -StartAction 'Open a Windows terminal for this distribution. WSL will run its normal startup for that distribution.'
    }
}

function Start-WslDistribution($Target) {
    $name = [string] $Target.Name
    $snapshot = Get-WslSnapshot
    $id = [guid]::Empty
    if ($name -cnotin $snapshot.Registered -or $name -cin $snapshot.Active.Name -or $name.StartsWith('-') -or
        $name -in @('docker-desktop', 'docker-desktop-data') -or
        ![guid]::TryParse($snapshot.Registrations[$name], [ref] $id) -or $id.ToString('D') -cne $Target.StartToken) {
        throw 'The WSL distribution changed or is no longer stopped. Refresh and review its start action.'
    }

    Start-Process -FilePath $wsl -ArgumentList @('--distribution-id', $id.ToString('B'), '--cd', '~') -WindowStyle Normal -ErrorAction Stop

    $watch = [Diagnostics.Stopwatch]::StartNew()
    do {
        if ($name -cin @(Get-WslNames -Running)) {
            $after = Get-WslSnapshot
            $verified = @($after.Active | Where-Object { $_.Name -ceq $name -and $_.Id -ieq $snapshot.Registrations[$name] })
            if ($verified.Count -eq 1) { return 'Distribution is running. A terminal was opened for it.' }
            throw 'The running WSL registration could not be verified. Refresh its status.'
        }
        Start-Sleep -Milliseconds 500
    } while ($watch.Elapsed -lt [TimeSpan]::FromSeconds(20))
    throw 'The WSL terminal was opened, but WSL has not confirmed the distribution is running. Refresh before retrying.'
}

function Confirm-WslShutdown([string] $Token) {
    if (!$Token) { throw 'Review the WSL shutdown first.' }
    $reviewed = @([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($Token)) | ConvertFrom-Json)
    $snapshot = Get-WslSnapshot
    foreach ($active in $snapshot.Active) {
        if (!$active.Id -or !($reviewed | Where-Object { $_.Name -ceq $active.Name -and $_.Id -ceq $active.Id })) {
            throw 'A WSL distribution started or changed after review. Refresh and review the WSL shutdown again.'
        }
    }
    New-WslShutdownRow $snapshot $Token
}

function Stop-WslShutdown([string] $Token) {
    $target = Confirm-WslShutdown -Token $Token
    if ($target.State -eq 'Stopped') { return 'WSL and vmmemWSL are already stopped.' }
    if (!$target.CanStop) { throw 'The WSL shutdown could not be verified against the reviewed workloads.' }

    & $wsl --shutdown | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'WSL did not confirm the shutdown request.' }

    $watch = [Diagnostics.Stopwatch]::StartNew()
    do {
        $snapshot = Get-WslSnapshot
        if (!$snapshot.Active.Count -and !$snapshot.VmmemCount) { return 'WSL shut down and vmmemWSL exited.' }
        Start-Sleep -Milliseconds 500
    } while ($watch.Elapsed -lt [TimeSpan]::FromSeconds(12))

    if ($snapshot.Active.Count) {
        return 'WSL still reports running distributions: ' + (($snapshot.Active | Select-Object -ExpandProperty Name) -join ', ') + '. An app may have restarted WSL.'
    }
    'WSL reports no running distributions. Windows still shows vmmemWSL, so its memory release could not yet be confirmed.'
}
