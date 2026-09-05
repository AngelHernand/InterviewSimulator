# Complemento del Documento Final
## Trabajo Terminal I — Equipo 2026-B020

Este archivo contiene las secciones que faltan por integrar al documento de Word: el **Resumen**, los **Agradecimientos**, las **especificaciones de casos de uso extendidos** y los **diagramas** (clases, actividades, secuencia) para los Prototipos II y III, así como las **capturas de implementación** y las **Conclusiones generales**. Está redactado en el mismo estilo de los capítulos previos para que, al pegarlo, el documento se lea como una sola pieza coherente.

Las imágenes referenciadas se encuentran en la carpeta `diagramas/` de la raíz del repositorio y están listas para insertarse en Word. Cada figura tiene una nota debajo que indica el lugar exacto donde debe colocarse dentro del documento.

---

# Resumen

El presente trabajo terminal describe el desarrollo de los tres primeros prototipos de un sistema simulador de entrevistas laborales, orientado a estudiantes de la carrera de Ingeniería en Sistemas Computacionales de la Escuela Superior de Cómputo. El simulador se concibe como una herramienta de preparación previa al ingreso al mercado laboral, capaz de aplicar una entrevista adaptativa al perfil profesional elegido por el usuario, sustentada en información actualizada extraída automáticamente de fuentes especializadas del sector tecnológico, evaluada por un modelo de lenguaje a gran escala que se ejecuta localmente, y devuelta al usuario en forma de una retroalimentación cualitativa estructurada al término de cada sesión.

El primer prototipo construye el andamiaje de gestión de usuarios sobre el cual se sostienen las iteraciones posteriores, incluyendo el sistema de autenticación con tokens JWT, la rotación de refresh tokens, el bloqueo automático de cuentas tras intentos fallidos, la auditoría de las operaciones de escritura y un primer flujo funcional de entrevista a partir de un banco estático de quince preguntas técnicas. El segundo prototipo incorpora un módulo de Web Scraping automatizado, implementado como un Worker Service de .NET 8 que recorre treinta y un fuentes web especializadas y persiste el contenido extraído tras un pipeline de filtrado por calidad, idioma, relevancia y deduplicación; sobre ese corpus opera, en una segunda fase, un pipeline de Retrieval-Augmented Generation que transforma los datos en una representación vectorial consultable mediante una base de datos Qdrant. El tercer prototipo introduce el Motor de Inteligencia Artificial, que orquesta entrevistas adaptativas en doce turnos deterministas, recupera el contexto técnico del corpus vectorial y combina cinco preguntas conductuales sorteadas del banco de competencias con cinco preguntas técnicas reordenadas mediante un reranker semántico, y al finalizar produce una evaluación estructurada que el usuario consulta en pantalla.

Como resultado del desarrollo se obtuvo un corpus consolidado de cuatro mil setecientas sesenta y cuatro preguntas y treinta y cuatro mil cincuenta y ocho documentos técnicos extraídos de fuentes en español e inglés, transformados en veintinueve mil trescientos setenta y un vectores semánticos en la colección de Qdrant. El sistema completo se ejecuta de manera local y autocontenida, sin depender de servicios externos de inferencia, y se respalda con una batería de ciento treinta y ocho pruebas automatizadas que validan tanto la lógica de cada componente como la integración entre los tres prototipos. Los prototipos cuarto y quinto, correspondientes al reconocimiento de voz y al entorno inmersivo, quedan documentados como trabajo futuro y serán abordados en la siguiente fase del proyecto.

---

# Agradecimientos

Queremos expresar nuestro más sincero agradecimiento a todas las personas e instituciones que hicieron posible la realización de este trabajo terminal.

Al **Instituto Politécnico Nacional** y, particularmente, a la **Escuela Superior de Cómputo**, por habernos brindado durante los últimos años una formación técnica sólida que es la base sobre la que se construye este proyecto. Las herramientas conceptuales, las metodologías de ingeniería de software y la disciplina académica que adquirimos en nuestras aulas se ven reflejadas en cada uno de los prototipos descritos en este documento.

A nuestros directores, el **Maestro Ary Shared Rosas Carrillo** y el **Maestro Manuel Alejandro Soto Ramos**, por la guía atenta, las observaciones puntuales y la disposición permanente para resolver nuestras dudas a lo largo del semestre. Sus comentarios oportunos sobre el alcance del proyecto, sobre las decisiones técnicas que tomamos y sobre la redacción del presente reporte fueron fundamentales para mantener el rumbo del trabajo y elevar la calidad del resultado.

A nuestras **familias**, por el apoyo incondicional durante las largas jornadas de desarrollo, por la paciencia ante los plazos ajustados y por la confianza sostenida en el camino que elegimos. Su respaldo emocional y material es la condición silenciosa que hace posible cualquier logro académico.

A nuestros **compañeros** de la carrera, con quienes hemos compartido tantas horas de estudio, de discusión técnica y de trabajo en equipo. Algunos de los problemas que enfrentamos durante este proyecto se resolvieron a partir de conversaciones informales en los pasillos de ESCOM, y muchas de las decisiones que tomamos fueron pulidas gracias al intercambio de perspectivas con quienes están viviendo el mismo proceso formativo.

Finalmente, agradecemos a la **comunidad de software libre y de código abierto** que sostiene el ecosistema sobre el cual descansa nuestro sistema: a los desarrolladores de .NET, React, Entity Framework Core, Qdrant, Ollama y de los modelos de lenguaje y embeddings que utilizamos. Sin el trabajo colectivo de miles de personas que liberan sus contribuciones para que otros las usen, un proyecto de esta naturaleza, ejecutado por un equipo de tres estudiantes en un solo semestre, sería simplemente imposible.

---

# Casos de uso extendidos

A continuación se presentan las especificaciones de los casos de uso que dan forma a los Prototipos II y III, redactadas en el mismo formato utilizado en el Capítulo III para el caso de uso "Realizar test de entrevista". El Prototipo II introduce un nuevo caso de uso del lado del sistema, y el Prototipo III extiende el caso de uso original de la entrevista básica para reflejar la transición hacia la conversación adaptativa.

> **Indicación de inserción en Word**
> Pegar los casos de uso del Prototipo II en la sección **IV.1.3 Casos de Uso** (después del caso de uso CU-009 que aparece actualmente). Pegar el caso de uso extendido del Prototipo III como una nueva sección **V.1.4 Casos de Uso** (justo después de V.1.3 "Modificaciones a los prototipos anteriores").

## Caso de uso del Prototipo II — Mantener corpus de conocimiento técnico

**Figura IV.1. Caso de uso "Mantener corpus de conocimiento técnico".**

