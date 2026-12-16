<#
.SYNOPSIS
    Checks a running dashboard: health, and the status of every tile.
#>
param([string] $BaseUrl = 'http://127.0.0.1:5124')

$ErrorActionPreference = 'Stop'
Write-Host "healthz: $(Invoke-RestMethod "$BaseUrl/healthz")"
Invoke-RestMethod "$BaseUrl/api/widgets" |
    Select-Object key, status, @{ n = 'updated'; e = { $_.updatedAt } }, message |
    Format-Table -AutoSize
