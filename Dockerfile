# ---------- Сборка ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Сначала только csproj: слой с restore переиспользуется, пока не менялись зависимости.
COPY src/ImportTrade.Wms.Api/ImportTrade.Wms.Api.csproj src/ImportTrade.Wms.Api/
RUN dotnet restore src/ImportTrade.Wms.Api/ImportTrade.Wms.Api.csproj

COPY src/ src/
RUN dotnet publish src/ImportTrade.Wms.Api/ImportTrade.Wms.Api.csproj \
    -c Release -o /app/publish --no-restore

# ---------- Запуск ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime

# curl нужен только для healthcheck в docker compose.
RUN apt-get update \
 && apt-get install -y --no-install-recommends curl \
 && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=build /app/publish ./

# Фотографии хранятся на файловой системе, каталог выносится в volume.
# Владельца выставляем в образе: Docker переносит его на пустой named volume,
# иначе процесс под непривилегированным пользователем не сможет писать.
RUN mkdir -p /app/storage/photos && chown -R app:app /app/storage

USER app

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "ImportTrade.Wms.Api.dll"]
