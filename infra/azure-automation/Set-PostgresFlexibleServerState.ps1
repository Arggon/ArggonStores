




















param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Start', 'Stop')]
    [string] $Action,

    [Parameter(Mandatory = $true)]
    [string] $ResourceGroupName,

    [Parameter(Mandatory = $true)]
    [string] $ServerName,

    
    [string] $SubscriptionId = '',

    
    [int] $StopWindowStartHour = 22,
    [int] $StopWindowEndHour = 9,
    [string] $TimeZoneId = 'America/Argentina/Buenos_Aires',

    [switch] $Force
)

$ErrorActionPreference = 'Stop'
$ApiVersion = '2024-08-01'

function Get-LocalNow {
    
    foreach ($id in @($TimeZoneId, 'Argentina Standard Time')) {
        try {
            $tz = [System.TimeZoneInfo]::FindSystemTimeZoneById($id)
            return [System.TimeZoneInfo]::ConvertTimeFromUtc([DateTime]::UtcNow, $tz)
        } catch { }
    }
    return [DateTime]::UtcNow.AddHours(-3)
}

$now = Get-LocalNow
Write-Output ("{0} requested for {1}/{2} at {3:yyyy-MM-dd HH:mm} (ART)" -f $Action, $ResourceGroupName, $ServerName, $now)

if ($Action -eq 'Stop' -and -not $Force) {
    
    $inWindow = if ($StopWindowStartHour -lt $StopWindowEndHour) {
        $now.Hour -ge $StopWindowStartHour -and $now.Hour -lt $StopWindowEndHour
    } else {
        $now.Hour -ge $StopWindowStartHour -or $now.Hour -lt $StopWindowEndHour
    }
    if (-not $inWindow) {
        Write-Output ("Outside the stop window {0:00}:00-{1:00}:00; not stopping during business hours (use -Force to override)." -f $StopWindowStartHour, $StopWindowEndHour)
        return
    }
}

Disable-AzContextAutosave -Scope Process | Out-Null
Connect-AzAccount -Identity | Out-Null
if ($SubscriptionId) { Set-AzContext -SubscriptionId $SubscriptionId | Out-Null }
$sub = (Get-AzContext).Subscription.Id
$path = "/subscriptions/$sub/resourceGroups/$ResourceGroupName/providers/Microsoft.DBforPostgreSQL/flexibleServers/$ServerName"

function Get-State {
    $r = Invoke-AzRestMethod -Method GET -Path "$path`?api-version=$ApiVersion"
    if ($r.StatusCode -ne 200) { throw "GET $ServerName failed: HTTP $($r.StatusCode) $($r.Content)" }
    return ($r.Content | ConvertFrom-Json).properties.state
}

$state = Get-State
for ($i = 0; $i -lt 30 -and $state -notin @('Ready', 'Stopped'); $i++) {
    Write-Output "Server is '$state'; waiting 30s..."
    Start-Sleep -Seconds 30
    $state = Get-State
}
Write-Output "Current state: $state"

$target = if ($Action -eq 'Stop') { 'Stopped' } else { 'Ready' }
if ($state -eq $target) {
    Write-Output "Already $target; nothing to do."
    return
}
if ($state -notin @('Ready', 'Stopped')) {
    throw "Unexpected state '$state' for $ServerName after waiting."
}

$verb = $Action.ToLowerInvariant()
$r = Invoke-AzRestMethod -Method POST -Path "$path/$verb`?api-version=$ApiVersion"
if ($r.StatusCode -notin @(200, 202)) { throw "POST $verb failed: HTTP $($r.StatusCode) $($r.Content)" }


for ($i = 0; $i -lt 40; $i++) {
    Start-Sleep -Seconds 30
    $state = Get-State
    if ($state -eq $target) { break }
}
Write-Output "$ServerName -> $state"
if ($state -ne $target) { throw "Timed out waiting for $target (last state '$state')." }