```
CASO DE USO
Mantener corpus de conocimiento técnico

ACTOR
Sistema (Worker Service programado por cron)

DESCRIPCION
El sistema, sin intervención humana, ejecuta de manera periódica el módulo de
Web Scraping con el propósito de extraer, clasificar, deduplicar y persistir
preguntas Q&A y documentos técnicos provenientes de treinta y un fuentes web
especializadas, manteniendo de esta forma un corpus actualizado de conocimiento
que posteriormente alimentará al pipeline RAG y, en última instancia, al Motor
de Inteligencia Artificial del Prototipo III.

PRECONDICION
El Worker Service se encuentra en ejecución, la base de datos SQL Server
es accesible mediante la cadena de conexión configurada, y existe acceso a
internet para conectarse a las fuentes externas.

FLUJO BASICO
ACTOR (Sistema)                                | SISTEMA
1. El cron scheduler detecta que es momento    |
   de ejecutar una sesión (según la expresión  |
   cron configurada o por primera ejecución).  |
                                               | 2. El sistema crea un nuevo scope
                                               |    de inyección de dependencias y
                                               |    obtiene una instancia de
                                               |    IScrapingOrchestrator.
3. El sistema invoca el método                 |
   RunAllScrapersAsync() del orquestador.      |
                                               | 4. El orquestador consulta el
                                               |    catálogo de fuentes activas
                                               |    desde la tabla ScrapedSources
                                               |    y comienza la iteración sobre
                                               |    cada scraper habilitado.
5. Para cada fuente, el sistema verifica que   |
   se cumplan dos condiciones: que el scraper  |
   esté habilitado en la configuración y que   |
   el tiempo transcurrido desde LastScrapedAt  |
   supere su FrequencyHours.                   |
                                               | 6. Si ambas verificaciones son
                                               |    afirmativas, el orquestador
                                               |    crea un nuevo registro
                                               |    ScrapingJob en estado Running
                                               |    e invoca el método ScrapeAsync
                                               |    del scraper correspondiente.
7. El scraper navega a las URL configuradas    |
   aplicando rate limiting con jitter entre    |
   dos mil y cinco mil milisegundos, rota el   |
   User-Agent, analiza el HTML o la respuesta  |
   de la API según la fuente, y extrae los     |
   pares pregunta-respuesta junto con los      |
   documentos técnicos relevantes.             |
                                               | 8. El sistema pasa cada elemento
                                               |    extraído por el pipeline de
                                               |    procesamiento: filtro de
                                               |    calidad, filtro de idioma,
                                               |    filtro de relevancia IT,
                                               |    clasificación automática y
                                               |    cálculo del hash SHA-256.
9. Para cada elemento, el sistema consulta la  |
   base de datos por el HashFingerprint. Si    |
   no existe, persiste el registro como        |
   contenido nuevo; si existe, incrementa el   |
   contador de duplicados y descarta la copia. |
                                               | 10. Al finalizar el procesamiento
                                               |     de la fuente, el orquestador
                                               |     actualiza el ScrapingJob a
                                               |     estado Completed con las
                                               |     métricas de la ejecución y
                                               |     registra LastScrapedAt en la
                                               |     fuente correspondiente.
11. Una vez recorridas todas las fuentes, el   |
    sistema genera un resumen consolidado en   |
    los logs y calcula la próxima ejecución    |
    según la expresión cron, entrando a un     |
    estado de espera hasta entonces.           |

FLUJO ALTERNO 1
ACTOR | SISTEMA
Una fuente individual falla con error HTTP o timeout.
6.1 El scraper de una fuente lanza una excepción durante ScrapeAsync, ya sea
    por un error HTTP, un timeout o un cambio inesperado en la estructura del
    sitio web de origen.
7.1 El orquestador captura la excepción dentro de un bloque try/catch, registra
    el error con detalle en los logs mediante Serilog, marca el ScrapingJob
    correspondiente con estado Failed y almacena el mensaje en el campo
    ErrorMessage. La ejecución continúa con el siguiente scraper de la lista,
    sin interrumpir la sesión completa.

FLUJO ALTERNO 2
ACTOR | SISTEMA
La respuesta del sitio externo es HTTP 429 (Too Many Requests).
6.2 El servidor de origen responde con código HTTP 429 indicando que el cliente
    ha excedido el límite de solicitudes permitido.
7.2 El sistema aplica la política de reintentos con retroceso exponencial
    definida con Polly, esperando 2^n segundos entre cada reintento, hasta un
    máximo de tres reintentos. Si los tres reintentos son rechazados, el scraper
    se marca como CompletedWithErrors y se registra la circunstancia en los
    logs para revisión posterior.

FLUJO ALTERNO 3
ACTOR | SISTEMA
Una pregunta extraída ya existe en la base de datos (duplicado).
8.1 El sistema calcula el hash SHA-256 del texto normalizado de una pregunta
    y consulta la base de datos por dicho HashFingerprint.
9.1 La consulta retorna un registro existente. El sistema marca el nuevo
    elemento con la bandera IsDuplicate, establece la referencia DuplicateOfId
    al registro original e incrementa el contador de duplicados en el job.
    El registro duplicado no se persiste como un nuevo elemento independiente.

FLUJO ALTERNO 4
ACTOR | SISTEMA
La fuente está deshabilitada por configuración o no cumple la frecuencia mínima.
5.1 El sistema detecta, durante la verificación previa a la ejecución, que la
    fuente tiene el parámetro Enabled en falso, o bien que aún no ha
    transcurrido el periodo FrequencyHours desde la última ejecución registrada
    en LastScrapedAt.
6.3 El orquestador omite por completo la ejecución de ese scraper, no crea
    registro de job y continúa con la siguiente fuente del catálogo.

FLUJO ALTERNO 5
ACTOR | SISTEMA
Se recibe una solicitud de cancelación durante la ejecución (CancellationToken).
6.4 Mientras el orquestador procesa los scrapers, recibe una señal de
    cancelación propagada desde el host de .NET (por ejemplo, al detener el
    contenedor con docker compose stop).
7.3 El sistema abandona el procesamiento del scraper en curso, marca su
    ScrapingJob como CompletedWithErrors si ya había avanzado, registra el
    evento en los logs e interrumpe el ciclo principal del Worker Service.

POSTCONDICION
El corpus técnico almacenado en las tablas ScrapedQuestions y ScrapedDocuments
queda actualizado con los nuevos elementos extraídos durante la sesión, los
registros de ScrapingJob documentan cada ejecución y las fechas de
LastScrapedAt de las fuentes procesadas reflejan el momento más reciente de
consulta.
```

> **Indicación**: agregar al final del caso de uso `Tabla IV.X. Especificación de caso de uso "Mantener corpus de conocimiento técnico".`

## Caso de uso del Prototipo II — Procesar contenido para corpus vectorial RAG

**Figura IV.2. Caso de uso "Procesar contenido para corpus vectorial RAG".**

