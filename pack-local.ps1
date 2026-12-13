# Repack Metriquee.NetCore from the sibling checkout and evict the cached copy, so the next
# restore of the sample picks up your SDK changes (same version number, new bits).
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
dotnet pack "$root/metriquee-netcore/Metriquee.NetCore/Metriquee.NetCore.csproj" -c Release -p:Version=0.0.0-local
$cache = Join-Path (dotnet nuget locals global-packages --list).Split(' ', 2)[1].Trim() "metriquee.netcore"
if (Test-Path $cache) { Remove-Item -Recurse -Force $cache }
dotnet restore "$PSScriptRoot/Metriquee.Sample.sln" --force
