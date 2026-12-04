# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/LectureCompanion.Server/LectureCompanion.Server.csproj src/LectureCompanion.Server/
RUN dotnet restore src/LectureCompanion.Server/LectureCompanion.Server.csproj

COPY src/ src/
RUN dotnet publish src/LectureCompanion.Server/LectureCompanion.Server.csproj \
    -c Release -o /app/publish /p:UseAppHost=false

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_NOLOGO=1 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1

EXPOSE 8080

COPY --from=build /app/publish .

# The API runs as the non-root app user. Pre-create the named blob volume
# mountpoint with that ownership; Docker copies this metadata into a fresh
# volume, so the process can write blobs without root.
RUN mkdir -p /data/blobs && chown -R "$APP_UID:$APP_UID" /data

# The .NET images define APP_UID for a non-root user.
USER $APP_UID

ENTRYPOINT ["dotnet", "LectureCompanion.Server.dll"]
