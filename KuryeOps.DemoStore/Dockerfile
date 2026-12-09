# KuryeOps.DemoStore (taslak mağaza sitesi): çok aşamalı imaj. Bağlam depo kökü:
#   docker build -f KuryeOps.DemoStore/Dockerfile -t kuryeops-demostore .
# Not: Docker kurulu olmayan bir makinede yazıldı; doğrulanmadı (docs/DOCKER.md).

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY KuryeOps.DemoStore/KuryeOps.DemoStore.csproj KuryeOps.DemoStore/
RUN dotnet restore KuryeOps.DemoStore/KuryeOps.DemoStore.csproj
COPY KuryeOps.DemoStore/ KuryeOps.DemoStore/
RUN dotnet publish KuryeOps.DemoStore/KuryeOps.DemoStore.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "KuryeOps.DemoStore.dll"]
