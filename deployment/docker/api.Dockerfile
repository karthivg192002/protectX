# The API. Build from the repository root: docker build -f deployment/docker/api.Dockerfile -t protectz-api .
# Settings come from the environment; see "Other environments" in README.md.
FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:20ea3ff66cb468380b277c332b64cf816a385e44179a11f43fbd9385de4b0f60 AS build
WORKDIR /src
COPY global.json .editorconfig ./
COPY backend/ backend/
RUN dotnet restore backend/src/protectZ.api/protectZ.api.csproj --locked-mode
RUN dotnet publish backend/src/protectZ.api/protectZ.api.csproj -c Release --no-restore -o /app

# Without shell and package manager; runs as a user without rights.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra@sha256:d423e62cc92855b5bfcd0ddde7d03d11731d5e689ec82f7e93a1756302a400a8
WORKDIR /app
COPY --from=build /app ./
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "protectZ.api.dll"]
