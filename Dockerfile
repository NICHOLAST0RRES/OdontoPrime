# ---------- Etapa 1: compilar ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Só os .csproj primeiro: esta camada só é refeita quando algum pacote muda.
COPY global.json ./
COPY Clinica.Contratos/Clinica.Contratos.csproj Clinica.Contratos/
COPY OdontoPrime.Domain/OdontoPrime.Domain.csproj OdontoPrime.Domain/
COPY OdontoPrime.Application/OdontoPrime.Application.csproj OdontoPrime.Application/
COPY OdontoPrime.Infrastructure/OdontoPrime.Infrastructure.csproj OdontoPrime.Infrastructure/
COPY OdontoPrime/OdontoPrime.csproj OdontoPrime/
RUN dotnet restore OdontoPrime/OdontoPrime.csproj

# Código depois. Os testes rodam no CI, não aqui.
COPY . .
RUN dotnet publish OdontoPrime/OdontoPrime.csproj -c Release -o /app --no-restore

# ---------- Etapa 2: rodar ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .

# Usuário sem privilégios que já vem na imagem oficial.
USER $APP_UID

# A imagem escuta na 8080 por padrão (ASPNETCORE_HTTP_PORTS).
ENTRYPOINT ["dotnet", "OdontoPrime.dll"]
