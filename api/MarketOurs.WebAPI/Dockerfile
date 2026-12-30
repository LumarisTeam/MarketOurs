FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY MarketOurs.Data/*.csproj MarketOurs.Data/
COPY MarketOurs.DataAPI/*.csproj MarketOurs.DataAPI/
COPY MarketOurs.WebAPI/*.csproj MarketOurs.WebAPI/
RUN dotnet restore MarketOurs.WebAPI/MarketOurs.WebAPI.csproj
COPY MarketOurs.Data/ MarketOurs.Data/
COPY MarketOurs.DataAPI/ MarketOurs.DataAPI/
COPY MarketOurs.WebAPI/ MarketOurs.WebAPI/
RUN dotnet publish MarketOurs.WebAPI/MarketOurs.WebAPI.csproj --no-restore \
    -c "$BUILD_CONFIGURATION" -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish .
RUN mkdir -p logs keys private-storage wwwroot/uploads app/keys \
    && chown "$APP_UID" . logs keys private-storage wwwroot/uploads app/keys
USER $APP_UID
EXPOSE 8080 8081
ENTRYPOINT ["dotnet", "MarketOurs.WebAPI.dll"]
