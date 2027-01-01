FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY PCI.sln ./
COPY src/PCI.Domain/PCI.Domain.csproj src/PCI.Domain/
COPY src/PCI.Application/PCI.Application.csproj src/PCI.Application/
COPY src/PCI.Infrastructure/PCI.Infrastructure.csproj src/PCI.Infrastructure/
COPY src/PCI.Api/PCI.Api.csproj src/PCI.Api/
RUN dotnet restore src/PCI.Api/PCI.Api.csproj

COPY src/ src/
RUN dotnet publish src/PCI.Api/PCI.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
RUN apt-get update && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/* \
    && useradd -m -u 10001 pci && mkdir -p /app/storage && chown -R pci:pci /app
USER pci

COPY --from=build /app/publish .
EXPOSE 5050
HEALTHCHECK --interval=15s --timeout=5s --start-period=20s --retries=5 \
    CMD curl -fsS http://localhost:5050/api/v1/health || exit 1
ENTRYPOINT ["dotnet", "PCI.Api.dll"]
