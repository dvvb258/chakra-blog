FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS base
USER root
RUN apk add --no-cache tzdata
ENV TZ=UTC
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["Directory.Build.props", "."]
COPY ["Directory.Packages.props", "."]
COPY ["src/Host/Chakra.ApiHost/Chakra.ApiHost.csproj", "src/Host/Chakra.ApiHost/"]
COPY ["src/BuildingBlocks/Chakra.BuildingBlocks.Core/Chakra.BuildingBlocks.Core.csproj", "src/BuildingBlocks/Chakra.BuildingBlocks.Core/"]
COPY ["src/BuildingBlocks/Chakra.BuildingBlocks.Data/Chakra.BuildingBlocks.Data.csproj", "src/BuildingBlocks/Chakra.BuildingBlocks.Data/"]
COPY ["src/BuildingBlocks/Chakra.BuildingBlocks.Infrastructure/Chakra.BuildingBlocks.Infrastructure.csproj", "src/BuildingBlocks/Chakra.BuildingBlocks.Infrastructure/"]
COPY ["src/BuildingBlocks/Chakra.BuildingBlocks.Web/Chakra.BuildingBlocks.Web.csproj", "src/BuildingBlocks/Chakra.BuildingBlocks.Web/"]
COPY ["src/Modules/Platform/Chakra.Modules.Platform.Contracts/Chakra.Modules.Platform.Contracts.csproj", "src/Modules/Platform/Chakra.Modules.Platform.Contracts/"]
COPY ["src/Modules/Platform/Chakra.Modules.Platform/Chakra.Modules.Platform.csproj", "src/Modules/Platform/Chakra.Modules.Platform/"]
COPY ["src/Modules/Logging/Chakra.Modules.Logging/Chakra.Modules.Logging.csproj", "src/Modules/Logging/Chakra.Modules.Logging/"]
COPY ["src/Modules/Identity/Chakra.Modules.Identity.Contracts/Chakra.Modules.Identity.Contracts.csproj", "src/Modules/Identity/Chakra.Modules.Identity.Contracts/"]
COPY ["src/Modules/Identity/Chakra.Modules.Identity/Chakra.Modules.Identity.csproj", "src/Modules/Identity/Chakra.Modules.Identity/"]
RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet restore "./src/Host/Chakra.ApiHost/Chakra.ApiHost.csproj"
COPY . .
WORKDIR "/src/src/Host/Chakra.ApiHost"
RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet build "./Chakra.ApiHost.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet publish "./Chakra.ApiHost.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Chakra.ApiHost.dll"]
