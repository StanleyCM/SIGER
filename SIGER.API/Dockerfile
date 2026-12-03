FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
WORKDIR /src

COPY SIGER.API/SIGER.API.csproj SIGER.API/
COPY SIGER.Application/SIGER.Application.csproj SIGER.Application/
COPY SIGER.Domain/SIGER.Domain.csproj SIGER.Domain/
COPY SIGER.Infrastructure/SIGER.Infrastructure.csproj SIGER.Infrastructure/
RUN dotnet restore SIGER.API/SIGER.API.csproj

COPY . .
RUN dotnet publish SIGER.API/SIGER.API.csproj -c Release -o /out --no-restore -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS runtime
WORKDIR /app
COPY --from=build /out/ ./
ENV ASPNETCORE_HTTP_PORTS=8080 \
    SIGER_SECRETS_DIRECTORY=/run/secrets
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "SIGER.API.dll"]
