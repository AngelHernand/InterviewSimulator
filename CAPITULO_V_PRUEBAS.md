# V.5 Pruebas del Prototipo III (Motor IA)

El presente apartado describe la batería de pruebas automatizadas diseñada e implementada para validar el funcionamiento del Motor IA y su integración con los módulos heredados de los prototipos anteriores. Dado el modelo de prototipado evolutivo seguido en el proyecto, las pruebas no se limitan a verificar componentes nuevos del Prototipo III, sino que también garantizan que las funcionalidades preexistentes —la gestión de usuarios del Prototipo I y el pipeline de Web Scraping + RAG del Prototipo II— continúen operando correctamente tras la integración del motor de inteligencia artificial.

## V.5.1 Estrategia de pruebas

La estrategia adoptada combina cuatro tipos de pruebas, cada uno orientado a una preocupación distinta del sistema:

| Tipo de prueba | Propósito | Aplicada a |
|---|---|---|
| **Unitaria** | Validar la lógica interna de un servicio aislando sus dependencias mediante objetos simulados (mocks). | `LlmReranker`, `OllamaClient`, `QdrantSearchClient` |
| **De integración (con dependencias mockeadas)** | Validar la coordinación entre múltiples servicios sin recurrir a la infraestructura externa (Ollama, Qdrant, SQL Server). | `InterviewService`, `BehavioralQuestionProvider` |
| **De concurrencia** | Validar la integridad del sistema cuando varios usuarios interactúan simultáneamente con el motor. | `InterviewService`, `LlmReranker` |
| **De regresión** | Verificar que las modificaciones del Prototipo III no rompen la funcionalidad de los prototipos anteriores. | `AuthService`, `UserService`, validadores, ayudantes de seguridad, banco de preguntas legacy |

Esta selección responde a una restricción operativa importante: la ejecución del LLM, la base vectorial Qdrant y la base de datos SQL Server requieren contenedores activos cuya inicialización (carga de modelos, índices HNSW, esquemas) puede tardar varios minutos y depende de hardware con GPU. Por ello, las pruebas se diseñaron como pruebas “de caja blanca” con todas las dependencias externas sustituidas por dobles de prueba, lo que permite ejecutarlas en menos de tres segundos en cualquier entorno de desarrollo y dentro de cualquier pipeline de integración continua.

## V.5.2 Herramientas y marco de trabajo

| Herramienta | Versión | Función |
|---|---|---|
| xUnit | 2.5.3 | Marco de pruebas unitarias para .NET |
| FluentAssertions | 8.8.0 | Sintaxis declarativa de aserciones |
| Moq | 4.20.72 | Biblioteca de objetos simulados (mocks) |
| Microsoft.EntityFrameworkCore.Sqlite | 8.0.0 | Proveedor SQLite en memoria para pruebas con base de datos |
| Microsoft.EntityFrameworkCore.InMemory | 8.0.0 | Proveedor en memoria de EF Core |
| coverlet.collector | 6.0.0 | Recolección de cobertura de código |
| Microsoft.NET.Test.Sdk | 17.8.0 | Ejecutor de pruebas para .NET |

Las pruebas se ejecutan desde la raíz del repositorio mediante el comando `dotnet test InterviewSimulator.sln`, que compila la solución completa y corre todas las clases de prueba del proyecto `Interview_Base.Tests`.

## V.5.3 Pruebas del componente LlmReranker

El re-ranker (`LlmReranker`) recibe del lado de Qdrant un pool ampliado de candidatos (`topK × PoolMultiplier`, por defecto 40) y delega en el modelo de lenguaje la tarea de ordenarlos por relevancia, devolviendo únicamente los `topK` más útiles para el prompt del entrevistador. Es un componente crítico del flujo y debe degradarse elegantemente cuando el LLM falla.

