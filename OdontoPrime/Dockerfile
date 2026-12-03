FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["OdontoPrime/OdontoPrime.csproj", "OdontoPrime/"]
COPY ["Clinica.Contratos/Clinica.Contratos.csproj", "Clinica.Contratos/"]
COPY ["OdontoPrime.Application/OdontoPrime.Application.csproj", "OdontoPrime.Application/"]
COPY ["OdontoPrime.Domain/OdontoPrime.Domain.csproj", "OdontoPrime.Domain/"]
COPY ["OdontoPrime.Infrastructure/OdontoPrime.Infrastructure.csproj", "OdontoPrime.Infrastructure/"]
RUN dotnet restore "OdontoPrime/OdontoPrime.csproj"
COPY . .
WORKDIR "/src/OdontoPrime"
RUN dotnet build "./OdontoPrime.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./OdontoPrime.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "OdontoPrime.dll"]
