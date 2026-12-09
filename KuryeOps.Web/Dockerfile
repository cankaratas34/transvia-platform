# KuryeOps.Web: çok aşamalı imaj. Bağlam depo kökü:  docker build -f KuryeOps.Web/Dockerfile -t kuryeops-web .
# Not: Bu dosya Docker kurulu olmayan bir makinede yazıldı; derlenip çalıştırılması doğrulanmadı (docs/DOCKER.md).

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
# Önce yalnızca proje dosyası: paket geri yükleme katmanı kod değişince yeniden kullanılır.
COPY KuryeOps.Web/KuryeOps.Web.csproj KuryeOps.Web/
RUN dotnet restore KuryeOps.Web/KuryeOps.Web.csproj
COPY KuryeOps.Web/ KuryeOps.Web/
RUN dotnet publish KuryeOps.Web/KuryeOps.Web.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app/publish .
# Kurye belgeleri ve veri koruma anahtarları için yazılabilir klasörler (birimler compose'da bağlanır).
RUN mkdir -p /app/App_Data/kurye-belgeleri /home/app/.aspnet/DataProtection-Keys \
    && chown -R $APP_UID /app/App_Data /home/app/.aspnet
USER $APP_UID
ENTRYPOINT ["dotnet", "KuryeOps.Web.dll"]
