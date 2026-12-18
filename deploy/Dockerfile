# Build context = raiz do repositório. Uso: docker build -f deploy/Dockerfile -t newwebepi:local .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore src/NewWebEpi.Web/NewWebEpi.Web.csproj \
 && dotnet publish src/NewWebEpi.Web/NewWebEpi.Web.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
# curl: healthcheck. libfontconfig1: dependência nativa do Skia/QuestPDF (PDF de fichas).
RUN apt-get update \
 && apt-get install -y --no-install-recommends curl libfontconfig1 \
 && rm -rf /var/lib/apt/lists/*
WORKDIR /app
RUN mkdir -p /var/lib/webepi/storage /var/lib/webepi/keys /app/logs \
 && chown -R app:app /var/lib/webepi /app/logs
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080 \
    Storage__Root=/var/lib/webepi/storage \
    DataProtection__KeysPath=/var/lib/webepi/keys
USER app
EXPOSE 8080
HEALTHCHECK --interval=15s --timeout=5s --start-period=40s --retries=5 \
  CMD curl -fsS -H "Host: ${Tenant__BaseDomain:-localhost}" http://127.0.0.1:8080/health/live || exit 1
ENTRYPOINT ["dotnet", "NewWebEpi.Web.dll"]
