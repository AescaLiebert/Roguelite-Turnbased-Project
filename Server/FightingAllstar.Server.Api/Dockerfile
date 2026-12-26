# Build from repository root:
#   docker build -f Server/FightingAllstar.Server.Api/Dockerfile -t fighting-allstar-api .
#
# Export content-catalog.json first via Unity:
#   Tools -> Fighting Allstar -> Export Server Content Catalog (JSON)

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY Shared/FightingAllstar.Contracts/ Shared/FightingAllstar.Contracts/
COPY Shared/FightingAllstar.Core/ Shared/FightingAllstar.Core/
COPY Server/FightingAllstar.Server.Application/ Server/FightingAllstar.Server.Application/
COPY Server/FightingAllstar.Server.Api/ Server/FightingAllstar.Server.Api/

# Publish Release build (automatically bundles content-catalog.json when exported).
RUN dotnet publish Server/FightingAllstar.Server.Api/FightingAllstar.Server.Api.csproj \
    -c Release \
    -o /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

RUN adduser --disabled-password --gecos "" --uid 10001 appuser
COPY --from=build /app/publish ./
RUN chown -R appuser:appuser /app
USER appuser

ENV ASPNETCORE_ENVIRONMENT=Production
ENV PORT=8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "FightingAllstar.Server.Api.dll"]
