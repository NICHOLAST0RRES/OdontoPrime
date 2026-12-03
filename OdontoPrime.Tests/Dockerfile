FROM mcr.microsoft.com/dotnet/runtime:10.0 AS base
USER $APP_UID
WORKDIR /app

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["OdontoPrime.Tests/OdontoPrime.Tests.csproj", "OdontoPrime.Tests/"]
COPY ["OdontoPrime/OdontoPrime.csproj", "OdontoPrime/"]
COPY ["Clinica.Contratos/Clinica.Contratos.csproj", "Clinica.Contratos/"]
COPY ["OdontoPrime.Application/OdontoPrime.Application.csproj", "OdontoPrime.Application/"]
COPY ["OdontoPrime.Domain/OdontoPrime.Domain.csproj", "OdontoPrime.Domain/"]
COPY ["OdontoPrime.Infrastructure/OdontoPrime.Infrastructure.csproj", "OdontoPrime.Infrastructure/"]
RUN dotnet restore "OdontoPrime.Tests/OdontoPrime.Tests.csproj"
COPY . .
WORKDIR "/src/OdontoPrime.Tests"
RUN dotnet build "./OdontoPrime.Tests.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./OdontoPrime.Tests.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "OdontoPrime.Tests.dll"]