| ID | Escenario | Resultado esperado |
|---|---|---|
| RER-01 | El re-ranker no se configura explícitamente. | `Enabled` debe ser verdadero por defecto. |
| RER-02 | La propiedad `Interview:Reranking:Enabled` se establece en `false`. | `Enabled` retorna falso y la llamada al LLM no se realiza. |
| RER-03 | El re-ranker está deshabilitado y se pasan 20 candidatos pidiendo los primeros 5. | Devuelve los primeros 5 del pool sin invocar al LLM. |
| RER-04 | Hay 5 candidatos y se piden 10 (`candidates.Count ≤ topK`). | Devuelve los 5 sin invocar al LLM. |
| RER-05 | El LLM responde con un arreglo JSON válido (índices 1-based). | El orden de salida respeta los índices proporcionados, devolviendo los primeros `topK`. |
| RER-06 | El LLM responde con texto libre sin formato JSON. | El re-ranker degrada al orden original de Qdrant. |
| RER-07 | El LLM lanza una excepción HTTP. | El re-ranker captura la excepción y devuelve el orden original. |
| RER-08 | El LLM devuelve un arreglo con un índice fuera de rango (p. ej. `[3, 99, 7]`). | Los índices inválidos se descartan y el resultado se completa con los candidatos originales no usados. |
| RER-09 | El LLM devuelve índices duplicados (`[2, 2, 2, 5, 5]`). | Los duplicados se eliminan y el resultado se padea hasta cumplir `topK` distintos. |
| RER-10 | El LLM envuelve el arreglo en texto explicativo: `"Aquí tienes: [4, 2, 9] como solicitaste."`. | El re-ranker extrae el arreglo mediante una expresión regular tolerante. |
| RER-11 | Se verifica el `ChatRequest` enviado al LLM. | La temperatura debe ser exactamente 0.0 (determinismo) y la etapa debe etiquetarse como `"rerank"`. |

## V.5.4 Pruebas del componente BehavioralQuestionProvider

El proveedor de preguntas conductuales implementa una estrategia de muestreo estratificado: privilegia una sola categoría por entrevista para mantener coherencia temática y, sólo cuando ninguna categoría alcanza el número solicitado, completa con preguntas de categorías alternas al mismo nivel.

Estas pruebas utilizan SQLite en modo memoria para ejercitar el código de Entity Framework Core, ya que el proveedor `InMemory` de EF Core no traduce la función `EF.Functions.Random()` que utiliza el componente.

| ID | Escenario | Resultado esperado |
|---|---|---|
| BEH-01 | Base de datos vacía. | Lista vacía sin errores. |
| BEH-02 | 10 preguntas activas en la categoría “Liderazgo”, se piden 5 de nivel Mid. | Las 5 preguntas devueltas pertenecen a “Liderazgo” (estrategia 1-categoría). |
| BEH-03 | Mezcla de preguntas Junior y Senior. Se piden 5 Junior. | Sólo se devuelven preguntas con `Difficulty = "Junior"`. |
| BEH-04 | 4 preguntas marcadas: 2 inactivas, 2 activas. Se piden 5. | Sólo se devuelven las 2 activas (no inventa registros). |
| BEH-05 | Ninguna categoría tiene 5 preguntas Senior (3-2-2 distribuidas en 3 categorías). | Se escoge la más rica (3 preguntas) y se completa con 2 de las categorías alternas al mismo nivel. |
| BEH-06 | Sólo hay 2 preguntas Mid en total y se piden 10. | Devuelve 2 sin fabricar registros adicionales. |
| BEH-07 | Mezcla de categorías activas e inactivas. | `GetAvailableCategoriesAsync` devuelve únicamente las categorías con preguntas activas, ordenadas alfabéticamente y sin duplicados. |
| BEH-08 | Dos categorías ricas con 6 preguntas cada una a nivel Mid. | Las 5 preguntas devueltas provienen de una sola categoría —no se mezclan—. |

## V.5.5 Pruebas del cliente de Ollama

El cliente `OllamaClient` encapsula la comunicación HTTP con el servidor de Ollama. Las pruebas utilizan un `HttpMessageHandler` simulado para capturar e inspeccionar las solicitudes HTTP que el cliente emite, sin requerir un servidor real.

