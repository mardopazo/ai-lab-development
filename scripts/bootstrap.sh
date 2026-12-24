#!/usr/bin/env bash
# Generates the .NET solution and projects for ai-lab-development.
# Only needed to start from zero. A clone already has everything, so there it changes nothing.
# Run:  ./scripts/bootstrap.sh
set -euo pipefail

# Always work in the repository root, wherever this is run from.
cd "$(dirname "${BASH_SOURCE[0]}")/.."

command -v dotnet >/dev/null || { echo ".NET SDK not found. Install .NET 10: https://dotnet.microsoft.com/download"; exit 1; }
# Projects count too: "dotnet new --force" below would overwrite their Program.cs.
if [ -f AiLab.slnx ] || [ -f AiLab.sln ] || compgen -G "src/*/*.csproj" >/dev/null; then
  echo "The solution or its projects already exist, so there is nothing to generate."
  echo "Next: dotnet build, dotnet test, and see README.md to run the services."
  exit 0
fi

# .NET 10 creates AiLab.slnx (the new XML solution format) by default
dotnet new sln -n AiLab
SLN=AiLab.slnx
[ -f "$SLN" ] || { echo "Expected $SLN was not created."; exit 1; }

dotnet new web     -n LegacySoapSim -o src/LegacySoapSim -f net10.0 --force
dotnet new web     -n PaymentsProxy -o src/PaymentsProxy -f net10.0 --force
dotnet new web     -n CatalogSearch -o src/CatalogSearch -f net10.0 --force
dotnet new console -n McpServer      -o src/McpServer     -f net10.0 --force
dotnet new xunit   -n AiLab.Tests   -o tests/AiLab.Tests -f net10.0 --force

dotnet sln "$SLN" add \
  src/LegacySoapSim/LegacySoapSim.csproj \
  src/PaymentsProxy/PaymentsProxy.csproj \
  src/CatalogSearch/CatalogSearch.csproj \
  src/McpServer/McpServer.csproj \
  tests/AiLab.Tests/AiLab.Tests.csproj

dotnet add tests/AiLab.Tests reference \
  src/PaymentsProxy/PaymentsProxy.csproj \
  src/CatalogSearch/CatalogSearch.csproj

# SOAP hosting for the fake legacy service (verify the package on NuGet before relying on it)
dotnet add src/LegacySoapSim package SoapCore

dotnet build "$SLN" -c Release
echo "Done. Next: configure .env and start with docs/roadmap.md, Milestone 1."
