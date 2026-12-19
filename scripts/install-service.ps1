#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Publishes HomeDashboard and installs it as a Windows service.

.DESCRIPTION
    - Publishes a self-contained single-file build to -InstallDir (skip with -SkipPublish when you copied a build there).
    - Runs as NT AUTHORITY\LocalService. Reminders live in -DataDir, writable only by that account and admins.
    - Secrets (calendar ICS URLs, the home address for waste collection) go into the service's own environment (registry), not appsettings.json.
    - Opens the port in Windows Firewall for the Private profile, LAN and Tailscale addresses only, so the TV can reach it.
    - Optionally publishes it to your tailnet with 'tailscale serve' (tailnet only, never Funnel).
    - Works in Windows PowerShell 5.1 and PowerShell 7.

.EXAMPLE
    .\install-service.ps1 -OutlookIcsUrl 'https://outlook.office365.com/owa/calendar/.../reachcalendar.ics' `
                          -GoogleIcsUrl 'https://calendar.google.com/calendar/ical/.../basic.ics' -TailscaleServe
#>
[CmdletBinding()]
param(
    [string] $InstallDir = 'C:\Services\HomeDashboard',
    [string] $DataDir = 'C:\ProgramData\HomeDashboard',
    [string] $ServiceName = 'HomeDashboard',
    [int] $Port = 5124,
    [string] $OutlookIcsUrl,
    [string] $GoogleIcsUrl,
    [string] $WasteAddress,
    [string] $WasteCity,
    [switch] $TailscaleServe,
    [int] $TailscaleHttpsPort = 8443,
    [switch] $SkipPublish
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot

if (Get-Service -Name $ServiceName -ErrorAction SilentlyContinue) {
    throw "Service '$ServiceName' already exists. Run uninstall-service.ps1 first."
}

# 1. Build
if (-not $SkipPublish) {
    dotnet publish "$repoRoot\src\HomeDashboard\HomeDashboard.csproj" -c Release -r win-x64 --self-contained `
        -p:PublishSingleFile=true -o $InstallDir
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
}
$exe = Join-Path $InstallDir 'HomeDashboard.exe'
if (-not (Test-Path $exe)) { throw "$exe not found" }

# 2. Data folder (reminders.json): the service account may write, nobody else but admins and SYSTEM.
New-Item -ItemType Directory -Force -Path $DataDir | Out-Null
icacls $DataDir /inheritance:r /grant:r 'Administrators:(OI)(CI)F' 'SYSTEM:(OI)(CI)F' 'NT AUTHORITY\LocalService:(OI)(CI)M' | Out-Null

# 3. Service
sc.exe create $ServiceName binPath= "`"$exe`"" start= delayed-auto obj= 'NT AUTHORITY\LocalService' DisplayName= 'Home dashboard' | Out-Null
if ($LASTEXITCODE -ne 0) { throw "sc.exe create failed ($LASTEXITCODE)" }
sc.exe description $ServiceName 'Home dashboard: departures, calendar, weather, electricity, reminders.' | Out-Null

if (-not [System.Diagnostics.EventLog]::SourceExists('HomeDashboard')) {
    [System.Diagnostics.EventLog]::CreateEventSource('HomeDashboard', 'Application')
}

# Service-scoped environment variables (REG_MULTI_SZ). Only admins and SYSTEM can read this key.
$environment = @(
    "HOMEDASH_Storage__DataDirectory=$DataDir",
    "HOMEDASH_Kestrel__Endpoints__Http__Url=http://0.0.0.0:$Port"
)
if ($OutlookIcsUrl) { $environment += "HOMEDASH_Calendar__Feeds__Outlook__Url=$OutlookIcsUrl" }
if ($GoogleIcsUrl) { $environment += "HOMEDASH_Calendar__Feeds__Google__Url=$GoogleIcsUrl" }
if ($WasteAddress) { $environment += "HOMEDASH_Waste__Srv__Address=$WasteAddress" }
if ($WasteCity) { $environment += "HOMEDASH_Waste__Srv__City=$WasteCity" }
Set-ItemProperty -Path "HKLM:\SYSTEM\CurrentControlSet\Services\$ServiceName" -Name Environment -Type MultiString -Value $environment

sc.exe failure $ServiceName reset= 86400 actions= restart/5000/restart/5000/restart/60000 | Out-Null

# 4. Firewall: LAN (for the TV) and Tailscale only, Private network profile only.
$ruleName = "$ServiceName (TCP $Port)"
Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue | Remove-NetFirewallRule
New-NetFirewallRule -DisplayName $ruleName -Direction Inbound -Protocol TCP -LocalPort $Port -Action Allow `
    -Profile Private -RemoteAddress LocalSubnet, '100.64.0.0/10' | Out-Null

Start-Service $ServiceName
$health = $null
foreach ($attempt in 1..15) {
    try { $health = Invoke-RestMethod "http://127.0.0.1:$Port/healthz"; break } catch { Start-Sleep -Seconds 1 }
}
if (-not $health) { throw "Service started but /healthz did not answer. Check Event Viewer > Application, source HomeDashboard." }

# 5. Tailnet access (phones away from home). 'serve' is tailnet-only; never use 'funnel' for the dashboard.
if ($TailscaleServe) {
    tailscale serve --bg --https=$TailscaleHttpsPort "http://127.0.0.1:$Port"
    if ($LASTEXITCODE -ne 0) { Write-Warning 'tailscale serve failed; run it by hand (see README).' }
}

$lanIp = (Get-NetIPAddress -AddressFamily IPv4 -PrefixOrigin Dhcp, Manual -ErrorAction SilentlyContinue |
    Where-Object { $_.IPAddress -notlike '169.254.*' -and $_.IPAddress -notlike '100.*' } |
    Select-Object -First 1).IPAddress

Write-Host ''
Write-Host "Service '$ServiceName' is running." -ForegroundColor Green
Write-Host "  On this laptop: http://127.0.0.1:$Port/"
if ($lanIp) { Write-Host "  On the TV:      http://${lanIp}:$Port/?view=tv" }
if ($TailscaleServe) { Write-Host "  On your phone:  https://<laptop>.<tailnet>.ts.net:$TailscaleHttpsPort/ (see 'tailscale serve status')" }