| ID | Escenario | Resultado esperado |
|---|---|---|
| OLL-01 | Ollama responde con un JSON válido conteniendo el mensaje generado. | El cliente devuelve el contenido del mensaje. |
| OLL-02 | Se invoca `ChatAsync` con una respuesta válida y conteos de tokens. | El resultado expone `Content`, `PromptTokens`, `CompletionTokens`, `LatencyMs` y `Model`. |
| OLL-03 | Ollama responde con HTTP 500. | `ChatResult.IsSuccess` es falso, `Error` contiene el mensaje y `Content` queda vacío. |
| OLL-04 | Ollama responde 200 OK pero con un contenido vacío en el cuerpo. | `IsSuccess` es falso, sin excepción. |
| OLL-05 | La configuración define un modelo personalizado y la solicitud no especifica modelo. | El cuerpo HTTP enviado a Ollama contiene exactamente el modelo configurado. Verifica la corrección de un defecto histórico en el que el valor por defecto literal impedía la sobreescritura por variable de entorno. |
| OLL-06 | Se solicita explícitamente `Temperature = 0.0f`. | El cuerpo HTTP envía `"temperature":0` y no es sobrescrito por la temperatura por defecto. Verifica la corrección de otro defecto histórico relacionado con el tratamiento del valor cero como “no especificado”. |
| OLL-07 | El endpoint `/api/tags` responde 200 OK. | `IsAvailableAsync` retorna verdadero. |
| OLL-08 | El endpoint `/api/tags` responde 503. | `IsAvailableAsync` retorna falso. |
| OLL-09 | Se simula un error de red (excepción HTTP). | `ChatAsync` retorna `ChatResult` con error capturado en lugar de propagar la excepción. |

## V.5.6 Pruebas del QdrantSearchClient

El cliente vectorial construye solicitudes de tipo *scroll* contra la API REST de Qdrant, aplicando filtros `must` (AND) sobre categoría y dificultad, y filtros `should` (OR) cuando se selecciona más de una tecnología.

| ID | Escenario | Resultado esperado |
|---|---|---|
| QDR-01 | Respuesta exitosa con 20 puntos. | El cliente deserializa los puntos a `QdrantSearchResult` correctamente. |
| QDR-02 | Respuesta con cero puntos. | Devuelve lista vacía sin excepción. |
| QDR-03 | Qdrant responde con HTTP 404 (colección inexistente). | El cliente propaga `HttpRequestException` al llamador (el `InterviewService` la captura y degrada graciosamente). |
| QDR-04 | Se especifica categoría y dificultad. | El cuerpo HTTP contiene un filtro `must` con ambas condiciones. |
| QDR-05 | Se especifican tres tecnologías (Java, Spring, PostgreSQL). | El cuerpo HTTP contiene un filtro `should` con las tres condiciones (OR lógico). |
| QDR-06 | Se especifica una sola tecnología en la lista. | La condición se coloca en `must`, no en `should`. |
| QDR-07 | Se especifica la propiedad legacy `Technology` en singular. | La condición se coloca en `must`. |
| QDR-08 | Se solicitan 10 resultados. | El cliente solicita a Qdrant un *over-fetch* de 40 (10 × 4) para poder aleatorizar la selección. |
| QDR-09 | Se solicitan 50 resultados. | El *over-fetch* se acota al máximo de 100 (no escala linealmente). |
| QDR-10 | Lista de tecnologías con duplicados y espacios en blanco: `["Java", "java", "  ", "JAVA", "Spring"]`. | La normalización deja únicamente dos condiciones distintas (Java y Spring). |
| QDR-11 | Se verifica el endpoint invocado. | La URL absoluta es `/collections/interview_questions/points/scroll` con método POST. |
| QDR-12 | El endpoint `/collections` responde 200 OK. | `IsAvailableAsync` retorna verdadero. |
| QDR-13 | El endpoint `/collections` responde 503. | `IsAvailableAsync` retorna falso. |

