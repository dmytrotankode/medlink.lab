<#
.SYNOPSIS
  Формує catalog.json (каталог програм для підключення приладів) у каталозі Lab:InstallerDir.
.EXAMPLE
  .\make-installer-catalog.ps1 -Dir ..\..\artifacts\installers -Version 4.0.0
#>
param(
    [Parameter(Mandatory)][string]$Dir,
    [string]$Version = '4.0.0'
)
$ErrorActionPreference = 'Stop'
$items = @()
foreach ($f in Get-ChildItem $Dir -File | Where-Object { $_.Name -ne 'catalog.json' } | Sort-Object Name) {
    $isWin = $f.Name -like '*.exe'
    $isLin = $f.Name -like '*.deb' -or $f.Name -like '*.tar.gz'
    if (-not ($isWin -or $isLin)) { continue }
    $kind = if ($f.Name -like '*.tar.gz') { 'tar.gz' } else { $f.Extension.TrimStart('.') }
    $items += [ordered]@{
        id          = ($f.Name -replace '[^A-Za-z0-9]+', '-').Trim('-').ToLower()
        title       = if ($isWin) { 'Інсталятор для Windows' } elseif ($kind -eq 'deb') { 'Пакет .deb для Linux' } else { 'Архів зі скриптом встановлення для Linux' }
        platform    = if ($isWin) { 'Windows' } else { 'Linux' }
        kind        = $kind
        version     = $Version
        fileName    = $f.Name
        sha256      = (Get-FileHash $f.FullName -Algorithm SHA256).Hash.ToLower()
        notes       = if ($isWin) { 'Windows 10/11, Server 2016+; служба встановлюється автоматично' } else { 'Linux x64; запуск install-linux.sh від root' }
        publishedAt = $f.LastWriteTimeUtc.ToString('o')
    }
}
$json = ConvertTo-Json -InputObject @($items) -Depth 4
[System.IO.File]::WriteAllText((Join-Path (Resolve-Path $Dir) 'catalog.json'), $json, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "catalog.json: $($items.Count) пакет(ів)"
