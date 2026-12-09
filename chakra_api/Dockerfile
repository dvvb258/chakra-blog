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
COPY ["src/ApiHost/ApiHost.csproj", "src/ApiHost/"]
COPY ["src/Modules/Platform/Platform.csproj", "src/Modules/Platform/"]
COPY ["src/SharedKernel/SharedKernel.csproj", "src/SharedKernel/"]
RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet restore "./src/ApiHost/ApiHost.csproj"
COPY . .
WORKDIR "/src/src/ApiHost"
RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet build "./ApiHost.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN --mount=type=cache,target=/root/.nuget/packages \
    dotnet publish "./ApiHost.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .

USER root
RUN mkdir -p /app/uploads \
    && chown -R $APP_UID:$APP_UID /app \
    && chmod -R 750 /app/uploads

USER $APP_UID
ENTRYPOINT ["dotnet", "ChakraCore.ApiHost.dll"]
