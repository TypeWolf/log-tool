FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /app

# 1. Kopiere alles aus dem Hauptverzeichnis in den Container
COPY . .

# 2. Wechsel in das Verzeichnis, in dem die .csproj liegt
# ERSETZE 'MyCSharpApp' durch deinen Ordnernamen!
WORKDIR /app/log-watcher

# 3. Jetzt der Build
RUN dotnet restore
RUN dotnet publish -c Release -o /out

# 4. Runtime Stage
FROM mcr.microsoft.com/dotnet/runtime:8.0
WORKDIR /app
COPY --from=build /out .

# ERSETZE 'MyCSharpApp.dll' durch den Namen deiner .csproj
ENTRYPOINT ["dotnet", "log-watcher.dll"]