## V.5.7 Pruebas de integración del InterviewService

El servicio `InterviewService` es el orquestador principal del Motor IA. Coordina la búsqueda en Qdrant, el re-ranking, el muestreo de preguntas conductuales, la construcción del prompt y la comunicación con el LLM. Estas pruebas verifican el ciclo completo de una entrevista, desde su configuración hasta la evaluación final.

### V.5.7.1 ConfigureInterviewAsync

| ID | Escenario | Resultado esperado |
|---|---|---|
| CFG-01 | Nivel inválido (`"Pro"`). | Falla con mensaje indicando los valores válidos (`Junior`/`Mid`/`Senior`). |
| CFG-02 | Tipo de entrevista inválido. | Falla con mensaje indicando los valores válidos. |
| CFG-03 | El catálogo de perfiles rechaza la selección. | Falla con el mensaje devuelto por el servicio de perfiles. |
| CFG-04 | Flujo feliz: perfil válido, dos tecnologías, Qdrant devuelve 40 candidatos. | Se crea la sesión `EnCurso`, se invocan dos búsquedas en Qdrant (preguntas técnicas y documentos de referencia), se aplica el re-ranker, se obtienen las preguntas conductuales y el prompt contiene el bloque “PREGUNTAS CRUZADAS” por haberse seleccionado dos tecnologías. |
| CFG-05 | El LLM devuelve un opener vacío. | La sesión no se persiste y se devuelve un mensaje indicando indisponibilidad del servicio de IA. |
| CFG-06 | Qdrant lanza excepción HTTP. | La entrevista se configura sin contexto técnico (resiliencia documentada: el sistema continúa con las preguntas conductuales y el opener). |

### V.5.7.2 SendMessageAsync (schedule de turnos)

El método `SendMessageAsync` aplica un cronograma determinista de instrucciones forzadas para garantizar que el LLM cubra exactamente cinco preguntas conductuales, cinco técnicas y un cierre. Las pruebas verifican que cada turno reciba la instrucción correcta y que los mecanismos de validación, resiliencia y detección de cierre operen como se documenta en V.3.5 y V.3.7.

| ID | Escenario | Resultado esperado |
|---|---|---|
| SND-01 | Identificador de sesión inexistente. | Falla con mensaje “no encontrada”. |
| SND-02 | La sesión pertenece a otro usuario. | Falla por falta de acceso. |
| SND-03 | La sesión está en estado “Finalizada”. | Falla indicando que no está en curso. |
| SND-04 | Mensaje vacío o sólo con espacios. | Falla por validación de entrada. |
| SND-05 | Próximo turno del entrevistador = 2 (historial con un solo turno). | La instrucción inyectada al final del prompt menciona el primer tema conductual programado y prohíbe técnica en ese turno. |
| SND-06 | Próximo turno del entrevistador = 7. | La instrucción inyectada indica un tema técnico no repetido y prohíbe conductual. |
| SND-07 | Próximo turno del entrevistador = 12. | La instrucción inyectada exige cierre con el token `[FIN_ENTREVISTA]`. |
| SND-08 a SND-12 | El LLM produce variantes del marcador de cierre: `**FIN_ENTREVISTA**`, `(Fin Entrevista)`, `[Fin_Entrevista]`, `"FIN_ENTREVISTA"`, `fin entrevista`. | El regex tolerante detecta el cierre en las cinco variantes, marca la entrevista como finalizada y elimina el token del texto visible al candidato. |
| SND-13 | El LLM cierra con despedida natural sin marcador (≥2 frases típicas de despedida y sin pregunta abierta). | El detector `LooksLikeFarewell` activa el auto-cierre del lado del servidor. |
| SND-14 | El LLM emite frases de despedida pero termina con pregunta abierta. | No se activa el auto-cierre: se evita el falso positivo. |
| SND-15 | Los tres intentos del retry escalonado fallan (respuesta vacía). | El servicio elimina el mensaje del candidato (`DeleteMessageByOrdenAsync`) para permitir reenvío limpio sin duplicación y devuelve mensaje de error específico. |
| SND-16 | El primer intento falla pero el segundo (sin instrucción forzada) tiene éxito. | El flujo continúa normalmente sin eliminar el mensaje del candidato; el LLM se invoca exactamente dos veces. |
| SND-17 | El historial ya contiene 50 mensajes (límite configurado). | Falla con mensaje pidiendo finalizar la entrevista. |