```
CASO DE USO
Procesar contenido para corpus vectorial RAG

ACTOR
Sistema (Worker Service del pipeline RAG, invocado bajo demanda)

DESCRIPCION
El sistema, en una ejecución bajo demanda activada con el perfil pipeline de
Docker Compose, toma el contenido recientemente persistido por el módulo de
scraping y lo transforma en una representación vectorial consultable. El
contenido se limpia, se segmenta en fragmentos manejables, se vectoriza
mediante un modelo de embeddings y se persiste en la base de datos vectorial
Qdrant, donde quedará disponible para la búsqueda semántica que realizará el
Motor de Inteligencia Artificial del Prototipo III.

PRECONDICION
Caso de uso "Mantener corpus de conocimiento técnico" ha producido nuevos
registros en ScrapedQuestions o en ScrapedDocuments. El servidor Ollama
expone el endpoint compatible con OpenAI en /v1/embeddings y el servicio
Qdrant es accesible en el puerto 6333.

FLUJO BASICO
ACTOR (Sistema)                                | SISTEMA
1. El operador lanza el contenedor rag-worker  |
   con el comando docker compose --profile     |
   pipeline up rag-worker.                     |
                                               | 2. El sistema carga la
                                               |    configuración RagPipeline
                                               |    desde appsettings.json y
                                               |    registra los servicios
                                               |    del pipeline en el contenedor
                                               |    de inyección de dependencias.
3. El RagWorker consulta la tabla              |
   ProcessingStatuses y obtiene los registros  |
   de ScrapedQuestions y ScrapedDocuments      |
   que se encuentran en estado Pending o       |
   Failed, agrupándolos en lotes de tamaño     |
   BatchSize (por defecto, 32).                |
                                               | 4. Para cada registro del lote,
                                               |    el sistema aplica el
                                               |    HtmlTextCleaner que remueve
                                               |    etiquetas, scripts y
                                               |    artefactos del HTML original,
                                               |    normalizando el contenido a
                                               |    texto plano coherente.
5. El sistema enruta cada registro al chunker  |
   apropiado: InterviewQuestionChunker para    |
   los pares Q&A (que se conservan como un     |
   único chunk) y RecursiveTextChunker para    |
   los documentos largos (que se dividen en    |
   fragmentos de aproximadamente 750 tokens    |
   con solapamiento de 100 tokens).            |
                                               | 6. Para cada chunk resultante,
                                               |    el sistema construye el
                                               |    payload con sus metadatos
                                               |    (text, question_text,
                                               |    category, difficulty_level,
                                               |    technology, tags, source_name).
7. El sistema envía el batch de textos al      |
   OllamaEmbeddingClient, que invoca el        |
   endpoint /v1/embeddings de Ollama con el    |
   modelo nomic-embed-text y recibe los        |
   embeddings de 768 dimensiones.              |
                                               | 8. El sistema empaqueta cada
                                               |    embedding junto con su
                                               |    payload en un punto Qdrant
                                               |    y los envía mediante
                                               |    UpsertAsync al endpoint REST
                                               |    de la colección
                                               |    interview_questions.
9. Al confirmar la persistencia exitosa, el    |
   sistema actualiza el estado del registro    |
   correspondiente en ProcessingStatuses a     |
   Completed y registra la métrica en los      |
   logs estructurados.                         |
                                               | 10. El RagWorker continúa con el
                                               |     siguiente batch hasta agotar
                                               |     los registros pendientes y,
                                               |     al concluir, genera un
                                               |     resumen consolidado en los
                                               |     logs.

FLUJO ALTERNO 1
ACTOR | SISTEMA
Ollama no responde durante la generación de embeddings.
7.1 El cliente OllamaEmbeddingClient lanza una excepción al no recibir
    respuesta del endpoint /v1/embeddings, ya sea por timeout o por error HTTP.
8.1 El sistema aplica la política de Polly de retry con backoff exponencial,
    hasta un máximo de tres reintentos. Si después de los tres reintentos
    persiste el error, el circuit breaker se abre durante una ventana de
    treinta segundos para evitar saturar al servicio. El registro afectado se
    marca con estado Failed en ProcessingStatuses junto con el detalle del
    error en ErrorMessage, y el pipeline continúa con el siguiente batch.

FLUJO ALTERNO 2
ACTOR | SISTEMA
Qdrant rechaza el upsert con error HTTP.
8.2 El cliente QdrantClient recibe una respuesta HTTP no exitosa al intentar
    el upsert de un batch de puntos.
9.2 El sistema aplica la política de retry de Polly idéntica a la anterior,
    con tres reintentos y backoff exponencial. Al haber declarado el upsert
    como naturalmente idempotente en Qdrant (el mismo identificador actualiza
    el punto existente), no se generan duplicados a pesar de los reintentos.
    Si los reintentos fallan, los registros del batch se marcan como Failed.

FLUJO ALTERNO 3
ACTOR | SISTEMA
El pipeline se interrumpe antes de procesar todo el corpus.
3.1 Durante una ejecución prolongada (típicamente quince a veinte horas para
    el corpus completo), el contenedor rag-worker se detiene por causa de
    fuerza mayor (apagado del host, falla de energía, comando de detención).
4.1 Al reiniciarse, el RagWorker consulta nuevamente la tabla
    ProcessingStatuses y procesa exclusivamente los registros que quedaron en
    estado Pending o Failed, evitando reprocesar los Completed. Gracias a la
    idempotencia del upsert en Qdrant, incluso si un registro se reprocesa
    por casualidad, el resultado final es consistente.

POSTCONDICION
La colección interview_questions de Qdrant contiene los embeddings vectoriales
de todo el contenido procesado, junto con su payload de metadatos. Cada
registro de ScrapedQuestions y ScrapedDocuments cuenta con una entrada en
ProcessingStatuses con estado Completed que documenta su indexación exitosa.
El corpus queda disponible para ser consultado por búsqueda semántica desde
el Prototipo III.
```

> **Indicación**: agregar al final `Tabla IV.Y. Especificación de caso de uso "Procesar contenido para corpus vectorial RAG".`

## Caso de uso del Prototipo III — Realizar entrevista adaptativa con IA (extiende "Realizar test de entrevista")

Este caso de uso constituye la **extensión natural** del caso de uso "Realizar test de entrevista" definido en el Capítulo III. El actor sigue siendo el usuario regular y la postcondición continúa siendo la visualización de una evaluación, pero el flujo básico se reescribe por completo para reflejar la sustitución del test estático por la conversación adaptativa con el modelo de lenguaje. Los flujos alternos del caso de uso original que aún aplican (sesión expirada, recarga de página, pérdida de conectividad) se conservan en su esencia y se complementan con flujos adicionales que cubren las nuevas formas de fallo que introduce el motor de inteligencia artificial.

**Figura V.1. Caso de uso "Realizar entrevista adaptativa con IA".**

