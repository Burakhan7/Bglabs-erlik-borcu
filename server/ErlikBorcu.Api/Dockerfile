# Derleme bağlamı deponun köküdür (ops/docker-compose.yml böyle çağırır).
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Önce yalnızca proje dosyaları: kod değişince restore katmanı önbellekten gelir.
COPY global.json ./
COPY core/ErlikBorcu.Core/ErlikBorcu.Core.csproj core/ErlikBorcu.Core/
COPY server/ErlikBorcu.Domain/ErlikBorcu.Domain.csproj server/ErlikBorcu.Domain/
COPY server/ErlikBorcu.Application/ErlikBorcu.Application.csproj server/ErlikBorcu.Application/
COPY server/ErlikBorcu.Infrastructure/ErlikBorcu.Infrastructure.csproj server/ErlikBorcu.Infrastructure/
COPY server/ErlikBorcu.Api/ErlikBorcu.Api.csproj server/ErlikBorcu.Api/
RUN dotnet restore server/ErlikBorcu.Api/ErlikBorcu.Api.csproj

COPY core/ErlikBorcu.Core/ core/ErlikBorcu.Core/
COPY server/ server/
RUN dotnet publish server/ErlikBorcu.Api/ErlikBorcu.Api.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .
# Ayrıcalıksız kullanıcı; imaj varsayılan olarak 8080'i dinler.
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "ErlikBorcu.Api.dll"]