### V.5.7.3 EndInterviewAsync (evaluación)

| ID | Escenario | Resultado esperado |
|---|---|---|
| END-01 | Identificador de sesión inexistente. | Falla con mensaje correspondiente. |
| END-02 | La sesión no tiene respuestas del candidato. | Falla por imposibilidad de evaluar una entrevista vacía. |
| END-03 | La sesión ya fue evaluada (estado “Finalizada” con JSON existente). | Devuelve la evaluación previa sin invocar al LLM (idempotencia). |
| END-04 | Flujo feliz: el LLM devuelve un JSON de evaluación válido. | Se parsea correctamente, la sesión pasa a “Finalizada”, se actualiza `FechaFin` y se serializa el JSON en el campo `EvaluacionJson`. |
| END-05 | Los tres intentos del LLM devuelven JSON inválido. | Se aplica la evaluación de respaldo (`PuntuacionGeneral=0`, recomendación “Con reservas”). |
| END-06 | El LLM envuelve el JSON dentro de un bloque de Markdown (```` ```json ... ``` ````). | El método `TryParseEvaluation` extrae el JSON entre llaves y deserializa correctamente. |
| END-07 | El LLM lanza una excepción HTTP en los tres intentos. | Falla con mensaje de error de comunicación con el servicio de IA. |

## V.5.8 Pruebas de concurrencia

Las pruebas de concurrencia validan que el orquestador y sus componentes mantienen su contrato incluso cuando varios usuarios interactúan con el sistema simultáneamente. Las dependencias externas se simulan; las garantías transaccionales de la base de datos exceden el alcance de las pruebas unitarias y se cubren mediante revisiones manuales y pruebas en el entorno de despliegue.

| ID | Escenario | Resultado esperado |
|---|---|---|
| CON-01 | 20 invocaciones simultáneas de `ConfigureInterviewAsync` (usuarios distintos). | Las 20 sesiones se crean exitosamente, sus identificadores son todos distintos y la asociación a su usuario se preserva sin mezclas por *race condition*. |
| CON-02 | 30 invocaciones simultáneas de `SendMessageAsync` sobre 30 sesiones distintas. | Todos los envíos completan satisfactoriamente; se persisten exactamente 60 mensajes (un par candidato/entrevistador por sesión). |
| CON-03 | 50 invocaciones simultáneas de `LlmReranker.RerankAsync` con el mismo input y un mock determinista. | Las 50 invocaciones devuelven exactamente el mismo orden, lo que confirma la ausencia de estado compartido mutable dentro del re-ranker. |
| CON-04 | Dos invocaciones simultáneas de `SendMessageAsync` sobre la **misma** sesión (simulando un doble clic del usuario). | Ambas llamadas completan sin excepciones; se persisten exactamente cuatro mensajes (dos pares candidato/entrevistador), lo que verifica que el orquestador no se interfiere consigo mismo. |

## V.5.9 Pruebas de regresión sobre prototipos anteriores

La integración del Prototipo III introdujo modificaciones internas en los servicios de los prototipos precedentes (registro de dependencias, paso a inyección por interfaz, eliminación del banco estático de preguntas del flujo principal). Para garantizar que estas modificaciones no rompieran la funcionalidad previa, se ejecutan las pruebas heredadas de los Prototipos I y II.

### V.5.9.1 Prototipo I — Gestión de usuarios y entrevista básica