```
CASO DE USO
Realizar entrevista adaptativa con IA  (extiende: Realizar test de entrevista)

ACTOR
Usuario regular

DESCRIPCION
Un usuario regular, ya autenticado en el sistema, realiza una entrevista
laboral simulada en la que selecciona un perfil profesional de la lista
catalogada, un nivel de seniority y un subconjunto de tecnologías de su
interés. El sistema construye dinámicamente el contexto de la conversación
combinando preguntas técnicas recuperadas del corpus vectorial con preguntas
conductuales sorteadas del banco interno, y conduce una entrevista de doce
turnos con un modelo de lenguaje a gran escala que se ejecuta localmente.
Al finalizar la entrevista, el usuario consulta una evaluación cualitativa
estructurada con puntuaciones por competencia, fortalezas, áreas de mejora y
una recomendación final.

PRECONDICION
Caso de uso "Iniciar sesión" (Capítulo III). El servicio Ollama tiene
cargado el modelo de chat configurado en la variable de entorno
OLLAMA_CHAT_MODEL. La colección interview_questions de Qdrant cuenta con
contenido indexado.

FLUJO BASICO
ACTOR (Usuario)                                | SISTEMA
1. El usuario, autenticado, accede a la        |
   pantalla InterviewSetup desde el menú       |
   principal de la aplicación.                 |
                                               | 2. El sistema consulta el
                                               |    catálogo de perfiles desde
                                               |    el endpoint /api/profiles y
                                               |    renderiza la pantalla con la
                                               |    lista de perfiles agrupados
                                               |    por área, junto con los
                                               |    selectores de nivel y de
                                               |    tecnologías.
3. El usuario selecciona el perfil que desea   |
   practicar (por ejemplo, Backend Developer), |
   elige uno de los niveles disponibles        |
   (Junior, Mid o Senior) y marca el           |
   subconjunto de tecnologías de su interés    |
   dentro del stack del perfil. Posteriormente |
   da clic en el botón "Comenzar entrevista".  |
                                               | 4. El sistema invoca el endpoint
                                               |    POST /api/interviews/configure
                                               |    con los identificadores
                                               |    seleccionados. El backend
                                               |    valida la selección contra
                                               |    el catálogo, recupera del
                                               |    corpus vectorial 40
                                               |    candidatos técnicos, los
                                               |    reordena con el reranker
                                               |    semántico hasta quedarse con
                                               |    los 10 más relevantes,
                                               |    sortea 5 preguntas
                                               |    conductuales estratificadas
                                               |    y construye el system prompt
                                               |    completo.
                                               | 5. El sistema persiste la nueva
                                               |    InterviewSession en estado
                                               |    EnCurso, llama al servicio
                                               |    Ollama para generar la
                                               |    apertura conversacional
                                               |    (turno T1) y devuelve el
                                               |    primer mensaje al frontend.
6. El usuario es redirigido a la pantalla      |
   InterviewChat, donde lee el saludo y la     |
   pregunta inicial del entrevistador          |
   virtual. Escribe su respuesta en el campo   |
   de texto y da clic en "Enviar".             |
                                               | 7. El sistema invoca el endpoint
                                               |    POST /api/interviews/{id}/
                                               |    messages, valida la sesión,
                                               |    persiste el mensaje del
                                               |    candidato, calcula el número
                                               |    del próximo turno e inyecta
                                               |    en el system prompt la
                                               |    directiva forzada
                                               |    correspondiente al turno
                                               |    (conductual si T2 a T6,
                                               |    técnica si T7 a T11, cierre
                                               |    si T12).
                                               | 8. El sistema llama al servicio
                                               |    Ollama con la lista de
                                               |    mensajes y, con la respuesta
                                               |    obtenida, evalúa si contiene
                                               |    el marcador [FIN_ENTREVISTA]
                                               |    o señales de despedida
                                               |    naturales. Persiste la
                                               |    respuesta del entrevistador
                                               |    y devuelve el mensaje al
                                               |    frontend, indicando si la
                                               |    entrevista ha concluido.
9. El usuario continúa la conversación turno   |
   tras turno, leyendo cada pregunta y         |
   redactando su respuesta. La interfaz        |
   muestra el historial completo en una vista  |
   tipo chat.                                  |
                                               | 10. Al detectar el cierre de la
                                               |     entrevista (en el turno T12
                                               |     o por despedida natural),
                                               |     el sistema invoca de manera
                                               |     automática el endpoint
                                               |     POST /api/interviews/{id}/
                                               |     end y construye el prompt
                                               |     de evaluación con el
                                               |     historial completo.
11. El usuario es redirigido a la pantalla     |
    InterviewResults, donde observa la         |
    evaluación final del sistema con todos     |
    los apartados generados.                   |
                                               | 12. El sistema llama a Ollama
                                               |     con el prompt de evaluación
                                               |     (temperatura 0.3 y MaxTokens
                                               |     2048), parsea la respuesta
                                               |     JSON, persiste la
                                               |     evaluación en la sesión y
                                               |     la devuelve al frontend.
13. El usuario revisa la puntuación general,   |
    las puntuaciones por competencia con sus   |
    justificaciones, las fortalezas, las áreas |
    de mejora y la recomendación final         |
    (Apto, Con reservas o No apto). Tiene la   |
    opción de consultar el historial completo  |
    de mensajes desde la misma pantalla.       |

FLUJO ALTERNO 1
ACTOR | SISTEMA
El catálogo de perfiles no se carga.
2.1 El frontend invoca /api/profiles y recibe un error HTTP o un timeout.
3.1 El sistema muestra un mensaje de error en la pantalla InterviewSetup,
    deshabilita el botón "Comenzar entrevista" y ofrece la opción de
    reintentar la carga. La sesión del usuario no se ve afectada.

FLUJO ALTERNO 2
ACTOR | SISTEMA
La selección del usuario es inválida (perfil inexistente o nivel incorrecto).
3.2 El usuario manipula los identificadores del request mediante herramientas
    de desarrollo del navegador o el catálogo cambia entre la carga y el
    envío.
4.1 El backend valida la selección y, al detectar que el perfil o el nivel no
    se encuentran en el catálogo, responde con HTTP 400 y un mensaje
    descriptivo. El frontend muestra el error al usuario y no crea ninguna
    sesión.

FLUJO ALTERNO 3
ACTOR | SISTEMA
Qdrant no está disponible al construir el contexto técnico.
4.2 El servicio QdrantSearchClient lanza una excepción al intentar consultar
    la colección, ya sea por servicio caído o por colección inexistente.
5.1 El sistema captura la excepción, registra una advertencia en los logs y
    continúa construyendo la entrevista sin contexto técnico, apoyándose
    únicamente en las preguntas conductuales sorteadas. La entrevista no se
    interrumpe; el system prompt simplemente omite los bloques CONTEXTO
    TÉCNICO y MATERIAL DE REFERENCIA.

FLUJO ALTERNO 4
ACTOR | SISTEMA
Ollama no responde al generar la apertura.
5.2 El servicio Ollama no responde dentro del timeout de 120 segundos al
    invocar la generación del primer mensaje del entrevistador, o responde
    con un contenido vacío.
6.1 El sistema descarta la sesión recién creada en memoria, no la persiste y
    devuelve al frontend un mensaje de error solicitando reintentar en unos
    segundos. El usuario permanece en la pantalla InterviewSetup con su
    selección preservada.

FLUJO ALTERNO 5
ACTOR | SISTEMA
Ollama devuelve respuesta vacía durante un turno de la conversación.
7.1 Durante el procesamiento de un mensaje del candidato, el sistema invoca
    a Ollama y recibe una respuesta con content vacío, sin error HTTP.
8.1 El sistema aplica una estrategia de retry escalonado de hasta tres
    intentos con estrategias diferentes en cada uno: el primero con el input
    completo, el segundo sin la inyección de la directiva forzada y el
    tercero con el historial recortado a los últimos seis mensajes. Si los
    tres intentos fallan, el mensaje del candidato previamente persistido
    se elimina del historial mediante DeleteMessageByOrdenAsync para permitir
    un reintento limpio sin generar duplicados, y se devuelve al frontend un
    mensaje pidiendo reenviar la respuesta.

FLUJO ALTERNO 6
ACTOR | SISTEMA
La sesión del usuario expira durante la conversación.
9.1 El usuario, mientras responde una pregunta del entrevistador, no envía
    su respuesta antes del vencimiento del JWT.
10.1 Al intentar enviar el mensaje, el sistema responde con HTTP 401. El
     interceptor de Axios invoca de manera automática /auth/refresh con el
     refresh token; si la renovación es exitosa, reintenta la petición
     original sin que el usuario lo note. Si la renovación falla, el sistema
     redirige al usuario a la pantalla de inicio de sesión y la sesión de
     entrevista permanece almacenada en estado EnCurso para una posible
     continuación posterior.

FLUJO ALTERNO 7
ACTOR | SISTEMA
El usuario decide finalizar la entrevista antes del turno doce.
9.2 El usuario considera que ha respondido suficiente y da clic en el botón
    "Finalizar entrevista" disponible en la interfaz de InterviewChat.
10.2 El sistema invoca directamente el endpoint POST /api/interviews/{id}/end
     sin esperar al turno T12 ni al marcador [FIN_ENTREVISTA]. Si la sesión
     tiene al menos un mensaje del candidato, el sistema procede a generar
     la evaluación; en caso contrario, devuelve un mensaje informando que
     no se puede evaluar una entrevista vacía.

FLUJO ALTERNO 8
ACTOR | SISTEMA
La generación de la evaluación final produce JSON malformado.
12.1 Al invocar Ollama para producir la evaluación, la respuesta recibida no
     es un JSON parseable, ya sea porque viene envuelta en Markdown, porque
     contiene texto adicional o porque está truncada.
13.1 El sistema ejecuta hasta tres reintentos de la llamada y, en cada uno,
     intenta extraer el JSON entre la primera llave de apertura y la última
     llave de cierre. Si los tres intentos fallan, construye una evaluación
     de respaldo con puntuacionGeneral igual a cero, nivelEvaluado "N/A" y
     recomendacion "Con reservas", y la persiste como evaluación válida para
     que el flujo no se rompa frente al usuario.

FLUJO ALTERNO 9
ACTOR | SISTEMA
El usuario consulta una entrevista ya finalizada.
11.1 El usuario navega desde InterviewHistory hacia una sesión cuyo Estado ya
     es Finalizada y cuenta con EvaluacionJson persistido.
12.2 El sistema detecta la idempotencia de EndInterviewAsync y devuelve la
     evaluación previamente almacenada sin invocar al modelo de lenguaje,
     evitando costos innecesarios de inferencia y posibles inconsistencias
     entre dos evaluaciones del mismo historial.

POSTCONDICION
La sesión InterviewSession queda registrada en la base de datos con Estado
Finalizada, FechaFin establecida y EvaluacionJson serializado. El usuario
visualiza la evaluación generada en la pantalla InterviewResults y dispone
del historial completo de mensajes para consultarlo desde InterviewHistory.
```

> **Indicación**: agregar al final `Tabla V.Z. Especificación de caso de uso "Realizar entrevista adaptativa con IA".`

---

# Diagramas — Prototipo II

Esta sección contiene los diagramas UML de clases, actividad y secuencia correspondientes al Prototipo II. Las figuras se encuentran en la carpeta `diagramas/` del repositorio y deben insertarse en el Capítulo IV en los puntos que se indican a continuación.

## Figura IV.3. Diagrama de Clases — Prototipo II (Web Scraping + RAG)

> **Imagen:** `diagramas/01_clases_prototipo_II.png`
> **Insertar en Word:** dentro de la sección **IV.2.5 Diagramas de Flujo**, **antes** del subapartado IV.2.5.1, o como nueva sección IV.2.5.0 "Diagrama de Clases". Acompaña la lectura con el siguiente texto introductorio.

