function Test-HyperVGuestInactive($VirtualMachine) {
    $state = [string] $VirtualMachine.State
    return $state -eq 'Off' -or ($state -in @('Saved', 'FastSaved', 'Hibernated', 'OffCritical',
        'SavedCritical', 'FastSavedCritical') -and $VirtualMachine.MemoryAssigned -eq 0)
}

function Get-LocalHyperVInventory {
    $byId = @{}
    $machines = @(Get-VM -ErrorAction Stop | Sort-Object Name, Id)
    foreach ($vm in $machines) {
        $id = [guid]::Empty
        if (![guid]::TryParse([string] $vm.Id, [ref] $id) -or $id -eq [guid]::Empty -or $byId.ContainsKey($id)) {
            throw 'Hyper-V returned an invalid or duplicate guest ID.'
        }
        $byId[$id] = $vm
    }
    [pscustomobject]@{ Machines = $machines; ById = $byId }
}

function Read-HyperVShutdownToken([string] $Token) {
    $prefix = 'hyperv-shutdown-v1:'
    if (!$Token -or !$Token.StartsWith($prefix, [StringComparison]::Ordinal)) {
        throw 'The reviewed Hyper-V guest IDs are unavailable. Refresh and review the guests.'
    }

    $ids = [Collections.Generic.HashSet[guid]]::new()
    foreach ($value in $Token.Substring($prefix.Length).Split(',')) {
        $id = [guid]::Empty
        if (![guid]::TryParseExact($value, 'D', [ref] $id) -or $id -eq [guid]::Empty -or !$ids.Add($id)) {
            throw 'The reviewed Hyper-V guest IDs are invalid. Refresh and review the guests.'
        }
        $id
    }
}

function Format-HyperVGuest($VirtualMachine) {
    '{0} ({1}; {2:N1} GiB assigned)' -f $VirtualMachine.Name, $VirtualMachine.State, ($VirtualMachine.MemoryAssigned / 1GB)
}

function New-HyperVShutdownRow($Inventory, [guid[]] $ReviewedIds = @(), [string] $OriginalToken) {
    $active = @($Inventory.Machines | Where-Object { !(Test-HyperVGuestInactive $_) })
    $blocked = @($active | Where-Object { [string] $_.State -ne 'Running' })
    $canStop = $active.Count -gt 0 -and $blocked.Count -eq 0
    $memory = '{0:N1} GiB' -f (($active | Measure-Object MemoryAssigned -Sum).Sum / 1GB)
    $state = 'No running guests'
    $description = 'Local Hyper-V guests are inactive.'
    $token = $OriginalToken
    $reviewLines = @()
    if ($blocked.Count) {
        $state = 'Stop unavailable'
        $description = 'Group shutdown is unavailable because these guests cannot receive a normal shutdown in their current state:'
        $description += [Environment]::NewLine + (($blocked | ForEach-Object { '- ' + (Format-HyperVGuest $_) }) -join [Environment]::NewLine)
    }
    elseif ($canStop) {
        $state = '{0} running' -f $active.Count
        $description = 'Request a normal operating-system shutdown of the reviewed local guests. Services in those guests will stop.'
        if (!$token) {
            $ids = @($active | ForEach-Object { ([guid] $_.Id).ToString('D') })
            $token = 'hyperv-shutdown-v1:' + ($ids -join ',')
        }
    }

    if ($ReviewedIds.Count) {
        $reviewLines = foreach ($id in $ReviewedIds) {
            if ($Inventory.ById.ContainsKey($id)) { '- ' + (Format-HyperVGuest $Inventory.ById[$id]) }
            else { '- Guest ' + $id + ' is no longer registered.' }
        }
    }
    elseif ($canStop) {
        $reviewLines = $active | ForEach-Object { '- ' + (Format-HyperVGuest $_) }
    }
    if ($reviewLines) { $description += [Environment]::NewLine + ($reviewLines -join [Environment]::NewLine) }

    New-Row 'vm:all' 'Hyper-V' 'All local Hyper-V guests' $state $memory $description $token $canStop
}

function Get-HyperVRows {
    try { $inventory = Get-LocalHyperVInventory }
    catch {
        $description = 'Local guest inventory could not be verified. ' + $_.Exception.Message
        New-Row 'vm:all' 'Hyper-V' 'All local Hyper-V guests' 'Unavailable' '' $description '' $false 'Unavailable'
        return
    }

    New-HyperVShutdownRow -Inventory $inventory
    foreach ($vm in $inventory.Machines) {
        $state = $vm.State.ToString()
        $assigned = '{0:N1} GiB' -f ($vm.MemoryAssigned / 1GB)
        $description = 'Request a guest operating-system shutdown. Services inside the VM will stop. A guest that declines shutdown stays running.'
        New-Row "vm:$($vm.Id)" 'Hyper-V' $vm.Name $state $assigned $description $vm.Id.ToString() ($state -eq 'Running') `
            -CanStart ($state -eq 'Off') -StartToken $vm.Id.ToString() `
            -StartAction 'Power on this configured local Hyper-V guest using its current configuration. The guest may start its configured services.'
    }
}

