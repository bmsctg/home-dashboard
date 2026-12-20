<#
.SYNOPSIS
    Stores the names and local keys of your Tuya smart plugs for the dashboard, without putting them in any file
    that is shared or committed.

.DESCRIPTION
    Listens on the network for Tuya plugs (they announce themselves every few seconds), then asks for a name and the
    local key of each one. The keys are typed hidden, or read from a tinytuya devices.json file.

    Where they are stored:
    - Default: in the HomeDashboard service's own settings (registry, readable by admins only), then the service is
      restarted. Run from PowerShell opened with "Run as administrator".
    - With -UserSecrets: in your .NET user secrets, for running the dashboard from source (run-local.ps1).

.EXAMPLE
    .\set-plug-keys.ps1                                   # installed service, type the keys
    .\set-plug-keys.ps1 -DevicesJson C:\tinytuya\devices.json
    .\set-plug-keys.ps1 -UserSecrets                      # for run-local.ps1
#>
[CmdletBinding()]
param(
    [string] $DevicesJson,
    [switch] $UserSecrets,
    [string] $ServiceName = 'HomeDashboard',
    [int] $ListenSeconds = 8
)

$ErrorActionPreference = 'Stop'

function Find-TuyaDevice([int] $seconds) {
    # Tuya devices broadcast {"ip","gwId","version",...} on UDP 6666 (plain) and 6667 (AES with a published key).
    $md5 = [Security.Cryptography.MD5]::Create()
    $aes = [Security.Cryptography.Aes]::Create()
    $aes.Mode = 'ECB'
    $aes.Padding = 'PKCS7'
    $aes.Key = $md5.ComputeHash([Text.Encoding]::ASCII.GetBytes('yGAdlopoPVldABfn'))

    $clients = foreach ($port in 6666, 6667) {
        $udp = New-Object Net.Sockets.UdpClient
        $udp.ExclusiveAddressUse = $false
        $udp.Client.SetSocketOption('Socket', 'ReuseAddress', $true)
        $udp.Client.Bind((New-Object Net.IPEndPoint([Net.IPAddress]::Any, $port)))
        $udp.Client.ReceiveTimeout = 300
        $udp
    }

    $found = @{}
    $end = (Get-Date).AddSeconds($seconds)
    try {
        while ((Get-Date) -lt $end) {
            foreach ($udp in $clients) {
                try {
                    $from = New-Object Net.IPEndPoint([Net.IPAddress]::Any, 0)
                    $bytes = $udp.Receive([ref] $from)
                } catch { continue }
                if ($bytes.Length -lt 28) { continue }
                $body = $bytes[20..($bytes.Length - 9)]
                $text = $null
                try { $text = [Text.Encoding]::UTF8.GetString($aes.CreateDecryptor().TransformFinalBlock($body, 0, $body.Length)) } catch { }
                if (-not $text) { $text = [Text.Encoding]::UTF8.GetString($body) }
                try { $info = $text.Substring($text.IndexOf('{')) | ConvertFrom-Json } catch { continue }
                if ($info.gwId -and -not $found.ContainsKey($info.gwId)) {
                    $found[$info.gwId] = [pscustomobject]@{ Id = $info.gwId; Ip = $info.ip; Version = $info.version }
                }
            }
        }
    } finally {
        $clients | ForEach-Object { $_.Close() }
    }
    return $found.Values | Sort-Object Ip
}

function ConvertTo-PlainText([Security.SecureString] $secure) {
    $ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr) }
}

if (-not $UserSecrets) {
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Run this from PowerShell opened with "Run as administrator" (or add -UserSecrets when running from source).'
    }
    if (-not (Get-Service -Name $ServiceName -ErrorAction SilentlyContinue)) {
        throw "Service '$ServiceName' is not installed here. Install the dashboard first, or add -UserSecrets."
    }
}

$known = @{}
if ($DevicesJson) {
    foreach ($d in (Get-Content $DevicesJson -Raw -Encoding UTF8 | ConvertFrom-Json)) {
        if ($d.id -and $d.key) { $known[$d.id] = $d }
    }
    Write-Host "Read $($known.Count) devices with keys from $DevicesJson."
}

Write-Host "Looking for Tuya plugs on the network for $ListenSeconds seconds..."
$devices = @(Find-TuyaDevice $ListenSeconds)
if ($devices.Count -eq 0) {
    throw 'No Tuya devices answered. Check that the plugs are powered and on the same network as this PC.'
}

