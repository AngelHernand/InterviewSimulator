#!/bin/bash
# =====================================================
# Inicialización unificada de bases de datos
# Espera a que SQL Server esté listo y ejecuta el script SQL
# que crea UsersDB + InterviewSimulator.
# =====================================================
set -e

SQL_HOST="${SQL_HOST:-sqlserver}"
SQL_USER="sa"
SQL_PASSWORD="${SA_PASSWORD:?SA_PASSWORD no está definido}"
SQL_SCRIPT="/docker-entrypoint-initdb/init-all-databases.sql"

echo "[init-all-databases] Esperando a que SQL Server ($SQL_HOST) esté disponible..."

for i in $(seq 1 60); do
    if /opt/mssql-tools18/bin/sqlcmd -S "$SQL_HOST" -U "$SQL_USER" -P "$SQL_PASSWORD" -C -Q "SELECT 1" > /dev/null 2>&1; then
        echo "[init-all-databases] SQL Server listo. Ejecutando script..."
        /opt/mssql-tools18/bin/sqlcmd -S "$SQL_HOST" -U "$SQL_USER" -P "$SQL_PASSWORD" -C -i "$SQL_SCRIPT"
        echo "[init-all-databases] Inicialización completada."
        exit 0
    fi
    echo "[init-all-databases] Intento $i/60 — SQL Server no está listo aún..."
    sleep 2
done

echo "[init-all-databases] ERROR: SQL Server no respondió a tiempo."
exit 1
