# For directories that list Anode's tools. The image runs no desktop and every tool call answers that Anode needs Windows.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/ src/
COPY skills/anode-desktop/SKILL.md skills/anode-desktop/SKILL.md
RUN dotnet publish src/Anode.Mcp -c Release --no-self-contained -p:UseAppHost=false -o /app

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app/ ./
# The runtime's diagnostics endpoint is a socket under /tmp; this image listens on nothing and writes nothing.
ENV DOTNET_EnableDiagnostics=0
USER $APP_UID
ENTRYPOINT ["dotnet", "/app/anode.dll"]
CMD ["mcp"]
