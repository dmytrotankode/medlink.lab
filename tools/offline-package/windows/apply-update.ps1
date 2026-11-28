<#
 MedLink LIS — застосування оновлення, підготовленого на екрані «Версія й оновлення» (FR-TND-021).
 Перевіряє контрольну суму пакета, зупиняє службу, робить копію каталогу застосунку, розгортає пакет, запускає службу, чекає /health;
 при невдачі повертає попередні файли. Міграції БД застосунок виконує сам при запуску.
   powershell -ExecutionPolicy Bypass -File "C:\Program Files\MedLinkLIS\apply-update.ps1"
#>
$ErrorActionPreference = 'Stop'
$home_ = 'C:\Program Files\MedLinkLIS'
$updates = 'C:\ProgramData\MedLinkLIS\updates'
$pendingFile = "$updates\pending\apply.json"
if (-not (Test-Path $pendingFile)) { Write-Host "Немає підготовленого оновлення ($pendingFile)." -ForegroundColor Red; exit 1 }
$p = Get-Content $pendingFile -Raw | ConvertFrom-Json
$zip = Join-Path $updates $p.package
if (-not (Test-Path $zip)) { Write-Host "Пакет $zip відсутній." -ForegroundColor Red; exit 1 }
if ($p.sha256 -and (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower() -ne $p.sha256.ToLower()) { Write-Host 'Контрольна сума пакета не збігається — оновлення скасовано.' -ForegroundColor Red; exit 1 }

$port = 5055
$envs = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\MedLinkLIS').Environment
foreach ($e in $envs) { if ($e -match 'Url=http://0\.0\.0\.0:(\d+)') { $port = [int]$Matches[1] } }

Write-Host "== Оновлення до $($p.version)"
$rollback = "C:\ProgramData\MedLinkLIS\rollback-$(Get-Date -Format yyyyMMdd-HHmmss)"
Stop-Service MedLinkLIS -Force; Start-Sleep -Seconds 3
Copy-Item "$home_\app" $rollback -Recurse
$stage = Join-Path $env:TEMP ("lis-update-" + [guid]::NewGuid().ToString('N'))
Expand-Archive $zip -DestinationPath $stage
$src = if (Test-Path "$stage\app") { "$stage\app" } else { $stage }
Copy-Item "$src\*" "$home_\app" -Recurse -Force
Remove-Item "$home_\app\update.json" -ErrorAction SilentlyContinue
Remove-Item $stage -Recurse -Force
Start-Service MedLinkLIS

for ($i = 0; $i -lt 90; $i++) {
  try { $r = Invoke-WebRequest -UseBasicParsing -Uri "http://127.0.0.1:$port/health" -TimeoutSec 3; if ($r.Content -match '"status"\s*:\s*"Healthy"') { Write-Host "Оновлено до $($p.version). Копія попередньої версії: $rollback" -ForegroundColor Green; exit 0 } } catch { Start-Sleep -Seconds 2 }
}
Write-Host 'Нова версія не запустилась — відкат файлів застосунку.' -ForegroundColor Red
Stop-Service MedLinkLIS -Force -ErrorAction SilentlyContinue; Start-Sleep -Seconds 3
Remove-Item "$home_\app" -Recurse -Force; Copy-Item $rollback "$home_\app" -Recurse
Start-Service MedLinkLIS
exit 1
