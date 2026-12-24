# syntax=docker/dockerfile:1

# --- Сборка ---
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/Delivery.Core/Delivery.Core.csproj src/Delivery.Core/
COPY src/Delivery.Web/Delivery.Web.csproj src/Delivery.Web/
RUN dotnet restore src/Delivery.Web/Delivery.Web.csproj

COPY src/ src/
COPY data/ data/
RUN dotnet publish src/Delivery.Web/Delivery.Web.csproj -c Release -o /out --no-restore

# --- Запуск ---
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /out ./

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

USER $APP_UID
ENTRYPOINT ["dotnet", "Delivery.Web.dll"]
