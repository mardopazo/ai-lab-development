# Generates the .NET solution and projects for ai-lab-development.
# Only needed to start from zero. A clone already has everything, so there it changes nothing.
# Run:  ./scripts/bootstrap.ps1
$ErrorActionPreference = "Stop"

# Windows PowerShell 5.1 does not stop on native command failures, so check every call.
function Invoke-Dotnet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($args -join ' ') failed (exit code $LASTEXITCODE)"
    }
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw ".NET SDK not found. Install .NET 10 from https://dotnet.microsoft.com/download"
}

# Always work in the repository root, wherever this is run from.
Push-Location (Split-Path $PSScriptRoot)
try {

# Projects count too: "dotnet new --force" below would overwrite their Program.cs.
if ((Test-Path "AiLab.slnx") -or (Test-Path "AiLab.sln") -or (Test-Path "src/*/*.csproj")) {
    Write-Host "The solution or its projects already exist, so there is nothing to generate."
    Write-Host "Next: dotnet build, dotnet test, and see README.md to run the services."
    return
}

# .NET 10 creates AiLab.slnx (the new XML solution format) by default
Invoke-Dotnet new sln -n AiLab
$sln = "AiLab.slnx"
if (-not (Test-Path $sln)) { throw "Expected $sln was not created." }

# Components (the folders already exist with a README; -o keeps them)
Invoke-Dotnet new web     -n LegacySoapSim -o src/LegacySoapSim -f net10.0 --force
Invoke-Dotnet new web     -n PaymentsProxy -o src/PaymentsProxy -f net10.0 --force
Invoke-Dotnet new web     -n CatalogSearch -o src/CatalogSearch -f net10.0 --force
Invoke-Dotnet new console -n McpServer      -o src/McpServer     -f net10.0 --force
Invoke-Dotnet new xunit   -n AiLab.Tests   -o tests/AiLab.Tests -f net10.0 --force

Invoke-Dotnet sln $sln add `
    src/LegacySoapSim/LegacySoapSim.csproj `
    src/PaymentsProxy/PaymentsProxy.csproj `
    src/CatalogSearch/CatalogSearch.csproj `
    src/McpServer/McpServer.csproj `
    tests/AiLab.Tests/AiLab.Tests.csproj

# The tests project can reference the components it will test
Invoke-Dotnet add tests/AiLab.Tests reference `
    src/PaymentsProxy/PaymentsProxy.csproj `
    src/CatalogSearch/CatalogSearch.csproj

# SOAP hosting for the fake legacy service
Invoke-Dotnet add src/LegacySoapSim package SoapCore

Invoke-Dotnet build $sln -c Release
Write-Host "Done. Next: configure .env and start with docs/roadmap.md, Milestone 1."

}
finally {
    Pop-Location
}
