<#
.SYNOPSIS
    Runs the dashboard in the console for trying it out. Put secrets in user secrets, not appsettings.json:
      dotnet user-secrets --project src/HomeDashboard set "Calendar:Feeds:Outlook:Url" "https://..."
#>
$repoRoot = Split-Path -Parent $PSScriptRoot
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project "$repoRoot\src\HomeDashboard\HomeDashboard.csproj"
