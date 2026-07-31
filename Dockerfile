FROM mcr.microsoft.com/dotnet/sdk:8.0.422-bookworm-slim AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

COPY global.json ./
COPY src/VietProDev.MiniERP.Api/VietProDev.MiniERP.Api.csproj src/VietProDev.MiniERP.Api/
RUN dotnet restore src/VietProDev.MiniERP.Api/VietProDev.MiniERP.Api.csproj

COPY src/VietProDev.MiniERP.Api/ src/VietProDev.MiniERP.Api/
WORKDIR /src/src/VietProDev.MiniERP.Api
RUN dotnet publish VietProDev.MiniERP.Api.csproj \
    --configuration ${BUILD_CONFIGURATION} \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0-bookworm-slim AS final
WORKDIR /app

RUN apt-get update \
    && apt-get install --yes --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_EnableDiagnostics=0

EXPOSE 8080

COPY --from=build --chown=app:app /app/publish .

USER app

HEALTHCHECK --interval=30s --timeout=5s --start-period=10s --retries=3 \
    CMD curl --fail --silent --show-error http://localhost:8080/api/health || exit 1

ENTRYPOINT ["dotnet", "VietProDev.MiniERP.Api.dll"]
