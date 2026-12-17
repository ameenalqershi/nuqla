# Build from the repository root: docker build -f backend/Dockerfile -t nuqla-api .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY backend/ backend/
COPY docs/contracts/ docs/contracts/
RUN dotnet publish backend/src/Nuqla.Api/Nuqla.Api.csproj --configuration Release --output /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# Data Protection keys and exported reports live on volumes owned by the unprivileged runtime user.
RUN mkdir -p /var/lib/nuqla/keys /var/lib/nuqla/reports && chown -R $APP_UID /var/lib/nuqla
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Nuqla.Api.dll"]
