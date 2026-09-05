# Arranque desde Windows (sin abrir WSL)

Guía para trabajar el proyecto desde `C:\Proyectos\InterviewSimulator` usando
PowerShell + Docker Desktop, sin tocar la terminal de WSL.

> **Por qué funciona:** Docker Desktop en esta máquina es la versión de Windows
> (`C:\Program Files\Docker\Docker\`). Los 4 bind mounts del `docker-compose.yml`
> son rutas **relativas** (`./data/qdrant`, `./logs`, `./docker/*.sql`, `./docker/*.sh`),
> así que se resuelven igual desde `C:\` que desde WSL. Docker Desktop sigue usando
> WSL2 *internamente* como backend, pero eso es transparente: tú nunca abres la distro.

---

## 1. Requisitos en Windows

| Herramienta | Para qué | Verificar |
|---|---|---|
| **Docker Desktop** | Levantar todo el stack | `docker version` |
| **Git for Windows** | Control de versiones | `git --version` |
| **.NET 8 SDK** | `dotnet build` / `dotnet test` fuera de Docker | `dotnet --list-sdks` |
| **Node.js 20+** | `npm run dev` del frontend fuera de Docker | `node -v` |

Los últimos dos son **opcionales**: si solo vas a trabajar vía `docker compose`,
no los necesitas. Solo hacen falta para el flujo rápido de desarrollo
(hot-reload del frontend, correr tests sin rebuild de imagen).

---

## 2. Configurar Git en la copia de Windows

**Hazlo antes de tu primer commit.** Sin esto, Git for Windows convierte los
scripts a CRLF y el contenedor de init de SQL Server muere con
`/bin/bash^M: bad interpreter` — las bases de datos nunca se crean.

```powershell
cd C:\Proyectos\InterviewSimulator

# Nunca convertir a CRLF: todo se ejecuta en contenedores Linux
git config core.autocrlf false

# Ignorar el bit de permisos (NTFS no lo tiene → todo saldría como modificado)
git config core.filemode false

# Verificar que el árbol esté limpio de ruido
git status
```

El `.gitattributes` en la raíz del repo ya fuerza `eol=lf` en `.sh`, `Dockerfile`,
`*.sql`, `docker-compose*.yml` y `.env*`, así que el candado es doble.

---

## 3. Levantar el stack

```powershell
cd C:\Proyectos\InterviewSimulator

# Docker Desktop debe estar CORRIENDO (ícono de la ballena en la bandeja)
docker version          # si falla: abre Docker Desktop y espera a "Engine running"

docker compose up -d --build
```

Servicios expuestos:

| URL | Qué es |
|---|---|
| http://localhost:3000 | Frontend (React SPA) |
| http://localhost:5000 | Gateway YARP |
| http://localhost:5240/swagger | API + Swagger |
| http://localhost:6333/dashboard | Qdrant UI |
| http://localhost:15672 | RabbitMQ UI (`guest`/`guest`) |

Admin por defecto: `admin@sistema.com` / `Admin123!`

**Nunca** corras `docker compose down -v` — borra los volúmenes de SQL, Ollama y RabbitMQ.

---

## 4. Qué NO viajó en la copia (y hay que regenerar)

Los volúmenes **nombrados** de Docker no son carpetas, así que no se copiaron:

| Volumen | Consecuencia | Cómo se resuelve |
|---|---|---|
| `ollama_data` | Los modelos se re-descargan | Automático al primer arranque: `qwen2.5:7b` (~4.7 GB) + `nomic-embed-text` (~275 MB). Tarda. |
| `sqlserver_data` | BD vacía: se pierden usuarios, sesiones e historial de entrevistas | `docker/init-all-databases.sql` re-crea el esquema y los seeds automáticamente |
| `rabbitmq_data` | Sin estado previo de colas | Irrelevante, se recrea solo |

**Sí viajó** `data/qdrant/` (~379 MB, bind mount) → tus **29,371 vectores** siguen
intactos. Esa es la parte cara de regenerar, y está a salvo.

Descarga manual de modelos si prefieres adelantarla:

```powershell
docker exec is_ollama ollama pull qwen2.5:7b
docker exec is_ollama ollama pull nomic-embed-text
```

---

## 5. GPU (NVIDIA)

El `docker-compose.yml` reserva un dispositivo NVIDIA para Ollama. Con Docker
Desktop + backend WSL2 esto funciona **si** tienes el driver NVIDIA de Windows
actualizado (el driver de Windows expone la GPU al backend; **no** instales
drivers dentro de WSL).

```powershell
docker exec is_ollama nvidia-smi
```

Si falla, Ollama cae a CPU: sigue funcionando, pero cada respuesta pasa de
segundos a minutos. Los timeouts de 120 s (chat) y 300 s (evaluación) ya están
puestos pensando en eso.

---

## 6. Si Qdrant se siente lento (opcional)

Los bind mounts hacia `C:\` cruzan el puente entre Windows y el backend WSL2 de
Docker, que es más lento que el filesystem nativo del contenedor. Con 379 MB y
el acceso por mmap de Qdrant, puedes notarlo en el arranque y en las búsquedas.

Si te molesta, migra ese bind mount a un volumen nombrado (una sola vez):

```powershell
# 1. Crear el volumen y copiar el contenido actual
docker volume create qdrant_data
docker run --rm -v qdrant_data:/dest -v C:\Proyectos\InterviewSimulator\data\qdrant:/src alpine sh -c "cp -a /src/. /dest/"

# 2. En docker-compose.yml, en el servicio qdrant, cambiar:
#      - ./data/qdrant:/qdrant/storage
#    por:
#      - qdrant_data:/qdrant/storage
#
# 3. Y declararlo abajo, junto a sqlserver_data / ollama_data / rabbitmq_data:
#    volumes:
#      qdrant_data: {}

docker compose up -d qdrant
```

Trade-off: ganas velocidad, pero `data/qdrant/` deja de ser una carpeta que
puedas copiar/respaldar tal cual. Conserva la carpeta original como backup.

---

## 7. Desarrollo sin rebuild de contenedor

```powershell
# Backend (http://localhost:5240)
cd C:\Proyectos\InterviewSimulator\Interview_TT\Interview_Base
dotnet run

# Frontend (http://localhost:3000, proxea /api -> :5240)
cd C:\Proyectos\InterviewSimulator\Interview_TT\users-web
npm install
npm run dev

# Tests
cd C:\Proyectos\InterviewSimulator
dotnet test InterviewSimulator.sln
cd Interview_TT\users-web ; npx vitest run
```

Para esto necesitas la infraestructura arriba (SQL, Qdrant, Ollama, RabbitMQ)
pero no los contenedores de la app:

```powershell
docker compose up -d sqlserver qdrant ollama rabbitmq
```

---

## 8. Restaurar el historial de Claude Code

Claude Code indexa el historial y las memorias **por ruta del proyecto**, así que
al cambiar de `/home/angel/InterviewSimulator` a `C:\Proyectos\InterviewSimulator`
arrancarías en blanco. La copia de seguridad quedó en
`.claude-memory-backup\` dentro del proyecto.

```powershell
# 1. Abre Claude Code UNA VEZ en la carpeta nueva (esto crea el directorio
#    de proyecto con el nombre correcto), luego ciérralo:
cd C:\Proyectos\InterviewSimulator
claude
#    /exit

# 2. Localiza el directorio recién creado:
dir $env:USERPROFILE\.claude\projects

# 3. Copia el contenido del backup ahí dentro (ajusta <NOMBRE> a lo que salió):
copy C:\Proyectos\InterviewSimulator\.claude-memory-backup\* `
     $env:USERPROFILE\.claude\projects\<NOMBRE>\ /Y
xcopy C:\Proyectos\InterviewSimulator\.claude-memory-backup\memory `
      $env:USERPROFILE\.claude\projects\<NOMBRE>\memory\ /E /I /Y
```

El paso 1 es necesario porque el nombre del directorio lo genera Claude Code a
partir de la ruta; copiar a un nombre adivinado no funciona.

---

## 9. Convivencia con la copia de WSL

La copia original en `/home/angel/InterviewSimulator` sigue intacta. Dos avisos:

- **No levantes ambas a la vez.** Comparten los mismos puertos (3000, 5000, 5240,
  6333, 11434, 1433, 5672) y los mismos nombres de contenedor.
- **Elige una como fuente de verdad.** Editar en las dos y sincronizar a mano es
  la forma más rápida de perder trabajo. Cuando confirmes que la de Windows
  funciona, trata la de WSL como archivo histórico (o bórrala).
