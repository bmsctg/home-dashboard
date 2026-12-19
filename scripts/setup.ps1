<#
.SYNOPSIS
    One-command install or update of the home dashboard on a Windows PC that has nothing installed.

.DESCRIPTION
    Run it from PowerShell opened with "Run as administrator":

        Set-ExecutionPolicy Bypass -Scope Process -Force; irm https://raw.githubusercontent.com/bmsctg/home-dashboard/main/scripts/setup.ps1 | iex

    First run:
    - Downloads the latest code from GitHub (no git needed) and the .NET SDK (into C:\HomeDashboardSetup, not system-wide).
    - Asks for the address used for waste collection dates (kept in the service's settings, never in the code).
    - Offers to download the Madinah adhan recordings, set the network to Private (so the TV can connect),
      keep the PC awake, and publish it on your tailnet if Tailscale is installed.
    - Installs and starts the HomeDashboard Windows service (scripts\install-service.ps1).

    Later runs update to the latest code: the previous version is kept in C:\Services\HomeDashboard.previous and is
    put back automatically if the new one does not start. Reminders and settings are kept.
#>
& {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'   # Invoke-WebRequest is very slow with the progress bar in PowerShell 5.1.
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

    $repoZip = 'https://github.com/bmsctg/home-dashboard/archive/refs/heads/main.zip'
    $workDir = 'C:\HomeDashboardSetup'
    $installDir = 'C:\Services\HomeDashboard'
    $dataDir = 'C:\ProgramData\HomeDashboard'
    $serviceName = 'HomeDashboard'
    $port = 5124

    function Read-YesNo([string] $question, [bool] $default = $true) {
        $hint = if ($default) { '[Y/n]' } else { '[y/N]' }
        $answer = Read-Host "$question $hint"
        if ([string]::IsNullOrWhiteSpace($answer)) { return $default }
        return $answer.Trim().ToLowerInvariant().StartsWith('y')
    }

    function Write-Step([string] $text) { Write-Host ''; Write-Host "== $text" -ForegroundColor Cyan }

    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        Write-Host 'Please open PowerShell with "Run as administrator" and run the command again.' -ForegroundColor Red
        return
    }
    if (-not [Environment]::Is64BitOperatingSystem) {
        Write-Host 'This PC runs 32-bit Windows; the dashboard needs 64-bit Windows.' -ForegroundColor Red
        return
    }

    $existing = Get-Service -Name $serviceName -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force -Path $workDir | Out-Null

    # 1. Latest code
    Write-Step 'Downloading the latest code from GitHub'
    $zip = Join-Path $workDir 'source.zip'
    $sourceRoot = Join-Path $workDir 'source'
    Invoke-WebRequest $repoZip -OutFile $zip -UseBasicParsing
    if (Test-Path $sourceRoot) { Remove-Item $sourceRoot -Recurse -Force }
    Expand-Archive $zip -DestinationPath $sourceRoot
    $repo = (Get-ChildItem $sourceRoot -Directory | Select-Object -First 1).FullName

    # 2. .NET SDK, private to this folder
    $dotnetDir = Join-Path $workDir 'dotnet'
    $sdkMajor = ((Get-Content (Join-Path $repo 'global.json') -Raw | ConvertFrom-Json).sdk.version -split '\.')[0]
    $haveSdk = (Test-Path (Join-Path $dotnetDir 'dotnet.exe')) -and
        ((& (Join-Path $dotnetDir 'dotnet.exe') --list-sdks) -match "^$sdkMajor\.")
    if (-not $haveSdk) {
        Write-Step ".NET $sdkMajor SDK (download about 250 MB, a few minutes)"
        $installer = Join-Path $workDir 'dotnet-install.ps1'
        Invoke-WebRequest 'https://dot.net/v1/dotnet-install.ps1' -OutFile $installer -UseBasicParsing
        & $installer -Channel "$sdkMajor.0" -InstallDir $dotnetDir -NoPath
    }
    $env:PATH = "$dotnetDir;$env:PATH"
    $env:DOTNET_ROOT = $dotnetDir
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_NOLOGO = '1'

    if ($existing) {
        # 3a. Update: build next to the running service, then swap with a backup and roll back if it does not start.
        Write-Step 'Building the new version (a few minutes on an older PC)'
        $staging = Join-Path $workDir 'publish'
        if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
        dotnet publish (Join-Path $repo 'src\HomeDashboard\HomeDashboard.csproj') -c Release -r win-x64 --self-contained `
            -p:PublishSingleFile=true -o $staging
        if ($LASTEXITCODE -ne 0) { throw 'Build failed; the running dashboard was not changed.' }
        if (Test-Path (Join-Path $staging 'data')) { Remove-Item (Join-Path $staging 'data') -Recurse -Force }

        Write-Step 'Replacing the running version'
        $backup = "$installDir.previous"
        Stop-Service $serviceName
        $exe = Join-Path $installDir 'HomeDashboard.exe'
        foreach ($i in 1..30) {
            if (-not (Get-Process -Name HomeDashboard -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe })) { break }
            Start-Sleep -Seconds 1
        }
        robocopy $installDir $backup /MIR /R:3 /W:2 /NFL /NDL /NJH /NJS /NP | Out-Null
        robocopy $staging $installDir /E /R:10 /W:3 /NFL /NDL /NJH /NJS /NP | Out-Null
        $copied = $LASTEXITCODE -lt 8
        $healthy = $false
        if ($copied) {
            Start-Service $serviceName
            foreach ($i in 1..30) {
                try { Invoke-RestMethod "http://127.0.0.1:$port/healthz" | Out-Null; $healthy = $true; break } catch { Start-Sleep -Seconds 1 }
            }
        }
        if (-not $healthy) {
            Write-Host 'The new version did not start; putting the previous one back.' -ForegroundColor Yellow
            Stop-Service $serviceName -ErrorAction SilentlyContinue
            Start-Sleep -Seconds 3
            robocopy $backup $installDir /MIR /R:10 /W:3 /NFL /NDL /NJH /NJS /NP | Out-Null
            Start-Service $serviceName
            throw 'Update failed and was rolled back. Check Event Viewer > Application, source HomeDashboard.'
        }
        Write-Host ''
        Write-Host 'Updated to the latest version. Refresh the dashboard pages.' -ForegroundColor Green
        return
    }

    # 3b. First install
    Write-Step 'Settings'
    Write-Host 'Waste collection dates come from SRV. Leave the address empty to skip the waste tile.'
    $wasteAddress = Read-Host 'Street and number (for example: Storgatan 1)'
    $wasteCity = ''
    if ($wasteAddress) { $wasteCity = Read-Host 'Town (for example: Tungelsta)' }

    $downloadAdhan = Read-YesNo 'Download the Masjid an-Nabawi (Madinah) adhan recordings from archive.org?'

    $publicNets = @(Get-NetConnectionProfile -ErrorAction SilentlyContinue | Where-Object NetworkCategory -eq 'Public')
    $makePrivate = $false
    if ($publicNets.Count -gt 0) {
        $names = ($publicNets | ForEach-Object Name) -join ', '
        Write-Host "The network '$names' is set to Public, so TVs and tablets at home cannot connect."
        $makePrivate = Read-YesNo 'Set it to Private? (Choose yes for your home network only)'
    }

    $keepAwake = Read-YesNo 'Keep this PC awake when plugged in (recommended for a dashboard server)?'

    $tailscale = Get-Command tailscale -ErrorAction SilentlyContinue
    if (-not $tailscale -and (Test-Path 'C:\Program Files\Tailscale\tailscale.exe')) { $tailscale = 'C:\Program Files\Tailscale\tailscale.exe' }
    $useTailscale = $false
    if ($tailscale) { $useTailscale = Read-YesNo 'Tailscale is installed. Make the dashboard reachable from your phone over Tailscale?' }

    if ($makePrivate) { $publicNets | Set-NetConnectionProfile -NetworkCategory Private }
    if ($keepAwake) {
        powercfg /change standby-timeout-ac 0
        powercfg /change hibernate-timeout-ac 0
    }
    if ($useTailscale -and -not (Get-Command tailscale -ErrorAction SilentlyContinue)) {
        $env:PATH = "C:\Program Files\Tailscale;$env:PATH"
    }

    Write-Step 'Building and installing the service (a few minutes on an older PC)'
    $installArgs = @{ InstallDir = $installDir; DataDir = $dataDir; ServiceName = $serviceName; Port = $port }
    if ($wasteAddress) { $installArgs.WasteAddress = $wasteAddress.Trim() }
    if ($wasteCity) { $installArgs.WasteCity = $wasteCity.Trim() }
    if ($useTailscale) { $installArgs.TailscaleServe = $true }
    & (Join-Path $repo 'scripts\install-service.ps1') @installArgs

    if ($downloadAdhan) {
        Write-Step 'Downloading the adhan recordings'
        $recordings = @{
            'adhan.m4a'      = 'https://archive.org/download/MadinahAzanByFaisalNoman/1stAug2009MadinahIshaAzanByFaisalNoman_512kb.mp4'
            'adhan-fajr.m4a' = 'https://archive.org/download/MadinahFajrAzan/MadinahFajrAzanBySheikhFaisalNuman_512kb.mp4'
        }
        foreach ($name in $recordings.Keys) {
            try { Invoke-WebRequest $recordings[$name] -OutFile (Join-Path $dataDir $name) -UseBasicParsing }
            catch { Write-Warning "Could not download $name ($($_.Exception.Message)). The dashboard works without it." }
        }
    }

    Write-Host ''
    Write-Host 'Done. To update later, run the same command again.' -ForegroundColor Green
}
