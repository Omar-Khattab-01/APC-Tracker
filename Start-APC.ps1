#requires -Version 5.1
<#
.SYNOPSIS
Collect GTFS-Realtime vehicle occupancy on this computer and open a Chrome dashboard.
.EXAMPLE
.\Start-APC.ps1
.EXAMPLE
.\Start-APC.ps1 -FeedUrl 'https://city.example/test/vehiclepositions.pb' -IntervalSeconds 30
#>
[CmdletBinding()]
param(
    [string]$FeedUrl,
    [ValidateRange(0,3600)][int]$IntervalSeconds = 0,
    [ValidateRange(5,300)][int]$TimeoutSeconds = 30,
    [string]$DataDirectory,
    [string]$ChromePath,
    [switch]$NoBrowser,
    [switch]$NoRawSnapshots,
    [switch]$UseDefaultCredentials
)
$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'This launcher requires Windows 10/11 with Windows PowerShell 5.1 or PowerShell 7.' }
# Resolve script-local paths after parameter binding. Windows PowerShell may
# expose an empty PSScriptRoot while evaluating a parameter default expression.
$scriptDirectory = $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($scriptDirectory) -and $PSCommandPath) {
    $scriptDirectory = [System.IO.Path]::GetDirectoryName($PSCommandPath)
}
if ([string]::IsNullOrWhiteSpace($scriptDirectory) -and $MyInvocation.MyCommand.Path) {
    $scriptDirectory = [System.IO.Path]::GetDirectoryName($MyInvocation.MyCommand.Path)
}
if ([string]::IsNullOrWhiteSpace($scriptDirectory)) {
    throw 'Cannot determine the collector folder. Run the saved Start-APC.ps1 file through Start-APC.cmd.'
}
if ([string]::IsNullOrWhiteSpace($DataDirectory)) {
    $DataDirectory = Join-Path -Path $scriptDirectory -ChildPath 'data'
}
$DataDirectory = [System.IO.Path]::GetFullPath($DataDirectory)
[System.IO.Directory]::CreateDirectory($DataDirectory) | Out-Null
$lock = $null
$collector = $null
try {
    try { $lock = [System.IO.File]::Open((Join-Path $DataDirectory '.collector.lock'), 'OpenOrCreate', 'ReadWrite', 'None') }
    catch { throw 'Another collector is using this data folder, or the folder is not writable. Close that collector or use a different -DataDirectory.' }
    $configPath = Join-Path $DataDirectory 'settings.json'
    $config = $null
    if (Test-Path -LiteralPath $configPath) { $config = Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json }
    if (-not $FeedUrl -and $config) { $FeedUrl = [string]$config.feed_url }
    if (-not $FeedUrl) { $FeedUrl = Read-Host 'Paste the vehicle-position TEST feed URL (http or https)' }
    $FeedUrl = $FeedUrl.Trim()
    $uri = $null
    if (-not [Uri]::TryCreate($FeedUrl, [UriKind]::Absolute, [ref]$uri) -or $uri.Scheme -notin @('http','https') -or $uri.UserInfo) {
        throw 'Enter an http(s) URL. Username/password user-info in the URL is not supported.'
    }
    if ($IntervalSeconds -eq 0) {
        $IntervalSeconds = 30
        if ($config -and $config.interval_seconds) { $IntervalSeconds = [int]$config.interval_seconds }
    }
    if ($IntervalSeconds -lt 5 -or $IntervalSeconds -gt 3600) { throw 'Polling interval must be 5 to 3600 seconds.' }
    $settings = [ordered]@{ feed_url = $FeedUrl; interval_seconds = $IntervalSeconds }
    $tempConfig = $configPath + '.tmp'
    $settings | ConvertTo-Json | Set-Content -LiteralPath $tempConfig -Encoding UTF8
    Move-Item -LiteralPath $tempConfig -Destination $configPath -Force
    # Keep TLS certificate validation enabled. Enable TLS 1.2 for older .NET defaults.
    [System.Net.ServicePointManager]::SecurityProtocol = [System.Net.ServicePointManager]::SecurityProtocol -bor [System.Net.SecurityProtocolType]::Tls12
    if (-not ('CityApc.Collector' -as [type])) {
        $source = Join-Path $scriptDirectory 'ApcCore.cs'
        if ($PSVersionTable.PSEdition -eq 'Desktop') {
            Add-Type -Path $source -ReferencedAssemblies @('System.dll','System.Core.dll','System.IO.Compression.dll','System.Net.Http.dll')
        } else { Add-Type -Path $source }
    }
    $collector = New-Object CityApc.Collector -ArgumentList @($FeedUrl, $DataDirectory, $scriptDirectory, $IntervalSeconds, $TimeoutSeconds, [bool]$UseDefaultCredentials, (-not [bool]$NoRawSnapshots))
    $collector.Start()
    Write-Host ''
    Write-Host 'APC Tracker is running. Keep this PowerShell window open.' -ForegroundColor Cyan
    Write-Host ('Dashboard: ' + $collector.DashboardUrl)
    Write-Host ('Local history: ' + (Join-Path $DataDirectory 'apc-history.sqlite'))
    Write-Host 'Press Ctrl+C here to stop. Closing Chrome does not stop collection.'
    Write-Host 'The dashboard date filter uses UTC; observation times also show local time.'
    if (-not $NoBrowser) {
        if (-not $ChromePath) {
            $candidates = @()
            foreach ($root in @($env:ProgramFiles, ${env:ProgramFiles(x86)}, $env:LOCALAPPDATA)) {
                if ($root) { $candidates += Join-Path $root 'Google\Chrome\Application\chrome.exe' }
            }
            $ChromePath = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
            if (-not $ChromePath) {
                $command = Get-Command chrome.exe -ErrorAction SilentlyContinue
                if ($command) { $ChromePath = $command.Source }
            }
        }
        if ($ChromePath -and (Test-Path -LiteralPath $ChromePath)) {
            try { Start-Process -FilePath $ChromePath -ArgumentList @('--new-window', $collector.DashboardUrl) | Out-Null }
            catch { Write-Warning 'Chrome did not open. Paste the dashboard address above into Chrome.' }
        } else { Write-Warning 'Chrome was not found. Open the dashboard address above in Chrome, or use -ChromePath.' }
    }
    $lastError = ''
    while ($true) {
        Start-Sleep -Seconds 2
        $status = $collector.StatusJson() | ConvertFrom-Json
        if ($status.last_error -and $status.last_error -ne $lastError) { Write-Warning $status.last_error }
        if (-not $status.last_error -and $lastError) { Write-Host 'Feed connection restored.' -ForegroundColor Cyan }
        $lastError = [string]$status.last_error
    }
} finally {
    if ($collector) { $collector.Dispose() }
    if ($lock) { $lock.Dispose() }
}
