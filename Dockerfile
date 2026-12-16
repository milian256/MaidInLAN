# Builds the MaidInLAN game server as a container image.
# Build from the repository root:  docker build -t maidinlan-server .

# --- Stage 1: compile. Runs on the machine doing the build, whatever the target CPU is
# (the compiled .NET code is the same for x86 and ARM, so no slow emulation is needed).
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Only what the server needs: the shared rules and the server itself (not the Godot game).
COPY shared/MaidInLAN.Shared/ shared/MaidInLAN.Shared/
COPY server/MaidInLAN.Server/ server/MaidInLAN.Server/

RUN dotnet publish server/MaidInLAN.Server/MaidInLAN.Server.csproj -c Release -o /app

# --- Stage 2: the small image that actually runs.
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .

# Listen on port 8080 inside the container. The reverse proxy (Caddy) forwards to it.
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

# Do not run as root.
USER $APP_UID

ENTRYPOINT ["dotnet", "MaidInLAN.Server.dll"]