| Suite | Tipo | Cantidad de pruebas |
|---|---|---|
| `AuthServiceTests` | Unitaria | 13 |
| `UserServiceTests` | Unitaria | 15 |
| `JwtHelperTests` | Unitaria | 9 |
| `PasswordHelperTests` | Unitaria | 8 |
| `RegisterRequestValidatorTests` | Unitaria | 8 |
| `LoginRequestValidatorTests` | Unitaria | 4 |
| `ChangePasswordValidatorTests` | Unitaria | 4 |
| `UserCreateValidatorTests` | Unitaria | 2 |

Estas pruebas verifican el registro y autenticación de usuarios, la rotación de tokens JWT y *refresh tokens*, el bloqueo de cuentas por intentos fallidos, el cifrado BCrypt de contraseñas y las validaciones FluentValidation sobre los DTO de entrada. Su persistencia en la batería del Prototipo III confirma que las funcionalidades del primer prototipo permanecen estables.

### V.5.9.2 Prototipo II — Web Scraping y RAG

El módulo de Web Scraping y el pipeline RAG mantienen su propia batería de pruebas dentro del proyecto `Scraping_module/tests/` (`InterviewSimulator.Scraping.Tests.Unit` y `InterviewSimulator.RAG.Tests.Unit`), ejecutable desde la raíz mediante `dotnet test InterviewSimulator.sln`. Estas pruebas cubren la deduplicación por SHA-256, el filtro de idioma (rechazo de portugués), la clasificación por categoría y dificultad, la limpieza HTML y la segmentación de texto en *chunks*. Estas pruebas no se modificaron durante el Prototipo III, pues los workers de scraping y RAG operan sobre el perfil `pipeline` de Docker Compose y no se ejecutan en tiempo de entrevista.

## V.5.10 Resumen de cobertura

| Suite (Prototipo) | Componente principal | Cantidad de pruebas |
|---|---|---|
| `AuthServiceTests` (I) | Autenticación y registro | 13 |
| `UserServiceTests` (I) | CRUD de usuarios | 15 |
| `JwtHelperTests` (I) | Generación/validación de JWT | 9 |
| `PasswordHelperTests` (I) | Cifrado BCrypt | 8 |
| `RegisterRequestValidatorTests` (I) | Validación del DTO de registro | 8 |
| `LoginRequestValidatorTests` (I) | Validación del DTO de inicio de sesión | 4 |
| `ChangePasswordValidatorTests` (I) | Validación del cambio de contraseña | 4 |
| `UserCreateValidatorTests` (I) | Validación del alta administrativa de usuarios | 2 |
| `LlmRerankerTests` (III) | Re-ranking semántico | 11 |
| `BehavioralQuestionProviderTests` (III) | Muestreo estratificado de preguntas conductuales | 8 |
| `OllamaClientTests` (III) | Cliente HTTP de Ollama | 9 |
| `QdrantSearchClientTests` (III) | Cliente HTTP de Qdrant | 13 |
| `InterviewServiceTests` (III) | Orquestador del Motor IA | 30 |
| `InterviewConcurrencyTests` (III) | Concurrencia | 4 |
| **Total** | | **138** |

## V.5.11 Ejecución de la batería completa

La batería completa se ejecuta desde la raíz del repositorio:

```
dotnet test InterviewSimulator.sln
```

En un entorno de desarrollo estándar (sin GPU ni servicios externos activos) la ejecución completa toma aproximadamente dos segundos y produce el siguiente reporte:

```
Passed!  -  Failed: 0,  Passed: 138,  Skipped: 0,  Total: 138,  Duration: 2 s
```

El uso de objetos simulados para todas las dependencias externas (cliente LLM, Qdrant, SQL Server, RabbitMQ) y de SQLite en memoria para la única prueba que requiere persistencia, hace que la batería sea autocontenida y reproducible en cualquier máquina con el SDK de .NET 8 instalado, sin necesidad de levantar el `docker-compose` del proyecto. Esto facilita su incorporación a un *pipeline* de integración continua y permite que cualquier integrante del equipo valide la coherencia del Motor IA antes de cada *commit*.