**Texto que precede a la figura:**

A continuación se presenta el diagrama de clases del módulo de Web Scraping y del pipeline RAG, organizado en cuatro capas verticales que reflejan la disposición lógica del sistema descrita en la sección IV.2.3. La capa superior agrupa la jerarquía de scrapers, encabezada por la interfaz `IScraper` y la clase abstracta `BaseScraper`, de la cual heredan los treinta y un scrapers concretos que conocen los detalles particulares de cada fuente. A la derecha aparece el `ScrapingOrchestrator`, que actúa como punto de entrada y que mantiene una asociación con la colección completa de scrapers y con los servicios de clasificación y persistencia.

La segunda capa muestra las dos clases de clasificación, `KeywordClassifier` para preguntas y `ContentClassifier` para documentos, ambas con responsabilidades análogas pero adaptadas al tipo de contenido que procesan. La tercera capa contiene la abstracción de persistencia: `ScrapedDataRepository` encapsula las operaciones de acceso a datos y delega en el `ScrapingDbContext` de Entity Framework Core. La capa inferior agrupa los servicios específicos del pipeline RAG: el limpiador HTML, el segmentador de texto, el cliente de embeddings y el cliente de Qdrant, todos coordinados por la clase `RagWorker` que opera como background service independiente.

Las flechas con triángulo blanco y línea continua representan herencia, las flechas con triángulo blanco y línea punteada representan realización de interfaz, y las flechas con punta abierta representan dependencias y asociaciones de uso entre los componentes.

## Figura IV.4. Diagrama de Actividad — Sesión de scraping completa

> **Imagen:** `diagramas/02_actividad_scraping.png`
> **Insertar en Word:** dentro de la sección **IV.2.6.1 Actividad: Sesión de scraping completa**, sustituyendo o complementando la descripción textual existente.

**Texto que precede a la figura:**

El diagrama de actividad que se muestra a continuación traduce a una representación gráfica el flujo descrito previamente. La actividad inicia con el arranque del Worker Service y avanza por las fases de configuración, carga del catálogo y entrada al bucle principal. Para cada fuente se evalúan dos condiciones: que el scraper esté habilitado y que la frecuencia configurada permita su ejecución en el momento actual. Solo cuando ambas condiciones se cumplen se crea el registro de trabajo, se ejecuta la extracción y se aplica el pipeline de procesamiento. Al concluir todos los scrapers la actividad finaliza con la generación del resumen consolidado.

## Figura IV.5. Diagrama de Secuencia — Ejecución del ScrapingWorker

> **Imagen:** `diagramas/03_secuencia_scraping.png`
> **Insertar en Word:** dentro de la sección **IV.2.7.1 Secuencia: Ejecución del Worker**, sustituyendo o complementando la descripción textual existente.

**Texto que precede a la figura:**

El diagrama de secuencia ilustra las interacciones temporales entre los seis participantes que intervienen durante una sesión completa de scraping. La conversación comienza cuando el Worker invoca el método `RunAllScrapersAsync` en el orquestador, el cual consulta las fuentes activas en el repositorio. Dentro de un fragmento marcado como `loop`, se muestra cómo, para cada scraper habilitado, el orquestador invoca el método `ScrapeAsync`, clasifica el contenido recibido, verifica la deduplicación contra la base de datos y persiste los registros nuevos. Las líneas continuas representan llamadas síncronas y las líneas punteadas representan retornos. Las barras verticales sobre las lifelines indican los periodos de activación de cada participante.

---

# Diagramas — Prototipo III

## Figura V.2. Diagrama de Clases — Motor de Inteligencia Artificial

> **Imagen:** `diagramas/04_clases_prototipo_III.png`
> **Insertar en Word:** como nueva sección **V.2.7 Diagrama de Clases del Motor IA**, justo después de V.2.6 "Diseño del sistema de evaluación".

**Texto que precede a la figura:**

El diagrama de clases del Motor de Inteligencia Artificial se organiza en cuatro estratos: la capa de presentación, donde reside el `InterviewController` que recibe las peticiones HTTP del frontend; el orquestador central, materializado en la clase `InterviewService`, que mantiene asociaciones con cinco clientes especializados expresados como interfaces; la capa de implementaciones concretas, donde cada interfaz cuenta con su implementación correspondiente (`QdrantSearchClient`, `BehavioralQuestionProvider`, `OllamaClient`, `LlmReranker` e `InterviewSessionStore`); y la capa de modelos de dominio, donde se ubican las entidades de la conversación (`InterviewSession`, `InterviewMessage`) y los DTOs utilizados para la comunicación con los servicios externos.

Esta arquitectura privilegia el desacoplamiento mediante interfaces: el `InterviewService` no conoce a las implementaciones concretas, sino solo a las interfaces que define, lo que facilita la sustitución de cualquiera de los clientes (por ejemplo, intercambiar el reranker basado en modelo de lenguaje por un reranker basado en cross-encoder) sin modificar el orquestador. Las flechas con triángulo blanco indican la relación de realización entre cada implementación concreta y su interfaz correspondiente.

## Figura V.3. Diagrama de Actividad — Flujo conversacional T1 a T12

> **Imagen:** `diagramas/05_actividad_entrevista.png`
> **Insertar en Word:** como nueva sección **V.2.8 Diagrama de Actividad** dentro del Capítulo V, complementando la descripción textual de la sección V.2.5 ("Estructura conversacional de la entrevista").

**Texto que precede a la figura:**

El diagrama de actividad describe el flujo completo de una entrevista desde el momento en que el usuario configura los parámetros hasta la generación de la evaluación final. La actividad inicia con la configuración del perfil, el nivel y las tecnologías, y continúa con la fase de preparación del contexto en la que el sistema recupera fragmentos desde Qdrant, los reordena con el reranker y sortea las preguntas conductuales desde SQL Server. Una vez construido el system prompt, la conversación entra en su fase de doce turnos. El diamante de decisión muestra cómo, en cada turno, el sistema inyecta la directiva apropiada (conductual entre T2 y T6, técnica entre T7 y T11, cierre en T12) y evalúa si la respuesta del modelo contiene el marcador de fin de entrevista. Si lo contiene, la actividad transita al subflujo de evaluación final; en caso contrario, regresa al inicio del bucle para procesar el siguiente turno.

## Figura V.4. Diagrama de Secuencia — `ConfigureInterviewAsync`

> **Imagen:** `diagramas/06_secuencia_configure.png`
> **Insertar en Word:** como nueva sección **V.2.9 Diagrama de Secuencia: Configuración de la entrevista**.

**Texto que precede a la figura:**

El diagrama de secuencia siguiente muestra las interacciones que se desencadenan cuando el usuario solicita iniciar una entrevista. Tras la solicitud HTTP, el `InterviewController` delega en `InterviewService`, que a su vez consulta al cliente de Qdrant para obtener cuarenta candidatos técnicos, invoca al `LlmReranker` para reordenarlos y reducirlos a los diez más relevantes, solicita las cinco preguntas conductuales al `BehavioralQuestionProvider`, construye el system prompt y finalmente pide a `OllamaClient` la apertura conversacional. La sesión completa se persiste antes de retornar el primer mensaje al usuario.

## Figura V.5. Diagrama de Secuencia — `SendMessageAsync` con retry escalonado

> **Imagen:** `diagramas/07_secuencia_send_message.png`
> **Insertar en Word:** como nueva sección **V.2.10 Diagrama de Secuencia: Procesamiento de un turno**.

**Texto que precede a la figura:**

Este diagrama ilustra el comportamiento del sistema durante un turno cualquiera de la conversación, con énfasis particular en el retry escalonado descrito en la sección V.3.5. El fragmento marcado como `alt` agrupa los tres intentos consecutivos que se realizan cuando el modelo de lenguaje devuelve respuestas vacías; cada intento aplica una estrategia distinta sobre el mismo input, lo que permite descartar hipótesis específicas sobre la causa del fallo. Cuando alguno de los intentos produce una respuesta válida, el flujo continúa con la detección del cierre y la persistencia de la respuesta del entrevistador.

---

