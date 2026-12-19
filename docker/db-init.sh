#!/bin/bash
# Veritabanını ilk açılışta kurar. scripts.sql tekrar çalıştırılamaz (boş sunucu ister): yalnızca KuryeOpsDb yoksa,
# ardından sırayla ek betikler. Veritabanı varsa hiçbir şey yapmaz (veri korunur).
set -euo pipefail
SQLCMD=/opt/mssql-tools18/bin/sqlcmd
[ -x "$SQLCMD" ] || SQLCMD=/opt/mssql-tools/bin/sqlcmd
run() { "$SQLCMD" -S sqlserver -U sa -P "$SA_PASSWORD" -C -I -f 65001 -b "$@"; }

exists=$(run -h -1 -W -Q "SET NOCOUNT ON; SELECT CASE WHEN DB_ID('KuryeOpsDb') IS NULL THEN 0 ELSE 1 END" | tr -d '[:space:]')
if [ "$exists" = "1" ]; then
  echo "KuryeOpsDb zaten var; kurulum atlandı."
  exit 0
fi

echo "KuryeOpsDb kuruluyor..."
run -i /scripts/scripts.sql
for f in scripts_v2_api.sql scripts_v3_admin.sql scripts_v3_plans.sql scripts_v4_webhooks.sql scripts_v4_indexes.sql scripts_v5_freight.sql scripts_v6_portal_cargo.sql scripts_v7_toplu.sql scripts_v8_alici_telefon.sql scripts_v9_tur3.sql scripts_v10_yemek.sql; do
  echo "  $f"
  run -d KuryeOpsDb -i "/scripts/$f"
done
echo "KuryeOpsDb hazır. Identity tabloları (auth şeması) web uygulaması açılırken migration ile kurulur."
