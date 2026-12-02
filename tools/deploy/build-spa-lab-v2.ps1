# Збірка SPA для стенду /lab-v2 (https://med-one.avowiz.com/lab-v2/).
# Усі три змінні обов'язкові: без API_BASE/ACCOUNT_API_BASE SPA ходить на /api/... у корені домену (404) і висить на «Не авторизовано».
# Результат: src/MedLink.LIS.Web/dist/spa (готовий до заливки в /srv/medlink-lab-v2/app/wwwroot).
$ErrorActionPreference = 'Stop'
$web = Join-Path $PSScriptRoot '..\..\src\MedLink.LIS.Web'
Push-Location $web
try {
  $env:LIS_PUBLIC_PATH = '/lab-v2/'
  $env:API_BASE = '/lab-v2/api/v1/lab'
  $env:ACCOUNT_API_BASE = '/lab-v2/api/account'
  $env:NODE_OPTIONS = '--openssl-legacy-provider'
  npx quasar build
  if ($LASTEXITCODE -ne 0) { throw 'quasar build failed' }
  git checkout -- .quasar/artifacts.json .quasar/client-entry.js

  # index.html: статичні скрипти ЕЦП з префіксом стенду
  $index = Join-Path (Get-Location) 'dist\spa\index.html'
  (Get-Content -Raw -Encoding UTF8 $index).Replace('src=/statics/js/', 'src=/lab-v2/statics/js/') | Set-Content -NoNewline -Encoding UTF8 $index

  # Перевірка: голих /api/account і /api/v1/lab у бандлах бути не має
  $bad = Select-String -Path 'dist\spa\js\*.js' -Pattern '["'']/api/(account|v1/lab)' -List
  if ($bad) { throw ('Голі API-шляхи у збірці: ' + ($bad.Path -join ', ')) }
  Write-Host 'OK: dist/spa зібрано для /lab-v2/'
} finally { Pop-Location }
