#Requires -RunAsAdministrator
[CmdletBinding()]
param(
    [string] $ServiceName = 'HomeDashboard',
    [int] $Port = 5124,
    [int] $TailscaleHttpsPort = 8443
)

$ErrorActionPreference = 'Stop'

if (Get-Service -Name $ServiceName -ErrorAction SilentlyContinue) {
    Stop-Service $ServiceName -ErrorAction SilentlyContinue
    sc.exe delete $ServiceName | Out-Null
}
Get-NetFirewallRule -DisplayName "$ServiceName (TCP $Port)" -ErrorAction SilentlyContinue | Remove-NetFirewallRule
Get-NetFirewallRule -DisplayName "$ServiceName Tuya plugs (UDP 6666-6667)" -ErrorAction SilentlyContinue | Remove-NetFirewallRule
if (Get-Command tailscale -ErrorAction SilentlyContinue) {
    # Fails when nothing is served on that port; that is fine.
    try { tailscale serve --https=$TailscaleHttpsPort off 2>$null } catch { }
}
Write-Host "Removed '$ServiceName'. The data folder (reminders) was kept." -ForegroundColor Green