# Implementación — Capturas de código

Esta sección agrupa los fragmentos de código más representativos de la implementación de los Prototipos II y III. Cada fragmento está acompañado de un párrafo explicativo en el estilo del Capítulo III, e incluye una indicación del lugar exacto dentro del documento donde debe insertarse.

## Capítulo IV — Implementación del módulo de scraping

> **Indicación**: insertar como nueva sección **IV.2.10 Capturas de implementación** después del Anexo B del Capítulo IV.

### IV.2.10.1 Interfaz IScraper y clase base BaseScraper

La piedra angular del módulo de scraping es la interfaz `IScraper`, que define el contrato mínimo que cualquier scraper debe cumplir para poder integrarse al orquestador sin modificar su código. La clase abstracta `BaseScraper` implementa la infraestructura común a todos los scrapers (rate limiting, manejo de errores, registro estructurado en logs) y delega en sus clases hijas la lógica específica de cada fuente mediante el método abstracto `ScrapeAsync`.

```csharp
// Scraping_module/src/InterviewSimulator.Scraping.Core/Interfaces/IScraper.cs
namespace InterviewSimulator.Scraping.Core;

public interface IScraper
{
    string SourceName { get; }
    Task<ScrapingResult> ScrapeAsync(CancellationToken ct = default);
}

// Scraping_module/src/InterviewSimulator.Scraping.Scrapers/BaseScraper.cs
public abstract class BaseScraper : IScraper
{
    protected readonly HttpClient _http;
    protected readonly ILogger _logger;
    protected readonly ScraperSettings _settings;
    private static readonly Random _rng = new();

    protected BaseScraper(HttpClient http, ILogger logger, ScraperSettings settings)
    {
        _http = http; _logger = logger; _settings = settings;
    }

    public abstract string SourceName { get; }

    public abstract Task<ScrapingResult> ScrapeAsync(CancellationToken ct = default);

    // Jitter de 2-5 segundos entre solicitudes para no saturar el servidor de origen.
    protected async Task ApplyRateLimitAsync(CancellationToken ct)
    {
        var delay = _rng.Next(2000, 5000);
        await Task.Delay(delay, ct);
    }

    protected async Task<string> FetchHtmlAsync(string url, CancellationToken ct)
    {
        await ApplyRateLimitAsync(ct);
        _http.DefaultRequestHeaders.UserAgent.Clear();
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(RotateUserAgent());
        var resp = await _http.GetAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadAsStringAsync(ct);
    }

    private string RotateUserAgent() => UserAgents[_rng.Next(UserAgents.Length)];
}
```

### IV.2.10.2 Orquestador ScrapingOrchestrator

El orquestador es la clase que recorre el catálogo de fuentes, verifica las condiciones de habilitación y frecuencia, ejecuta cada scraper en aislamiento (capturando sus excepciones para no detener al resto) y consolida los resultados en un resumen al cierre de la sesión.

```csharp
// Scraping_module/src/InterviewSimulator.Scraping.Scrapers/ScrapingOrchestrator.cs
public class ScrapingOrchestrator : IScrapingOrchestrator
{
    private readonly IEnumerable<IScraper> _scrapers;
    private readonly IQuestionClassifier _qClassifier;
    private readonly IContentClassifier _cClassifier;
    private readonly IScrapedDataRepository _repo;
    private readonly ILogger<ScrapingOrchestrator> _logger;

    public async Task<SessionSummary> RunAllScrapersAsync(CancellationToken ct = default)
    {
        var sources = await _repo.GetActiveSourcesAsync(ct);
        var summary = new SessionSummary { StartedAt = DateTime.UtcNow };

        foreach (var scraper in _scrapers)
        {
            if (ct.IsCancellationRequested) break;
            var src = sources.FirstOrDefault(s => s.Name == scraper.SourceName);
            if (src is null || !src.IsActive) continue;
            if (src.LastScrapedAt is not null &&
                src.LastScrapedAt.Value.AddHours(src.ScrapingFrequencyHours) > DateTime.UtcNow)
                continue; // aún no toca

            var job = await _repo.CreateJobAsync(src.Id, ct);
            try
            {
                var result = await scraper.ScrapeAsync(ct);
                await ProcessQuestionsAsync(result.Questions, src.Id, job, ct);
                await ProcessDocumentsAsync(result.Documents, src.Id, job, ct);
                await _repo.MarkJobCompletedAsync(job.Id, ct);
                summary.Successful++;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Scraper {Source} falló", scraper.SourceName);
                await _repo.MarkJobFailedAsync(job.Id, ex.Message, ct);
                summary.Failed++;
            }
        }

        summary.CompletedAt = DateTime.UtcNow;
        _logger.LogInformation("Sesión de scraping completada: {S} éxitos, {F} fallos",
            summary.Successful, summary.Failed);
        return summary;
    }
}
```

### IV.2.10.3 Pipeline RAG — generación de embeddings y persistencia en Qdrant

El núcleo del pipeline RAG está en el método `ExecuteAsync` del `RagWorker`, que toma los registros pendientes desde SQL Server, los limpia, los segmenta, genera sus embeddings con el modelo `nomic-embed-text` a través de Ollama y los persiste en Qdrant. La política de retry con Polly está envuelta alrededor de las llamadas HTTP a ambos servicios externos.

```csharp
// Scraping_module/src/InterviewSimulator.RAG.Worker/RagWorker.cs
public class RagWorker : BackgroundService
{
    private readonly HtmlTextCleaner _cleaner;
    private readonly IChunker _chunker;
    private readonly IEmbeddingClient _embedder;
    private readonly IVectorStore _vectorStore;
    private readonly RagPipelineSettings _settings;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var pending = await _repo.GetPendingAsync(_settings.BatchSize, ct);
        while (pending.Any() && !ct.IsCancellationRequested)
        {
            // 1. Limpieza HTML
            var cleaned = pending.Select(p => _cleaner.Clean(p.RawContent)).ToList();

            // 2. Chunking (Q&A → 1 chunk; documento → fragmentos de ~750 tokens)
            var chunks = cleaned.SelectMany((text, i) =>
                _chunker.Chunk(text, pending[i].Id)).ToList();

            // 3. Embedding en batch (con Polly retry + circuit breaker)
            var vectors = await _embedder.EmbedBatchAsync(
                chunks.Select(c => c.Text).ToList(), ct);

            // 4. Upsert idempotente en Qdrant
            var points = chunks.Zip(vectors, (c, v) => new QdrantPoint
            {
                Id = c.Id,
                Vector = v,
                Payload = c.BuildPayload()
            }).ToList();
            await _vectorStore.UpsertAsync(_settings.QdrantCollectionName, points, ct);

            // 5. Marcar Completed
            await _repo.MarkCompletedAsync(pending.Select(p => p.Id), ct);
            pending = await _repo.GetPendingAsync(_settings.BatchSize, ct);
        }
    }
}
```

## Capítulo V — Implementación del Motor IA

> **Indicación**: insertar como nueva sección **V.3.8 Capturas de implementación** después de V.3.7 ("Detección de cierre").

### V.3.8.1 OllamaClient — cliente HTTP del servidor de inferencia

El `OllamaClient` encapsula toda la comunicación con el servidor Ollama. Su responsabilidad es traducir la petición de alto nivel del orquestador a una solicitud HTTP correctamente formada hacia el endpoint `/api/chat`, aplicar las configuraciones por defecto cuando el caller no las especifica explícitamente, deserializar la respuesta y exponer las métricas que permiten diagnosticar el comportamiento del modelo.

