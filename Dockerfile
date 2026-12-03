FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY oto19web.csproj packages.lock.json ./
RUN dotnet restore --locked-mode
COPY . .
RUN dotnet publish oto19web.csproj --no-restore -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out/ ./
ENV DATA_PROTECTION_DIRECTORY=/tmp/oto19-keys PORT=8080
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "oto19web.dll"]
