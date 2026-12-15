FROM mcr.microsoft.com/dotnet/sdk:10.0.404@sha256:cf3f65c82e25016f002204a1940137934f5a368b4fa7084b6b744b08a4832eff AS build
WORKDIR /source

COPY global.json Directory.Build.props ./
COPY src/DressTrack.Api/DressTrack.Api.csproj src/DressTrack.Api/packages.lock.json src/DressTrack.Api/
RUN dotnet restore src/DressTrack.Api/DressTrack.Api.csproj --locked-mode

COPY src/DressTrack.Api/ src/DressTrack.Api/
RUN dotnet publish src/DressTrack.Api/DressTrack.Api.csproj --configuration Release --no-restore --output /app -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-noble-chiseled@sha256:b0d2fb5222beaf8dd6501192a8cafbef42a04fcfcc72602ecd4c4e756aacc2fb AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
COPY --from=build /app ./
USER $APP_UID
EXPOSE 8080
HEALTHCHECK --interval=5s --timeout=3s --start-period=10s --retries=12 CMD ["dotnet", "DressTrack.Api.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "DressTrack.Api.dll"]