```csharp
// Interview_TT/Interview_Base/Services/OllamaClient.cs
public class OllamaClient : IOllamaClient
{
    private readonly HttpClient _http;
    private readonly ILogger<OllamaClient> _logger;
    private readonly string _model;
    private readonly float _temperature;
    private readonly int _maxTokens;
    private readonly int _numCtx;

    public OllamaClient(HttpClient http, IConfiguration config,
                       ILogger<OllamaClient> logger)
    {
        _http = http;
        _logger = logger;
        _model = config["Ollama:Model"] ?? "qwen2.5:7b";
        _temperature = float.Parse(config["Ollama:Temperature"] ?? "0.7");
        _maxTokens = int.Parse(config["Ollama:MaxTokens"] ?? "1024");
        _numCtx = int.Parse(config["Ollama:NumCtx"] ?? "16384");
    }

    public async Task<string> GenerateAsync(OllamaRequest request,
                                            CancellationToken ct = default)
    {
        // Si el caller no especificó modelo/opciones, aplicar defaults.
        // Los campos son nullable a propósito: un valor 0 explícito (p. ej.
        // Temperature = 0 del LlmReranker) no se trata como "no especificado".
        request.Model ??= _model;
        request.Options ??= new OllamaOptions();
        request.Options.Temperature ??= _temperature;
        request.Options.MaxTokens ??= _maxTokens;
        request.Options.NumCtx ??= _numCtx;

        var json = JsonSerializer.Serialize(request);
        var content = new StringContent(json, Encoding.UTF8, "application/json");
        var response = await _http.PostAsync("/api/chat", content, ct);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadAsStringAsync(ct);
        var ollamaResp = JsonSerializer.Deserialize<OllamaResponse>(body);
        if (string.IsNullOrWhiteSpace(ollamaResp?.Message?.Content))
        {
            _logger.LogWarning("Ollama devolvió respuesta vacía. " +
                "promptTokens={Prompt} evalTokens={Eval} doneReason={Reason}",
                ollamaResp?.PromptEvalCount, ollamaResp?.EvalCount,
                ollamaResp?.DoneReason);
            return string.Empty;
        }
        return ollamaResp.Message.Content;
    }
}
```

### V.3.8.2 LlmReranker — reordenamiento semántico con modelo de lenguaje

El reranker recibe el pool ampliado de cuarenta candidatos provenientes de Qdrant y solicita al modelo de lenguaje que los ordene por relevancia respecto a una consulta sintética construida a partir del perfil del candidato. La temperatura se fija explícitamente en cero para favorecer el determinismo, y el método incorpora múltiples salvaguardas para tolerar respuestas malformadas del modelo.

```csharp
// Interview_TT/Interview_Base/Services/LlmReranker.cs
public class LlmReranker : IChunkReranker
{
    private readonly IOllamaClient _ollama;
    private readonly bool _enabled;
    private readonly int _maxChunkChars;
    private readonly ILogger<LlmReranker> _logger;

    public bool Enabled => _enabled;

    public async Task<List<QdrantSearchResult>> RerankAsync(
        string query, List<QdrantSearchResult> candidates, int topK,
        CancellationToken ct = default)
    {
        if (!_enabled || candidates.Count <= topK)
            return candidates.Take(topK).ToList();

        var prompt = BuildRerankPrompt(query, candidates);
        try
        {
            var response = await _ollama.GenerateAsync(new OllamaRequest
            {
                Messages = new List<OllamaChatMessage>
                {
                    new() { Role = "system", Content =
                        "Eres un evaluador de relevancia. Devuelves EXCLUSIVAMENTE " +
                        "un arreglo JSON de índices, sin texto adicional." },
                    new() { Role = "user", Content = prompt }
                },
                Options = new OllamaOptions
                {
                    Temperature = 0.0f,   // determinismo
                    MaxTokens = 512
                }
            }, ct);

            var indices = ParseIndices(response, candidates.Count);
            if (indices.Count == 0)
            {
                _logger.LogWarning("Reranker: JSON inválido, orden original");
                return candidates.Take(topK).ToList();
            }

            var reranked = indices.Select(i => candidates[i]).Take(topK).ToList();
            // padear con candidatos no usados si el LLM devolvió menos que topK
            if (reranked.Count < topK)
            {
                var seen = new HashSet<QdrantSearchResult>(reranked);
                foreach (var c in candidates)
                {
                    if (reranked.Count >= topK) break;
                    if (seen.Add(c)) reranked.Add(c);
                }
            }
            return reranked;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Reranker falló, devolviendo orden original");
            return candidates.Take(topK).ToList();
        }
    }

    private static List<int> ParseIndices(string response, int max)
    {
        var match = Regex.Match(response, @"\[([\d\s,]+)\]");
        if (!match.Success) return new List<int>();
        var seen = new HashSet<int>();
        var result = new List<int>();
        foreach (var item in match.Groups[1].Value.Split(','))
            if (int.TryParse(item.Trim(), out var n) && n - 1 >= 0 && n - 1 < max)
                if (seen.Add(n - 1)) result.Add(n - 1);
        return result;
    }
}
```

### V.3.8.3 InterviewService — orquestación con retry escalonado

El método `SendMessageAsync` es donde se concentra la lógica del retry escalonado descrita en la sección V.3.5. El siguiente fragmento muestra la estructura del bucle de tres intentos y la limpieza del mensaje del candidato cuando todos los intentos fallan.

```csharp
// Interview_TT/Interview_Base/Services/InterviewService.cs (extracto)
public async Task<ApiResponseDto<InterviewMessageDto>> SendMessageAsync(
    Guid sessionId, SendMessageRequestDto request, Guid userId)
{
    // ... validaciones de sesión, usuario y estado ...
    var session = await _store.GetByIdAsync(sessionId);
    var mensajes = await _store.GetMessagesAsync(sessionId);

    var ordenCandidato = mensajes.Count;
    await _store.AddMessageAsync(sessionId, new InterviewMessage
    {
        Rol = "candidato", Contenido = request.Mensaje,
        Orden = ordenCandidato, FechaCreacion = DateTime.UtcNow
    });

    // Construye historial y aplica directiva forzada según el turno
    var ollamaMessages = BuildOllamaMessages(session.SystemPrompt, mensajes, request.Mensaje);
    var proximoTurno = mensajes.Count(m => m.Rol == "entrevistador") + 1;
    var forced = BuildForcedTurnInstruction(session, proximoTurno);
    if (!string.IsNullOrEmpty(forced))
        ollamaMessages[0].Content +=
            "\n\n=== INSTRUCCIÓN PRIORITARIA ===\n" + forced;

    // Retry escalonado: 3 intentos con estrategias diferentes
    string respuesta = string.Empty;
    for (int intento = 1; intento <= 3; intento++)
    {
        var msgs = intento switch
        {
            1 => ollamaMessages,               // input completo
            2 => SinForcedInjection(ollamaMessages, session.SystemPrompt),
            _ => RecortarHistorial(ollamaMessages, mantenerUltimos: 6)
        };
        try
        {
            respuesta = await _ollama.GenerateAsync(new OllamaRequest
            { Messages = msgs }, default);
            if (!string.IsNullOrWhiteSpace(respuesta)) break;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Sesión {Id}: intento {N} falló", sessionId, intento);
        }
    }

    if (string.IsNullOrWhiteSpace(respuesta))
    {
        // Limpieza: borra el mensaje del candidato para permitir reintento limpio
        await _store.DeleteMessageByOrdenAsync(sessionId, ordenCandidato);
        return ApiResponseDto<InterviewMessageDto>.Fail(
            "El entrevistador tardó demasiado en responder. Reenvía tu mensaje.");
    }

    // Detección de cierre (regex tolerante + LooksLikeFarewell)
    var fin = DetectarCierre(ref respuesta);

    await _store.AddMessageAsync(sessionId, new InterviewMessage
    {
        Rol = "entrevistador", Contenido = respuesta,
        Orden = ordenCandidato + 1, FechaCreacion = DateTime.UtcNow
    });

    return ApiResponseDto<InterviewMessageDto>.Ok(new InterviewMessageDto
    {
        Rol = "entrevistador", Contenido = respuesta,
        EntrevistaFinalizada = fin
    });
}
```

### V.3.8.4 Detección de cierre con expresión regular tolerante

La detección del marcador de fin de entrevista combina una expresión regular permisiva, que captura las múltiples variantes ortográficas que el modelo de lenguaje tiende a producir, con una heurística adicional `LooksLikeFarewell` que activa el cierre automático cuando el modelo se despide en lenguaje natural pero olvida emitir el marcador.