function Start-HyperVGuest($Target) {
    $id = [guid] $Target.StartToken
    $vm = Get-VM -Id $id -ErrorAction Stop
    if (!$vm -or $vm.Id -ne $id -or [string] $vm.State -ne 'Off') {
        throw 'The Hyper-V guest changed or is no longer off. Refresh and review its start action.'
    }
    Start-VM -VM $vm -Confirm:$false -ErrorAction Stop | Out-Null
    $watch = [Diagnostics.Stopwatch]::StartNew()
    do {
        $after = Get-VM -Id $id -ErrorAction Stop
        if ($after.Id -ne $id) { throw 'The started Hyper-V guest identity could not be verified.' }
        if ([string] $after.State -eq 'Running') { return 'Guest is running.' }
        if ([string] $after.State -notin @('Off', 'Starting')) { break }
        Start-Sleep -Milliseconds 500
    } while ($watch.Elapsed -lt [TimeSpan]::FromSeconds(15))
    throw ("Hyper-V reports {0}; the start was not confirmed. Refresh before retrying." -f $after.State)
}

function Assert-HyperVShutdownScope($Inventory, [guid[]] $ReviewedIds) {
    $active = @($Inventory.Machines | Where-Object { !(Test-HyperVGuestInactive $_) })
    $unreviewed = @($active | Where-Object { [guid] $_.Id -notin $ReviewedIds })
    if ($unreviewed.Count) {
        $names = ($unreviewed | ForEach-Object { Format-HyperVGuest $_ }) -join '; '
        throw ('Unreviewed Hyper-V guests are active. Refresh and review the group. ' + $names)
    }
    $blocked = @($active | Where-Object { [string] $_.State -ne 'Running' })
    if ($blocked.Count) {
        $names = ($blocked | ForEach-Object { Format-HyperVGuest $_ }) -join '; '
        throw ('These Hyper-V guests cannot receive a normal shutdown in their current state. ' + $names)
    }
}

function Confirm-HyperVShutdown([string] $Token) {
    $reviewed = @(Read-HyperVShutdownToken -Token $Token)
    $inventory = Get-LocalHyperVInventory
    Assert-HyperVShutdownScope -Inventory $inventory -ReviewedIds $reviewed
    New-HyperVShutdownRow -Inventory $inventory -ReviewedIds $reviewed -OriginalToken $Token
}

function Stop-HyperVShutdown([string] $Token) {
    $reviewed = @(Read-HyperVShutdownToken -Token $Token)
    $inventory = Get-LocalHyperVInventory
    Assert-HyperVShutdownScope -Inventory $inventory -ReviewedIds $reviewed

    $attempted = @{}
    $names = @{}
    $errors = @{}
    $interruption = ''
    foreach ($id in $reviewed) {
        try {
            # Recheck the whole local scope before every guest request.
            $inventory = Get-LocalHyperVInventory
            Assert-HyperVShutdownScope -Inventory $inventory -ReviewedIds $reviewed
        }
        catch {
            $interruption = $_.Exception.Message
            break
        }

        if (!$inventory.ById.ContainsKey($id)) { continue }
        $vm = $inventory.ById[$id]
        $names[$id] = $vm.Name
        if (Test-HyperVGuestInactive $vm) { continue }

        $attempted[$id] = $true
        try { Stop-VM -VM $vm -Confirm:$false -ErrorAction Stop | Out-Null }
        catch { $errors[$id] = $_.Exception.Message }
    }

    try { $inventory = Get-LocalHyperVInventory }
    catch {
        $requested = @($attempted.Keys | ForEach-Object { $names[$_] })
        $description = 'Hyper-V guest shutdown could not be verified. ' + $_.Exception.Message
        if ($requested.Count) { $description += ' Shutdown was attempted for: ' + ($requested -join ', ') + '.' }
        return $description
    }

    $inactiveCount = 0
    $outcomes = foreach ($id in $reviewed) {
        $name = if ($names.ContainsKey($id)) { $names[$id] } else { $id.ToString('D') }
        $detail = 'no longer registered; shutdown could not be verified'
        if ($inventory.ById.ContainsKey($id)) {
            $vm = $inventory.ById[$id]
            $name = $vm.Name
            $state = [string] $vm.State
            if (Test-HyperVGuestInactive $vm) {
                $inactiveCount++
                $detail = if ($attempted.ContainsKey($id)) { "$state verified" } else { "already inactive ($state)" }
            }
            else { $detail = "$state; shutdown not confirmed" }
        }
        if ($errors.ContainsKey($id)) { $detail += '. ' + $errors[$id] }
        '{0}: {1}.' -f $name, $detail
    }

    $unreviewed = @($inventory.Machines | Where-Object { !(Test-HyperVGuestInactive $_) -and [guid] $_.Id -notin $reviewed })
    $summary = if ($inactiveCount -eq $reviewed.Count -and !$interruption -and !$unreviewed.Count) {
        'All reviewed Hyper-V guests are inactive.'
    }
    else { 'Hyper-V guest shutdown was only partly verified.' }
    if ($interruption) { $summary += ' ' + $interruption }
    if ($unreviewed.Count) {
        $names = ($unreviewed | ForEach-Object { Format-HyperVGuest $_ }) -join '; '
        $summary += ' Unreviewed guests remain active: ' + $names + '.'
    }
    (@($summary) + @($outcomes)) -join [Environment]::NewLine
}
