# GitLab MR helper for MedLink LIS — UTF-8 safe on PowerShell 5.1.
#
# Invoke-RestMethod -Body $string on PS 5.1 transcodes Cyrillic to '?'
# unless the JSON is sent as UTF-8 bytes with an explicit charset.
#
# Usage:
#   .\.cursor\scripts\gitlab-mr.ps1 -Create -Source ML-7040 -Target feedback `
#       -Title "ML-7040: ..." -DescriptionFile .\.cursor\tmp-mr-body.md
#   .\.cursor\scripts\gitlab-mr.ps1 -Update -Iid 1 -DescriptionFile .\.cursor\tmp-mr-body.md
#   .\.cursor\scripts\gitlab-mr.ps1 -Show -Iid 1
#
# Requires env GITLAB_TOKEN. Project defaults to it4med/laboratory/laboratory.
# Do not print the token.

[CmdletBinding()]
param(
    [switch]$Create,
    [switch]$Update,
    [switch]$Show,

    [string]$Project = "it4med/laboratory/laboratory",
    [string]$Source,
    [string]$Target = "feedback",
    [string]$Title,
    [string]$DescriptionFile,
    [string]$Description,
    [int]$Iid,
    [string]$Host_ = "https://gitlab.phrm.pro"
)

$ErrorActionPreference = "Stop"

if (-not $env:GITLAB_TOKEN) {
    throw "GITLAB_TOKEN is not set. Refusing to call the GitLab API."
}

$projectId = [uri]::EscapeDataString($Project)
$api = "$Host_/api/v4/projects/$projectId/merge_requests"
$headers = @{ "PRIVATE-TOKEN" = $env:GITLAB_TOKEN }

function Get-BodyText {
    if ($DescriptionFile) {
        if (-not (Test-Path -LiteralPath $DescriptionFile)) {
            throw "DescriptionFile not found: $DescriptionFile"
        }
        return [System.IO.File]::ReadAllText((Resolve-Path -LiteralPath $DescriptionFile), [System.Text.Encoding]::UTF8)
    }
    return $Description
}

function Send-Json {
    param(
        [string]$Method,
        [string]$Uri,
        [hashtable]$Payload
    )

    $json = $Payload | ConvertTo-Json -Depth 10 -Compress
    $tmp = Join-Path $env:TEMP ("gitlab-mr-" + [guid]::NewGuid().ToString("N") + ".json")
    [System.IO.File]::WriteAllText($tmp, $json, (New-Object System.Text.UTF8Encoding($false)))
    $bytes = [System.IO.File]::ReadAllBytes($tmp)

    try {
        return Invoke-RestMethod -Method $Method -Uri $Uri -Headers $headers -Body $bytes `
            -ContentType "application/json; charset=utf-8"
    }
    finally {
        Remove-Item -LiteralPath $tmp -ErrorAction SilentlyContinue
    }
}

function Assert-Utf8RoundTrip {
    param([Parameter(Mandatory)][string]$Iid)

    $mr = Invoke-RestMethod -Uri "$api/$Iid" -Headers $headers
    $text = "$($mr.title)`n$($mr.description)"

    if ($text -match '\?{3,}') {
        throw "MR !$Iid came back with '???' in its text - the description is garbled. Re-send as UTF-8 bytes."
    }

    return $mr
}

if ($Create) {
    if (-not $Source) { throw "-Source is required with -Create." }
    if (-not $Title) { $Title = $Source }

    $body = Get-BodyText
    $payload = @{
        source_branch        = $Source
        target_branch        = $Target
        title                = $Title
        description          = $body
        remove_source_branch = $false
        squash               = $false
    }

    $mr = Send-Json -Method "Post" -Uri $api -Payload $payload
    $mr = Assert-Utf8RoundTrip -Iid $mr.iid
    Write-Output "MR !$($mr.iid) -> $($mr.web_url)"
    return
}

if ($Update) {
    if (-not $Iid) { throw "-Iid is required with -Update." }

    $payload = @{}
    $body = Get-BodyText
    if ($null -ne $body) { $payload.description = $body }
    if ($Title) { $payload.title = $Title }
    if (-not $payload.Count) { throw "Nothing to update: pass -DescriptionFile, -Description or -Title." }

    $mr = Send-Json -Method "Put" -Uri "$api/$Iid" -Payload $payload
    $mr = Assert-Utf8RoundTrip -Iid $Iid
    Write-Output "MR !$($mr.iid) updated -> $($mr.web_url)"
    return
}

if ($Show) {
    if (-not $Iid) { throw "-Iid is required with -Show." }
    $mr = Invoke-RestMethod -Uri "$api/$Iid" -Headers $headers
    Write-Output "MR !$($mr.iid) [$($mr.state)] $($mr.source_branch) -> $($mr.target_branch)"
    Write-Output "url: $($mr.web_url)"
    Write-Output "has_conflicts: $($mr.has_conflicts)"
    Write-Output "--- description ---"
    Write-Output $mr.description
    return
}

throw "Nothing to do. Pass -Create, -Update or -Show."
