param([switch]$Migrate, [switch]$Spa, [string]$Filter = "", [string]$Tag = "a")
$w = "C:\Users\tanko\AppData\Local\Temp\claude\5c018d0c23067258\81e87faf-916f-4273-8f3c-1dc83f970e88\scratchpad\n1v"
Set-Location C:\__MEDLINK___\LABA_N1
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
Remove-Item Env:LIS_PERF -ErrorAction SilentlyContinue
dotnet build MedLink.LIS.sln -v q -nologo -clp:ErrorsOnly -nodeReuse:false -p:PostgresBinariesRid=none *> "$w\build1_$Tag.txt"
$b = $LASTEXITCODE
Write-Output "BUILD1 EXIT $b"
if ($b -ne 0) { Get-Content "$w\build1_$Tag.txt" | Select-String "error" | Select-Object -First 40 | ForEach-Object { $_.Line }; exit $b }
if ($Migrate) {
  if (-not (Get-ChildItem src\MedLink.LIS.Api\Migrations -Filter "*_0057_n1_verification_critical.cs" -ErrorAction SilentlyContinue)) {
    dotnet tool restore *> "$w\tool.txt"
    $env:ConnectionStrings__MigratorConnection = "Host=localhost;Port=5434;Database=x;Username=x;Password=x"
    dotnet ef migrations add 0057_n1_verification_critical --no-build --context LisDbContext --project src\MedLink.LIS.Api\MedLink.LIS.Api.csproj -o Migrations *> "$w\ef.txt"
    Write-Output "EF EXIT $LASTEXITCODE"
    Get-Content "$w\ef.txt" | Select-Object -Last 5
    python "$w\fix_mig.py"
  }
  dotnet build MedLink.LIS.sln -v q -nologo -clp:ErrorsOnly -nodeReuse:false -p:PostgresBinariesRid=none *> "$w\build2_$Tag.txt"
  $b = $LASTEXITCODE
  Write-Output "BUILD2 EXIT $b"
  if ($b -ne 0) { Get-Content "$w\build2_$Tag.txt" | Select-String "error" | Select-Object -First 40 | ForEach-Object { $_.Line }; exit $b }
  $env:Identity__Authority = "http://localhost:5000"
  dotnet src\MedLink.LIS.Api\bin\Debug\net8.0\MedLink.LIS.Api.dll --export-pg-ddl db\postgres\medlink_lis_schema.sql 2>&1 | Select-Object -Last 3
}
node tools\i18n\refresh-baseline.mjs --write 2>&1 | Select-Object -Last 3
if ($Spa) {
  Set-Location C:\__MEDLINK___\LABA_N1\src\MedLink.LIS.Web
  npm run build *> "$w\spa_$Tag.txt"
  Write-Output "SPA EXIT $LASTEXITCODE"
  Get-Content "$w\spa_$Tag.txt" | Select-String -Pattern "error|Error|ERROR" | Select-Object -First 15 | ForEach-Object { $_.Line }
  Set-Location C:\__MEDLINK___\LABA_N1
}
if ($Filter) {
  $env:PGPASSWORD = 'postgres'
  $psql = 'C:\dev\pgsql18\bin\psql.exe'
  $q = "select datname from pg_database where datname ~ '^medlink_lab_test_[0-9a-f]{32}$'"
  $before = & $psql -h 127.0.0.1 -p 5434 -U postgres -d postgres -At -c $q
  dotnet build tests\MedLink.LIS.Tests\MedLink.LIS.Tests.csproj -v q -nologo -clp:ErrorsOnly -nodeReuse:false -p:PostgresBinariesRid=none *> "$w\buildt_$Tag.txt"
  dotnet test tests\MedLink.LIS.Tests\MedLink.LIS.Tests.csproj --no-build --filter $Filter --blame-hang-timeout 30m --blame-hang-dump-type none *> "$w\test_$Tag.txt"
  $t = $LASTEXITCODE
  Write-Output "TEST EXIT $t"
  Get-Content "$w\test_$Tag.txt" | Select-String -Pattern "^\s*Failed |Passed!|Failed!|Total tests" | Select-Object -Last 60 | ForEach-Object { $_.Line }
  $after = & $psql -h 127.0.0.1 -p 5434 -U postgres -d postgres -At -c $q
  foreach ($d in $after) { if ($before -notcontains $d) { & $psql -h 127.0.0.1 -p 5434 -U postgres -d postgres -q -c "DROP DATABASE IF EXISTS `"$d`" WITH (FORCE)" } }
  exit $t
}
exit 0
