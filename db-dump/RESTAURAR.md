# Restaurar las bases de datos en la PC nueva

Dump completo tomado el **2026-09-05** desde SQL Server 2022 Developer Edition
(16.0.4245.2), contenedor `is_sqlserver`.

| Archivo | Tamaño | Contenido |
|---|---|---|
| `UsersDB.bak` | 2.2 MB | 2 usuarios, 34 entrevistas, 593 mensajes, 510 audit logs, catálogo de 25 perfiles IT / 208 tecnologías |
| `InterviewSimulator.bak` | 288 MB | 44,122 documentos y 5,786 preguntas scrapeadas, 163 jobs, 50 preguntas conductuales |

Ambos verificados con `RESTORE VERIFYONLY ... WITH CHECKSUM` → *backup set is valid*.

---

## Orden correcto

Restaura **después** de levantar el stack por primera vez, no antes. El contenedor
`is_sqlserver_init` crea las bases vacías al primer arranque; el `RESTORE` con
`REPLACE` las sobrescribe con estos datos.

```powershell
# 1. En la PC nueva, ya con el proyecto descomprimido:
docker compose up -d sqlserver
#    espera ~40 s a que SQL Server acepte conexiones

# 2. Copia los .bak dentro del contenedor
docker exec is_sqlserver mkdir -p /var/opt/mssql/backup
docker cp .\UsersDB.bak            is_sqlserver:/var/opt/mssql/backup/
docker cp .\InterviewSimulator.bak is_sqlserver:/var/opt/mssql/backup/

# 3. Restaura (sustituye <SA_PASSWORD> por el valor del .env)
docker exec is_sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "<SA_PASSWORD>" -C -b -Q "RESTORE DATABASE [UsersDB] FROM DISK='/var/opt/mssql/backup/UsersDB.bak' WITH REPLACE, CHECKSUM, MOVE 'UsersDB' TO '/var/opt/mssql/data/UsersDB.mdf', MOVE 'UsersDB_log' TO '/var/opt/mssql/data/UsersDB_log.ldf', STATS=25"

docker exec is_sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "<SA_PASSWORD>" -C -b -Q "RESTORE DATABASE [InterviewSimulator] FROM DISK='/var/opt/mssql/backup/InterviewSimulator.bak' WITH REPLACE, CHECKSUM, MOVE 'InterviewSimulator' TO '/var/opt/mssql/data/InterviewSimulator.mdf', MOVE 'InterviewSimulator_log' TO '/var/opt/mssql/data/InterviewSimulator_log.ldf', STATS=25"

# 4. Verifica
docker exec is_sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "<SA_PASSWORD>" -C -Q "SELECT COUNT(*) AS sesiones FROM UsersDB.dbo.InterviewSessions; SELECT COUNT(*) AS scraped FROM InterviewSimulator.dbo.ScrapedDocuments"
# Esperado: sesiones = 34, scraped = 44122

# 5. Ahora sí, el resto del stack
docker compose up -d --build
```

## Notas

- **Usa el mismo `SA_PASSWORD`.** Si en la PC nueva cambias la contraseña del SA,
  el restore funciona igual, pero la cadena de conexión del API debe coincidir con
  la del `.env`.
- **El login `sa` no viaja en el backup**, es propiedad del servidor, no de la base.
  Por eso no hace falta reparar usuarios huérfanos: el API se conecta como `sa`.
- **Las contraseñas de los 2 usuarios sí viajan** (hash BCrypt en `Usuarios`), así
  que entras con las mismas credenciales de siempre, incluido
  `admin@sistema.com / Admin123!`.
- **Qdrant no se restaura aquí** — sus 29,371 vectores viajan como archivos en
  `data/qdrant/` dentro del zip del proyecto, porque es un bind mount.
- **Los modelos de Ollama tampoco** — vive en un volumen Docker. En la PC nueva:
  `docker exec is_ollama ollama pull qwen2.5:7b` y
  `docker exec is_ollama ollama pull nomic-embed-text`.
