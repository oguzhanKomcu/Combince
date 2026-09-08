FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy all project files keeping folder structure to allow cached restore
COPY ["src/Gateway/Combince.Gateway/Combince.Gateway.csproj", "src/Gateway/Combince.Gateway/"]
COPY ["src/Shared/Combince.Shared.Core/Combince.Shared.Core.csproj", "src/Shared/Combince.Shared.Core/"]

# Restore dependencies for Gateway
RUN dotnet restore "src/Gateway/Combince.Gateway/Combince.Gateway.csproj"

# Copy the rest of the source code
COPY . .

# Build Gateway
WORKDIR "/src/src/Gateway/Combince.Gateway"
RUN dotnet build "Combince.Gateway.csproj" -c Debug -o /app/build

FROM build AS publish
RUN dotnet publish "Combince.Gateway.csproj" -c Debug -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Combince.Gateway.dll"]
