#!/usr/bin/env bash
cd "$(dirname "$0")"
echo "=== MedLink LIS: запуск API та інтерфейсу на http://localhost:5055 ==="
dotnet tool restore && ConnectionStrings__MigratorConnection="Host=localhost;Port=5434;Database=lis;Username=postgres;Password=postgres" dotnet tool run dotnet-ef database update --project src/MedLink.LIS.Api || exit 1
dotnet run --project src/MedLink.LIS.Api --launch-profile Docker-Test --urls http://0.0.0.0:5055
