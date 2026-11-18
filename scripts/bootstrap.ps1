# Generates the .NET solution and projects for ai-lab-development.
# Run from the repository root:  ./scripts/bootstrap.ps1
$ErrorActionPreference = "Stop"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw ".NET SDK not found. Install .NET 10 from https://dotnet.microsoft.com/download"
}
if (Test-Path "AiLab.sln") {
    Write-Host "AiLab.sln already exists. Nothing to do."
    exit 0
}

dotnet new sln -n AiLab

# Components (the folders already exist with a README; -o keeps them)
dotnet new web     -n LegacySoapSim -o src/LegacySoapSim -f net10.0 --force
dotnet new web     -n PaymentsProxy -o src/PaymentsProxy -f net10.0 --force
dotnet new console -n CatalogSearch -o src/CatalogSearch -f net10.0 --force
dotnet new console -n McpServer      -o src/McpServer     -f net10.0 --force
dotnet new xunit   -n AiLab.Tests   -o tests/AiLab.Tests -f net10.0 --force

dotnet sln AiLab.sln add `
    src/LegacySoapSim/LegacySoapSim.csproj `
    src/PaymentsProxy/PaymentsProxy.csproj `
    src/CatalogSearch/CatalogSearch.csproj `
    src/McpServer/McpServer.csproj `
    tests/AiLab.Tests/AiLab.Tests.csproj

# The tests project can reference the components it will test
dotnet add tests/AiLab.Tests reference `
    src/PaymentsProxy/PaymentsProxy.csproj `
    src/CatalogSearch/CatalogSearch.csproj

# SOAP hosting for the fake legacy service (verify the package on NuGet before relying on it)
dotnet add src/LegacySoapSim package SoapCore

dotnet build -c Release
Write-Host "Done. Next: configure .env and start with docs/roadmap.md, Milestone 1."
