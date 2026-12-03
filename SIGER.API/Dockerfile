FROM mcr.microsoft.com/dotnet/sdk:10.0.403-resolute@sha256:2107242a0f56885d09f8a536ac300f6cb1a2b3f6d40605e5ff81bbd83ad91e3f AS build
WORKDIR /src

COPY SIGER.API/SIGER.API.csproj SIGER.API/
COPY SIGER.Application/SIGER.Application.csproj SIGER.Application/
COPY SIGER.Domain/SIGER.Domain.csproj SIGER.Domain/
COPY SIGER.Infrastructure/SIGER.Infrastructure.csproj SIGER.Infrastructure/
RUN dotnet restore SIGER.API/SIGER.API.csproj

COPY . .
RUN dotnet publish SIGER.API/SIGER.API.csproj -c Release -o /out --no-restore -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-resolute@sha256:22a5d2276b92021c21595dd32bd5de18c95e5f5046478e40d1b4badca060370f AS runtime
WORKDIR /app
COPY --from=build /out/ ./
ENV ASPNETCORE_HTTP_PORTS=8080 \
    SIGER_SECRETS_DIRECTORY=/run/secrets
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "SIGER.API.dll"]