$plugs = @()
foreach ($device in $devices) {
    Write-Host ''
    Write-Host "Found $($device.Ip)  id $($device.Id)  protocol $($device.Version)" -ForegroundColor Cyan
    $entry = $known[$device.Id]
    $defaultName = if ($entry -and $entry.name) { $entry.name } else { '' }
    $prompt = if ($defaultName) { "Name on the dashboard [$defaultName] (type - to skip)" } else { 'Name on the dashboard (empty to skip)' }
    $name = Read-Host $prompt
    if ($name -eq '-') { continue }
    if (-not $name) { $name = $defaultName }
    if (-not $name) { continue }

    if ($entry) {
        $key = $entry.key
        Write-Host 'Using the local key from devices.json.'
    } else {
        $key = ConvertTo-PlainText (Read-Host 'Local key (hidden)' -AsSecureString)
    }
    if ($key.Length -ne 16) { Write-Warning "That key has $($key.Length) characters; Tuya local keys have 16. The plug will show 'wrong key' if it is not right." }

    $plugs += [pscustomobject]@{ Name = $name.Trim(); Id = $device.Id; LocalKey = $key; Ip = $device.Ip; Version = $device.Version }
}

if ($plugs.Count -eq 0) { Write-Host 'No plugs chosen; nothing changed.'; return }

if ($UserSecrets) {
    $file = Join-Path $env:APPDATA 'Microsoft\UserSecrets\home-dashboard\secrets.json'
    New-Item -ItemType Directory -Force -Path (Split-Path $file) | Out-Null
    $secrets = [ordered]@{}
    if (Test-Path $file) {
        (Get-Content $file -Raw -Encoding UTF8 | ConvertFrom-Json).PSObject.Properties |
            Where-Object { $_.Name -notlike 'Plugs:Devices:*' } |
            ForEach-Object { $secrets[$_.Name] = $_.Value }
    }
    for ($i = 0; $i -lt $plugs.Count; $i++) {
        $secrets["Plugs:Devices:${i}:Name"] = $plugs[$i].Name
        $secrets["Plugs:Devices:${i}:Id"] = $plugs[$i].Id
        $secrets["Plugs:Devices:${i}:LocalKey"] = $plugs[$i].LocalKey
        $secrets["Plugs:Devices:${i}:Ip"] = $plugs[$i].Ip
        $secrets["Plugs:Devices:${i}:Version"] = $plugs[$i].Version
    }
    [IO.File]::WriteAllText($file, ($secrets | ConvertTo-Json), (New-Object Text.UTF8Encoding($false)))
    Write-Host ''
    Write-Host "Saved $($plugs.Count) plugs to your user secrets. Restart run-local.ps1 to use them." -ForegroundColor Green
} else {
    $keyPath = "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName"
    $environment = @((Get-ItemProperty $keyPath -ErrorAction SilentlyContinue).Environment | Where-Object { $_ -and $_ -notlike 'HOMEDASH_Plugs__Devices__*' })
    for ($i = 0; $i -lt $plugs.Count; $i++) {
        $environment += "HOMEDASH_Plugs__Devices__${i}__Name=$($plugs[$i].Name)"
        $environment += "HOMEDASH_Plugs__Devices__${i}__Id=$($plugs[$i].Id)"
        $environment += "HOMEDASH_Plugs__Devices__${i}__LocalKey=$($plugs[$i].LocalKey)"
        $environment += "HOMEDASH_Plugs__Devices__${i}__Ip=$($plugs[$i].Ip)"
        $environment += "HOMEDASH_Plugs__Devices__${i}__Version=$($plugs[$i].Version)"
    }

    # Let the plugs' announcements reach the service, so it follows them when the router changes their address.
    $ruleName = "$ServiceName Tuya plugs (UDP 6666-6667)"
    Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue | Remove-NetFirewallRule
    New-NetFirewallRule -DisplayName $ruleName -Direction Inbound -Protocol UDP -LocalPort 6666, 6667 -Action Allow `
        -Profile Private -RemoteAddress LocalSubnet | Out-Null
    Set-ItemProperty -Path $keyPath -Name Environment -Type MultiString -Value $environment
    if ((Get-Service $ServiceName).Status -eq 'Running') { Restart-Service $ServiceName }
    Write-Host ''
    Write-Host "Saved $($plugs.Count) plugs to the $ServiceName service and restarted it." -ForegroundColor Green
}
