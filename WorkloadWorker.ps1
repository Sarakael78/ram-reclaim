[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^RamReclaim-[a-f0-9]{32}$')]
    [string] $PipeName
)

$ErrorActionPreference = 'Stop'
$user = [Security.Principal.WindowsIdentity]::GetCurrent()
try {
    $principal = [Security.Principal.WindowsPrincipal]::new($user)
    if ($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'The workload worker requires standard Windows permissions.'
    }
}
finally { $user.Dispose() }

$encoding = [Text.UTF8Encoding]::new($false)
$pipe = [IO.Pipes.NamedPipeServerStream]::new(
    $PipeName, [IO.Pipes.PipeDirection]::InOut, 1,
    [IO.Pipes.PipeTransmissionMode]::Byte, [IO.Pipes.PipeOptions]::Asynchronous)
try {
    if (!$pipe.WaitForConnectionAsync().Wait(20000)) { return }
    $reader = [IO.StreamReader]::new($pipe, $encoding, $false, 1024, $true)
    try { $line = $reader.ReadLine() }
    finally { $reader.Dispose() }

    if (!$line -or $line.Length -gt 8192) { throw 'Invalid workload request.' }
    $request = $line | ConvertFrom-Json
    $arguments = @{ Action = [string] $request.Action }
    if ($arguments.Action -cnotin @('List', 'Stop', 'Start')) {
        throw 'Unsupported workload action.'
    }
    if ($arguments.Action -cne 'List') {
        if (!$request.Key -or !$request.Token) { throw 'The workload identity is missing.' }
        $arguments.Key = [string] $request.Key
        $arguments.Token = [string] $request.Token
    }

    $provider = Join-Path $PSScriptRoot 'Workloads.ps1'
    $response = & $provider @arguments | Out-String
    $bytes = $encoding.GetBytes($response)
    $pipe.Write($bytes, 0, $bytes.Length)
    $pipe.Flush()
}
finally { $pipe.Dispose() }