```csharp
// Detección por regex tolerante
private static readonly Regex MarcadorRegex = new(
    @"[\[\(\*""']{0,3}\s*FIN[_\s]+ENTREVISTA\s*[\]\)\*""']{0,3}",
    RegexOptions.IgnoreCase);

private static bool DetectarCierre(ref string respuesta)
{
    var match = MarcadorRegex.Match(respuesta);
    if (match.Success)
    {
        respuesta = MarcadorRegex.Replace(respuesta, "").TrimEnd();
        return true;
    }
    return LooksLikeFarewell(respuesta);
}

private static bool LooksLikeFarewell(string respuesta)
{
    if (string.IsNullOrWhiteSpace(respuesta)) return false;
    var texto = respuesta.ToLowerInvariant();
    string[] señales = {
        "agradecerte por tu tiempo", "gracias por tu tiempo",
        "ha sido un placer", "te deseo éxito",
        "hemos cubierto todo", "esto concluye la entrevista",
        /* ... ~25 patrones más ... */
    };
    var hits = señales.Count(s => texto.Contains(s));
    if (hits < 2) return false;

    // Evita falsos positivos: si la última línea termina con pregunta abierta,
    // no es despedida real (puede ser una pausa cortés del entrevistador).
    var ultimaLinea = texto.TrimEnd().Split('\n').LastOrDefault()?.Trim() ?? "";
    return !(ultimaLinea.EndsWith("?") || ultimaLinea.Contains("¿"));
}
```

---

# Conclusiones

> **Indicación**: agregar como **Capítulo VIII: Conclusiones** del documento (sustituyendo el contenido vacío que aparece actualmente con ese título).

El desarrollo de los tres primeros prototipos del simulador de entrevistas laborales nos permite extraer cinco conclusiones generales sobre el trabajo realizado y sobre la metodología que adoptamos para ejecutarlo.

En primer lugar, **la decisión metodológica de aplicar prototipado evolutivo demostró ser acertada para el alcance y la complejidad del proyecto**. La descomposición del objetivo general en cinco prototipos progresivos, cada uno vinculado a un objetivo específico y construido sobre las garantías ya validadas del anterior, nos permitió entregar valor parcial desde la primera entrega, validar empíricamente cada decisión técnica antes de comprometerla y, sobre todo, conservar la integridad del sistema durante las integraciones sucesivas. La existencia de una batería de pruebas que crece con cada prototipo y que valida no solo los componentes nuevos sino la coherencia con los anteriores fue determinante para mantener la confianza durante refactorizaciones significativas, como la sustitución del banco estático de preguntas por el flujo conversacional del Prototipo III.

En segundo lugar, **la decisión de no depender de APIs comerciales de inferencia se reveló como una restricción productiva más que como una limitación**. Al optar por ejecutar el modelo de lenguaje de manera local sobre Ollama, conseguimos tres beneficios simultáneos: la protección de la privacidad de los datos del candidato, que nunca abandonan la infraestructura propia; la independencia respecto a servicios externos cuyo costo recurrente, disponibilidad o condiciones de uso escapan a nuestro control; y la capacidad de experimentar libremente con distintos modelos de código abierto sin que cada prueba incurra en costos económicos. Esta restricción de diseño nos obligó a invertir tiempo en seleccionar el modelo más apropiado y en ajustar parámetros como la ventana de contexto, pero a cambio nos otorgó un sistema autocontenido que es, en sí mismo, un activo reutilizable más allá del trabajo terminal.

En tercer lugar, **el trabajo con modelos de lenguaje de tamaño moderado, en el rango de siete a ocho mil millones de parámetros, exigió un conjunto de adaptaciones empíricas no triviales**. La migración de Llama 3.1 a Qwen 2.5, el rediseño del cronograma de turnos en bloques explícitos en lugar de intercalados, la implementación de un retry escalonado con estrategias diferenciadas para cada intento y la configuración explícita de la ventana de contexto en dieciséis mil tokens son cuatro decisiones que no podrían haberse anticipado desde la teoría: cada una surgió como respuesta a una observación concreta durante el desarrollo. Esta sección del proyecto nos enseñó que el uso productivo de modelos de lenguaje requiere un proceso iterativo de calibración que combina la lectura cuidadosa de la documentación con la experimentación sistemática y la lectura atenta de los logs.

En cuarto lugar, **el corpus producido por el Prototipo II constituye un activo de valor que excede al simulador**. Las veintinueve mil trescientas setenta y un instancias vectorizadas que residen actualmente en la colección de Qdrant, junto con las cuatro mil setecientas sesenta y cuatro preguntas Q&A y los treinta y cuatro mil cincuenta y ocho documentos técnicos en SQL Server, representan una base de conocimiento estructurada y consultable que podría reutilizarse para otros proyectos del área educativa o de investigación académica. La separación deliberada entre el módulo de scraping y el módulo de consulta vectorial, junto con la decisión de mantener los workers bajo el perfil `pipeline` de Docker Compose, garantiza que esta base pueda crecer y actualizarse independientemente del simulador de entrevistas.

En quinto y último lugar, **el trabajo realizado deja sentadas las bases sobre las cuales se construirán los Prototipos IV y V en la siguiente fase del proyecto**. El motor conversacional del Prototipo III está diseñado de tal manera que el reconocimiento automático de voz y la síntesis de voz podrán integrarse sin alterar la lógica de orquestación, simplemente sustituyendo el canal de entrada y de salida del candidato. Análogamente, el entorno inmersivo del Prototipo V se apoyará en la API ya construida, agregando una capa de presentación con un avatar o una escena tridimensional que represente al entrevistador. La modularidad lograda en estos primeros tres prototipos es, por sí misma, una garantía técnica de que la continuidad del proyecto es viable dentro del cronograma del próximo Trabajo Terminal.

Cerramos este reporte con la certeza de haber alcanzado los tres primeros objetivos específicos planteados en el cronograma inicial, con un sistema funcional, probado y documentado, y con la disposición de continuar el trabajo en la siguiente fase hasta llegar al producto final que dé respuesta integral a la problemática identificada en este reporte.

---

# Anexo — Inventario de figuras generadas

Los siguientes archivos PNG se encuentran en la carpeta `diagramas/` del repositorio y deben insertarse en el documento de Word en los lugares indicados a lo largo de este complemento.

| Archivo | Figura | Insertar en |
|---|---|---|
| `01_clases_prototipo_II.png` | Figura IV.3. Diagrama de Clases — Prototipo II | Nueva sección IV.2.5.0 (antes de IV.2.5.1) |
| `02_actividad_scraping.png` | Figura IV.4. Diagrama de Actividad — Sesión de scraping | IV.2.6.1, complementa la descripción existente |
| `03_secuencia_scraping.png` | Figura IV.5. Diagrama de Secuencia — Worker | IV.2.7.1, complementa la descripción existente |
| `04_clases_prototipo_III.png` | Figura V.2. Diagrama de Clases — Motor IA | Nueva sección V.2.7 |
| `05_actividad_entrevista.png` | Figura V.3. Diagrama de Actividad T1–T12 | Nueva sección V.2.8 |
| `06_secuencia_configure.png` | Figura V.4. Diagrama de Secuencia — Configure | Nueva sección V.2.9 |
| `07_secuencia_send_message.png` | Figura V.5. Diagrama de Secuencia — SendMessage | Nueva sección V.2.10 |

## Cómo insertar las imágenes en Word

1. En Word, posicionar el cursor en el lugar indicado en la tabla anterior.
2. Menú **Insertar > Imágenes > Este dispositivo** y seleccionar el archivo PNG correspondiente.
3. Ajustar el ancho aproximado a **15 cm** para que la imagen ocupe el ancho útil de la página manteniendo la legibilidad de las etiquetas.
4. Inmediatamente después de la imagen, agregar una línea con el formato `Figura X.Y. [Título de la figura].` centrada y en cursiva, siguiendo la convención utilizada en el resto del documento.

Las imágenes están generadas a 220 DPI, lo cual asegura nitidez tanto en pantalla como en impresión sin que el tamaño del archivo final del documento crezca de manera excesiva.
