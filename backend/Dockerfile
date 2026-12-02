# PulseDash API (.NET 10). Build context: this folder.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ReportsDashboard.slnx ./
COPY ReportsDashboard.Api/ReportsDashboard.Api.csproj ReportsDashboard.Api/
COPY ReportsDashboard.Tests/ReportsDashboard.Tests.csproj ReportsDashboard.Tests/
RUN dotnet restore ReportsDashboard.slnx
COPY . .
# Unit tests run on every image build; a failing test stops the build.
RUN dotnet test ReportsDashboard.slnx --no-restore -c Release --logger "console;verbosity=minimal" \
 && dotnet publish ReportsDashboard.Api/ReportsDashboard.Api.csproj --no-restore -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out ./
COPY docker-entrypoint.sh /usr/local/bin/docker-entrypoint.sh
RUN chmod 755 /usr/local/bin/docker-entrypoint.sh
ENV ASPNETCORE_HTTP_PORTS=3000 \
    SNAPSHOT_DB=/data/dashboard.sqlite \
    BRANDING_DIR=/branding
USER $APP_UID
EXPOSE 3000
ENTRYPOINT ["docker-entrypoint.sh"]
CMD ["dotnet", "ReportsDashboard.Api.dll"]
