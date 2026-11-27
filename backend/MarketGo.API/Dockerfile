# MarketGo API — derleme bağlamı: backend/ klasörü (NuGet.config oradadır)
#   docker build -f MarketGo.API/Dockerfile -t marketgo-api ./backend

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY NuGet.config ./
COPY MarketGo.API/MarketGo.API.csproj MarketGo.API/
RUN dotnet restore MarketGo.API/MarketGo.API.csproj
COPY MarketGo.API/ MarketGo.API/
RUN dotnet publish MarketGo.API/MarketGo.API.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
# Ürün/market görselleri bu klasöre yazılır (docker-compose'da kalıcı volume)
RUN mkdir -p /app/wwwroot/uploads && chown -R app:app /app/wwwroot
USER app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "MarketGo.API.dll"]
