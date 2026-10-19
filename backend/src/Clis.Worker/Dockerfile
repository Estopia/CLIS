FROM mcr.microsoft.com/dotnet/sdk:10.0.402 AS build
WORKDIR /source
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
COPY global.json ./
COPY backend/ ./backend/
RUN dotnet restore backend/src/Clis.Worker/Clis.Worker.csproj --locked-mode
RUN dotnet publish backend/src/Clis.Worker/Clis.Worker.csproj --configuration Release --no-restore --output /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:10.0.13 AS final
WORKDIR /app
ENV DOTNET_EnableDiagnostics=0
USER $APP_UID
COPY --from=build /app/publish ./
ENTRYPOINT ["dotnet", "Clis.Worker.dll"]