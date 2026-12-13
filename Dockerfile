# Build context is the MAIN folder (the parent of this repo), so the SDK is packed from the sibling
# metriquee-netcore checkout and the sample restores it from that local feed, never from nuget.org.
#
#   docker build -f metriquee-sample/Dockerfile -t metriquee-sample-api ..   (from this folder: use ..)
#   or simply: docker compose up -d --build   (see docker-compose.yml)

FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

# 1. Pack Metriquee.NetCore from source -> metriquee-netcore/Metriquee.NetCore/bin/Release/*.nupkg
COPY metriquee-netcore/ metriquee-netcore/
# 'dotnet pack' fails on a clean tree (NU5026, GeneratePackageOnBuild=true): build packs instead.
RUN dotnet build metriquee-netcore/Metriquee.NetCore/Metriquee.NetCore.csproj -c Release

# 2. Restore + publish the sample against that local feed (nuget.config maps the package to it)
COPY metriquee-sample/nuget.config metriquee-sample/
COPY metriquee-sample/Metriquee.Sample.Api/Metriquee.Sample.Api.csproj metriquee-sample/Metriquee.Sample.Api/
RUN dotnet restore metriquee-sample/Metriquee.Sample.Api/Metriquee.Sample.Api.csproj
COPY metriquee-sample/Metriquee.Sample.Api/ metriquee-sample/Metriquee.Sample.Api/
RUN dotnet publish metriquee-sample/Metriquee.Sample.Api/Metriquee.Sample.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "Metriquee.Sample.Api.dll"]
