# Guion de Presentación — Trabajo Terminal I (2026-B020)
## Duración exacta: 20 minutos · 25 diapositivas

> **Prototipo de simulador de entrevistas laborales mediante un sistema web interactivo con inteligencia artificial y Web Scraping para preparación de estudiantes de Ingeniería en Sistemas Computacionales.**

---

## Distribución entre expositores

| Expositor | Bloque | Tiempo | Slides |
|---|---|---|---|
| **Aram García García** | Apertura: contexto, problemática, propuesta | **5:00 min** | 1 – 6 |
| **Antony Horteales Morales** | Metodología + Prototipos I y II | **7:00 min** | 7 – 15 |
| **Roberto Hernández Díaz** | Prototipo III + Pruebas + Conclusiones | **7:00 min** | 16 – 23 |
| **Aram** (cierre) | Despedida + apertura a preguntas | **1:00 min** | 24 – 25 |
| | | **TOTAL: 20:00** | 25 |

**Recomendación de ensayo:** cronometrar cada bloque por separado con tolerancia de ±10 segundos por slide. La práctica completa debe quedar entre 19:45 y 20:15 antes de la exposición real.

---

# BLOQUE 1 — APERTURA (Aram, 5:00 min)

---

## Slide 1 — Portada (0:30) — Aram

**Mostrar en pantalla:**
- Logotipos de IPN y ESCOM
- Título: *"Prototipo de simulador de entrevistas laborales mediante un sistema web interactivo con inteligencia artificial y Web Scraping"*
- Número de equipo: **2026-B020**
- Nombres: García García Aram Jesua · Hernández Díaz Roberto Ángel · Horteales Morales Antony Rafael
- Directores: Ary Shared Rosas Carrillo · Manuel Alejandro Soto Ramos
- Fecha de la presentación

**Aram dice:**
> "Buenos días. Somos el equipo 2026-B020 de Ingeniería en Sistemas Computacionales. Presentamos nuestro Trabajo Terminal: un prototipo de simulador de entrevistas laborales que combina inteligencia artificial y Web Scraping para apoyar la preparación de estudiantes de nuestra carrera. Mi nombre es Aram García y junto con Roberto Hernández y Antony Horteales desarrollaremos esta exposición durante los siguientes 20 minutos."

---

## Slide 2 — Agenda (0:30) — Aram

**Mostrar:** Lista visual con 7 puntos
1. Antecedentes y problemática
2. Estado del arte
3. Propuesta de solución y objetivos
4. Metodología
5. Prototipo I — Entrevista básica
6. Prototipo II — Web Scraping y RAG
7. Prototipo III — Motor de inteligencia artificial

**Aram dice:**
> "Recorreremos siete puntos: primero el contexto y la problemática que motivó el proyecto, después el estado del arte y la propuesta de solución; enseguida la metodología que seguimos, y finalmente los tres prototipos que hemos construido hasta el día de hoy. Cerraremos con los resultados consolidados y el trabajo futuro."

---

## Slide 3 — Antecedentes (1:00) — Aram

**Mostrar:** Tres íconos con texto breve
- 1990s: ATS y filtrado por palabras clave
- 2014: HireVue introduce entrevistas asíncronas en video
- 2017→hoy: Transformer y democratización de los LLMs

**Aram dice:**
> "El reclutamiento técnico ha evolucionado dramáticamente en los últimos treinta años. Pasamos de una revisión manual de currículos a sistemas algorítmicos: a finales de los noventa surgieron los ATS, que automatizaron el filtrado inicial por palabras clave; en 2014, HireVue introdujo las entrevistas asíncronas en video, donde un software analiza expresiones faciales y tono de voz. Y desde la popularización de la arquitectura Transformer en 2017, los modelos de lenguaje a gran escala permiten generar conversaciones contextuales en tiempo real. Este es el escenario al que se enfrentan hoy los recién egresados."

---

## Slide 4 — Problemática (1:30) — Aram

**Mostrar:**
- Cifra grande: **33%**
- Texto: "estudiantes de ISC de ESCOM próximos a egresar carecen de preparación oportuna para entrevistas"
- Tres viñetas:
  - Herramientas existentes con costo alto o no adaptadas al contexto local
  - Ansiedad sobrecarga la memoria de trabajo (McCarthy y Goffin)
  - Filtros algorítmicos exigen estructurar respuestas con asertividad

**Aram dice:**
> "Aplicamos una encuesta diagnóstica a estudiantes de ESCOM y encontramos que el 33% de los alumnos próximos a insertarse en el mercado laboral tecnológico carece de preparación oportuna para entrevistas. Existen herramientas en el mercado, pero suelen operar bajo modelos de suscripción de alto costo, no están tropicalizadas al contexto local y rara vez cumplen con las expectativas de retroalimentación técnica que requiere un ingeniero en formación.
>
> El costo de esta falta de preparación no es solo emocional. Los estudios de McCarthy y Goffin demuestran que la ansiedad en una entrevista actúa como interferencia cognitiva: sobrecarga la memoria de trabajo y provoca bloqueos, disfluencias verbales, muletillas. Es decir, una exposición deficiente enmascara el conocimiento técnico que el candidato sí posee. Y a esto se suma que las empresas hoy filtran candidatos con sistemas automatizados que exigen estructurar el discurso con una claridad y asertividad que la academia tradicionalmente no enseña."

---

## Slide 5 — Estado del arte (1:00) — Aram

**Mostrar:** Tabla comparativa con cinco productos y nuestro prototipo
| Producto | Actualiza contenido | Especializado ISC | Adaptativo |
|---|:---:|:---:|:---:|
| VirtualSpeech | No | No | No |
| Bodyswaps | No | No | No |
| Google Interview Warmup | No | No | No |
| Big Interview | Parcial | No | No |
| Mursion | No | No | No |
| **Nuestro prototipo** | **Sí** | **Sí** | **Sí** |

**Aram dice:**
> "Revisamos las cinco plataformas más reconocidas del mercado: VirtualSpeech, Bodyswaps, Google Interview Warmup, Big Interview y Mursion. Todas ellas tienen valor, pero comparten tres limitaciones críticas para nuestro contexto: ninguna actualiza su banco de preguntas con tendencias actuales de la industria, ninguna está pensada específicamente para Ingeniería en Sistemas Computacionales, y ninguna adapta la dificultad de manera dinámica al perfil del candidato. Nuestro diferenciador apunta exactamente a esos tres huecos."

---

## Slide 6 — Propuesta de solución (0:30) — Aram

**Mostrar:** Diagrama conceptual simple
- Estudiante → Simulador → Retroalimentación
- Tres componentes alrededor: Web Scraping · LLM · Reconocimiento de voz (futuro)

**Aram dice:**
> "Proponemos construir un simulador web que aplique entrevistas adaptativas a perfiles de ISC, alimentado por un módulo de Web Scraping que mantiene actualizada la base de conocimiento, evaluado por un modelo de lenguaje a gran escala que opera de forma local, y que finalmente entrega retroalimentación útil al estudiante. Cedo la palabra a Antony para presentar nuestros objetivos y la metodología."

---

# BLOQUE 2 — METODOLOGÍA + PROTOTIPOS I-II (Antony, 7:00 min)

---

## Slide 7 — Objetivos (1:00) — Antony

**Mostrar:**
- **Objetivo general:** "Implementar un prototipo de simulador de entrevistas laborales que mediante Web Scraping, IA, NLP, reconocimiento de voz e inmersividad permita practicar entrevistas adaptativas en perfiles de ISC."
- **5 objetivos específicos vinculados a 5 prototipos:**
  - Obj. 1 → Prototipo I: entrevista básica + gestión de usuarios
  - Obj. 2 → Prototipo II: Web Scraping de tendencias
  - Obj. 3 → Prototipo III: módulo IA con LLM
  - Obj. 4 → Prototipo IV: reconocimiento de voz
  - Obj. 5 → Prototipo V: entorno inmersivo

**Antony dice:**
> "Gracias, Aram. Nuestro objetivo general es implementar un simulador de entrevistas que combine cinco tecnologías: Web Scraping, inteligencia artificial, procesamiento de lenguaje natural, reconocimiento de voz y un entorno inmersivo. Para hacer ese objetivo manejable lo descompusimos en cinco objetivos específicos, y cada uno se materializa en un prototipo distinto. Hoy presentaremos los tres primeros, que son los que ya están construidos."

---

## Slide 8 — Metodología: prototipado evolutivo (1:00) — Antony

**Mostrar:** Diagrama de cascada incremental
- Prototipo I → Prototipo II → Prototipo III → Prototipo IV → Prototipo V
- Flecha cíclica de "validación y mejora" entre cada iteración

**Antony dice:**
> "La metodología que adoptamos es el prototipado evolutivo. La razón es práctica: un proyecto que combina un sistema web, scraping a treinta fuentes, una base vectorial y un modelo de lenguaje no puede construirse de un solo golpe. El prototipado evolutivo nos permite entregar valor parcial desde el primer mes, validar cada decisión con datos reales y, sobre todo, que cada prototipo se apoye en el anterior sin romper lo ya hecho. El Prototipo I sostiene la autenticación y la persistencia que usan todos los demás; el Prototipo II produce el corpus que alimenta al Prototipo III; y los Prototipos IV y V se apoyarán en el motor conversacional que ya construimos."

---

## Slide 9 — Prototipo I: Visión general (0:30) — Antony

**Mostrar:**
- Título: "Prototipo I — Entrevista básica + gestión de usuarios"
- Stack: ASP.NET Core 8 · React 19 · SQL Server · Docker
- Captura del frontend (Landing o Dashboard)

**Antony dice:**
> "El Prototipo I tuvo dos objetivos: por un lado, construir todo el andamiaje de gestión de usuarios que utilizarán los demás prototipos; y por otro, demostrar un primer flujo funcional de entrevista, aunque fuera con preguntas estáticas de opción múltiple. Lo construimos con ASP.NET Core 8 en el backend, React 19 en el frontend, SQL Server como base de datos y todo orquestado con Docker."

---

## Slide 10 — Prototipo I: Arquitectura (1:00) — Antony

**Mostrar:** Diagrama en capas
```
Browser → Nginx :3000 → API Gateway :5000 → Interview API :5240 → SQL Server :1433
```
- Tres capas claras: Presentación · API Gateway · Backend · Datos
- Anotaciones: JWT · BCrypt · Auditoría · FluentValidation

**Antony dice:**
> "La arquitectura sigue una separación estricta entre frontend y backend, comunicados por una API REST. El backend implementa capas limpias: los Controllers reciben las peticiones HTTP y delegan a Services; los Services concentran la lógica de negocio y consultan a los Repositories; y los Repositories acceden a la base mediante Entity Framework Core. La seguridad se construyó desde el primer día: autenticación JWT con rotación de refresh tokens, contraseñas con BCrypt, bloqueo de cuenta tras cinco intentos fallidos, y un middleware de auditoría que registra toda operación de escritura."

---

## Slide 11 — Prototipo I: Captura y pruebas (1:00) — Antony

**Mostrar:**
- Captura del módulo de gestión de usuarios (lista paginada)
- Captura del test básico en ejecución
- Caja: "62 pruebas unitarias xUnit (AuthService, UserService, Helpers, Validators)"

**Antony dice:**
> "Aquí pueden ver la interfaz administrativa de usuarios y la pantalla del test estático. El Prototipo I incluyó desde el inicio una batería de pruebas unitarias con xUnit, FluentAssertions y Moq, cubriendo todos los servicios críticos: autenticación, gestión de usuarios, ayudantes de seguridad y validadores. Esta cobertura nos dio confianza para hacer cambios significativos al integrar los prototipos posteriores."

---

## Slide 12 — Prototipo II: Visión general (0:30) — Antony

**Mostrar:**
- Título: "Prototipo II — Web Scraping + Pipeline RAG"
- Dos cajas grandes:
  - **Scraping:** 31 fuentes web → SQL Server
  - **RAG:** SQL → Embeddings → Qdrant

**Antony dice:**
> "El Prototipo II se compone de dos piezas que trabajan en serie. Primero, un módulo de Web Scraping que extrae preguntas y documentos técnicos de treinta y un fuentes en internet. Y segundo, un pipeline de Retrieval-Augmented Generation (o RAG) que transforma esos datos crudos en una representación vectorial consultable por similitud semántica."

---

## Slide 13 — Prototipo II: Web Scraping (1:00) — Antony

**Mostrar:** Logos de fuentes representativas
- Dev.to · Medium · LeetCode · InterviewBit · GeeksForGeeks · MDN Web Docs · Stack Overflow · Microsoft Learn · KeepCoding · Platzi · DigitalOcean · y 20 más
- Caja con métricas: **31 fuentes activas · 4,764 preguntas Q&A · 34,058 documentos técnicos · 87% de ejecuciones exitosas**
- Bullet de filtros: idioma, calidad, relevancia IT, deduplicación SHA-256

**Antony dice:**
> "El scraper se ejecuta como un Worker Service en .NET 8, programado con expresión cron. Recorre treinta y un fuentes que van desde blogs técnicos como Dev.to y Medium hasta plataformas de programación como LeetCode, documentación oficial de Microsoft y Mozilla, enciclopedias como W3Schools, y plataformas educativas como Platzi y KeepCoding. Cada pregunta extraída pasa por un pipeline de filtros: calidad de respuesta, idioma (admitimos español e inglés, rechazamos portugués porque algunas fuentes incluyen rúbricas brasileñas que contaminan el corpus), relevancia para tecnologías de la información, y deduplicación mediante hash SHA-256. Al cierre de esta iteración recopilamos cuatro mil setecientas sesenta y cuatro preguntas y treinta y cuatro mil cincuenta y ocho documentos técnicos."

---

## Slide 14 — Prototipo II: Pipeline RAG (1:00) — Antony

**Mostrar:** Diagrama de flujo
```
SQL Server → Limpieza HTML → Chunking → Embeddings (nomic-embed-text) → Qdrant
```
- Caja con datos:
  - Modelo: **nomic-embed-text** (768 dimensiones)
  - Vector DB: **Qdrant** · métrica Cosine
  - Vectores indexados: **29,371**

**Antony dice:**
> "El pipeline RAG transforma los datos crudos en vectores semánticos. Para cada pregunta y cada documento, primero limpiamos el HTML y dividimos los documentos largos en fragmentos manejables; luego generamos un embedding de setecientas sesenta y ocho dimensiones con el modelo nomic-embed-text, que tiene la virtud de ser open source y manejar nativamente español e inglés; y finalmente persistimos esos vectores en Qdrant, una base de datos vectorial optimizada para búsqueda por similitud cosine. ¿Por qué importa esto? Porque permite al motor de IA del Prototipo III recuperar las preguntas más relevantes para un perfil específico, no por coincidencia de palabras, sino por significado."

---

## Slide 15 — Prototipo II: Resultados del corpus (0:30) — Antony

**Mostrar:** Métricas clave en grande
- **29,371** vectores en Qdrant
- **47** tecnologías únicas detectadas
- **~640 MB** en disco
- Cobertura: Junior · Mid · Senior

**Antony dice:**
> "El resultado consolidado del Prototipo II es una colección de veintinueve mil trescientos setenta y un vectores en Qdrant, que cubren cuarenta y siete tecnologías únicas (entre ellas JavaScript, Python, Java, .NET, React, Docker, Kubernetes, AWS, Spring), con cobertura para los tres niveles de seniority. Esta colección es la fuente única de contexto técnico que consume el motor de IA. Cedo la palabra a Roberto."

---

# BLOQUE 3 — PROTOTIPO III + CIERRE (Roberto, 7:00 min)

---

## Slide 16 — Prototipo III: Visión general (0:30) — Roberto

**Mostrar:**
- Título: "Prototipo III — Motor de Inteligencia Artificial"
- Subtítulo: "De preguntas estáticas a conversaciones adaptativas"
- Captura del nuevo flujo de chat

**Roberto dice:**
> "Gracias, Antony. El Prototipo III es el núcleo conversacional del sistema. Su misión es sustituir el flujo estático de quince preguntas de opción múltiple del Prototipo I por una conversación adaptativa con un modelo de lenguaje a gran escala, ejecutado de manera local sobre nuestra propia infraestructura."

---

## Slide 17 — Prototipo III: Arquitectura del Motor IA (1:00) — Roberto

**Mostrar:** Diagrama
```
Frontend → API Gateway → Interview API
                              ├─ Qdrant (búsqueda vectorial)
                              ├─ SQL (preguntas conductuales)
                              └─ Ollama (Qwen 2.5 7B)
```
- Caja: "Servicios: InterviewService · LlmReranker · BehavioralQuestionProvider · OllamaClient · QdrantSearchClient"

**Roberto dice:**
> "El motor de IA se implementa como un conjunto de servicios dentro de la API principal. El orquestador es InterviewService, y consume cuatro clientes especializados. QdrantSearchClient consulta el corpus vectorial. BehavioralQuestionProvider obtiene las preguntas conductuales desde SQL. OllamaClient se comunica con el servidor de inferencia que ejecuta Qwen 2.5 de siete mil millones de parámetros, nuestro modelo de lenguaje por defecto. Y LlmReranker es un componente que reordena los candidatos de Qdrant por relevancia, usando el propio modelo de lenguaje como juez."

---

## Slide 18 — Prototipo III: Flujo conversacional T1-T12 (1:00) — Roberto

**Mostrar:** Diagrama de doce cajas en horizontal o en bloques
- **T1:** Apertura (warm-up)
- **T2–T6:** Bloque conductual (5 preguntas)
- **T7–T11:** Bloque técnico (5 preguntas)
- **T12:** Cierre con marcador `[FIN_ENTREVISTA]`

**Roberto dice:**
> "Cada entrevista sigue una estructura determinista de doce turnos: una apertura conversacional, cinco preguntas conductuales consecutivas, cinco preguntas técnicas sobre temas distintos y un cierre obligatorio. Esta estructura no la dictamos al modelo en una sola frase y esperamos que la siga; aprendimos por la mala que los modelos del rango siete a ocho mil millones de parámetros tratan las preguntas conductuales como una lista de pendientes y, si las intercalamos, las repiten cíclicamente. La solución fue cambiar a bloques explícitos y forzar turno a turno desde el servidor cuál es la pregunta que toca, inyectando la directiva al final del system prompt."

---

## Slide 19 — Prototipo III: Interfaz de usuario (1:00) — Roberto

**Mostrar:** Capturas en mosaico
- Pantalla 1: InterviewSetup (selección de perfil, nivel, tecnologías)
- Pantalla 2: InterviewChat (conversación activa)
- Pantalla 3: InterviewResults (evaluación final con puntuaciones)

**Roberto dice:**
> "Desde el punto de vista del usuario, el flujo es sencillo. En la pantalla de configuración el candidato selecciona el perfil que quiere practicar (por ejemplo, Backend Developer), su nivel objetivo (Junior, Mid o Senior) y las tecnologías de su stack. A continuación entra al chat, que se siente como una conversación natural con un entrevistador humano. Al cierre, el sistema produce una evaluación estructurada con puntuación general de cero a cien, puntuación por competencia, fortalezas, áreas de mejora y una recomendación final: Apto, Con reservas o No apto."

---

## Slide 20 — Prototipo III: Decisiones empíricas (1:00) — Roberto

**Mostrar:** Cuatro tarjetas
- **Llama 3.1 → Qwen 2.5:** elimina eco-leak y doble pregunta por turno
- **Schedule en bloques (no intercalado):** evita repetición cíclica
- **Retry escalonado de 3 intentos:** tolera respuestas vacías
- **`num_ctx` = 16,384:** previene truncado silencioso del prompt

**Roberto dice:**
> "Cuatro decisiones surgieron de observaciones empíricas durante el desarrollo. Primero, migramos de Llama 3.1 a Qwen 2.5 porque eliminó tres problemas: filtración de vocabulario interno del prompt, doble pregunta por turno y respuestas vacías al inyectar instrucciones al final. Segundo, el cronograma en bloques sustituyó al diseño intercalado original. Tercero, implementamos un retry de tres intentos con estrategias diferentes en cada uno, no tres intentos idénticos, porque cada hipótesis sobre la causa del fallo merece su propia prueba. Y cuarto, configuramos explícitamente la ventana de contexto en dieciséis mil tokens, porque el valor por defecto de Ollama era de dos mil cuarenta y ocho y el modelo perdía las reglas del prompt a media entrevista."

---

## Slide 21 — Pruebas consolidadas (1:00) — Roberto

**Mostrar:**
- Cifra grande: **138 pruebas · 100% pasan · 2 segundos de ejecución**
- Mini-tabla:
  - Prototipo I (heredado): 63 pruebas
  - Prototipo III (nuevo): 75 pruebas (incluye concurrencia)

**Roberto dice:**
> "La batería de pruebas creció de manera natural con cada prototipo. Hoy contamos con ciento treinta y ocho pruebas automatizadas que se ejecutan en aproximadamente dos segundos sin requerir servicios externos, gracias al uso intensivo de dobles de prueba. De estas, sesenta y tres son heredadas del Prototipo I (autenticación, gestión de usuarios, validadores), y setenta y cinco son nuevas del Prototipo III, incluidas pruebas de concurrencia que verifican el comportamiento del sistema con veinte usuarios simultáneos. Las pruebas garantizan que cada integración no haya roto lo construido en iteraciones previas."

---

## Slide 22 — Trabajo futuro (0:45) — Roberto

**Mostrar:** Dos cajas con íconos
- **Prototipo IV — Reconocimiento de voz**
  - ASR + VAD + TTS
  - Detección de muletillas, tasa de fluidez, evaluación BARS
- **Prototipo V — Entorno inmersivo**
  - Avatar 3D o escena Web inmersiva
  - Pruebas de usabilidad con ≥5 usuarios, satisfacción ≥75%

**Roberto dice:**
> "Quedan dos prototipos por construir antes de la entrega final. El Prototipo IV incorporará reconocimiento automático de voz, detección de actividad vocal y síntesis de voz, lo cual permitirá evaluar fluidez verbal, tasa de muletillas y comunicación bajo presión mediante escalas BARS. El Prototipo V integrará un entorno inmersivo, ya sea con un avatar tridimensional o una escena web inmersiva, validado con pruebas de usabilidad sobre al menos cinco usuarios con un objetivo de satisfacción mayor o igual al setenta y cinco por ciento."

---

## Slide 23 — Conclusiones (0:45) — Roberto

**Mostrar:** Cuatro puntos
- Construimos un sistema funcional end-to-end en tres prototipos
- Corpus de **29,371 vectores** alimenta entrevistas adaptativas reales
- **100% local**, sin dependencia de APIs comerciales
- Cobertura de pruebas robusta: **138 casos** que validan integración entre prototipos

**Roberto dice:**
> "En resumen: en los primeros tres prototipos construimos un sistema end-to-end funcional. Logramos un corpus de casi treinta mil vectores que alimenta entrevistas adaptativas reales con un modelo de lenguaje de código abierto que se ejecuta cien por ciento sobre nuestra infraestructura, sin dependencia de APIs comerciales, lo cual es importante tanto por la privacidad de los datos del candidato como por la independencia de servicios externos. Y todo esto está respaldado por una batería de pruebas que valida la coherencia entre prototipos. Le cedo la palabra a Aram para el cierre."

---

# BLOQUE 4 — CIERRE (Aram, 1:00 min)

---

## Slide 24 — Cierre y agradecimientos (0:30) — Aram

**Mostrar:**
- "Gracias por su atención"
- Logos: IPN · ESCOM
- Texto: "Agradecemos a nuestros directores Ary Shared Rosas Carrillo y Manuel Alejandro Soto Ramos por su orientación"
- Datos de contacto del equipo

**Aram dice:**
> "Agradecemos al jurado por su atención y muy especialmente a nuestros directores, el Maestro Ary Shared Rosas Carrillo y el Maestro Manuel Alejandro Soto Ramos, por la orientación a lo largo del semestre. Este trabajo continuará con los Prototipos IV y V en el próximo Trabajo Terminal."

---

## Slide 25 — Preguntas (0:30) — Aram

**Mostrar:** Pantalla limpia con el texto **"¿Preguntas?"** en grande, logos del equipo

**Aram dice:**
> "Quedamos atentos a sus preguntas y comentarios."

---

# Notas para los expositores

## Antes de la exposición

- **Ensayar mínimo tres veces** la presentación completa cronometrada. La primera vez seguramente quedará en 22–24 minutos; con cada ensayo se gana entre 1 y 2 minutos de ajuste.
- **Acordar transiciones** entre expositores: la última frase de cada bloque cede explícitamente la palabra al siguiente ("cedo la palabra a Antony", "le toca a Roberto"). Esto da naturalidad y evita silencios.
- **Probar las capturas** en el proyector real (resolución, contraste, legibilidad de tablas).
- Tener el guion impreso o en una segunda pantalla como respaldo, **pero evitar leerlo palabra por palabra** — usar los párrafos como referencia, no como diálogo memorizado.

## Durante la exposición

- **Hablar a la audiencia**, no a la pantalla. Cuando se introduzca un dato (por ejemplo "29,371 vectores"), mirar al jurado.
- **Tono pausado**: el guion está calibrado para 130–140 palabras por minuto, que es el ritmo natural de exposición académica. Más rápido se siente nervioso, más lento se acaba el tiempo.
- **Cifras importantes**: pronunciar lentamente las cifras grandes (29,371 / 34,058 / 138 / 4,764) para que el jurado las absorba.
- **Si alguien excede su tiempo**: el siguiente expositor debe abreviar su primera slide para recuperar el balance.

## Preguntas frecuentes que pueden hacer

Tener preparadas respuestas breves para:
- **¿Por qué Qwen 2.5 y no GPT/Claude?** → Independencia de APIs comerciales, privacidad de los datos del candidato, costo cero por inferencia, posibilidad de ejecutar localmente en infraestructura propia.
- **¿Cómo aseguran que las preguntas sean de calidad si vienen de scraping?** → Pipeline de filtros (calidad de respuesta, idioma, relevancia IT) más clasificación automática con umbral de confianza más deduplicación SHA-256.
- **¿Qué pasa si Ollama o Qdrant fallan durante una entrevista?** → Retry escalonado de tres intentos con estrategias distintas, fallback a evaluación de respaldo, degradación elegante sin romper el flujo del usuario.
- **¿Por qué evaluación al final y no por turno?** → Coherencia conversacional, limitaciones de los modelos 7B en consistencia BARS turn-by-turn, calidad de la evaluación con todo el contexto, latencia acumulada.
- **¿Cómo van a hacer el reconocimiento de voz en el Prototipo IV?** → Stack ASR + VAD + TTS, métricas de fluidez verbal, evaluación de muletillas mediante escalas BARS predefinidas.
- **¿Cuánto cuesta operar el sistema?** → Cero por servicios externos (todo es self-hosted con software open source); el costo es de infraestructura de cómputo (GPU NVIDIA con al menos 8 GB de VRAM).

---

# Checklist final antes de presentar

- [ ] Probar Docker/proyección desde 30 minutos antes
- [ ] Llevar laptop con cargador y un USB de respaldo con las slides
- [ ] Imprimir el guion en formato compacto (2 columnas) por si la presentación digital falla
- [ ] Cronometrar el último ensayo completo y registrar el tiempo de cada bloque
- [ ] Confirmar el orden de los expositores con el jurado al inicio
- [ ] Tener agua a la mano (especialmente para quien hable 7 minutos seguidos)

**Tiempo total objetivo: 20:00 ± 0:15 min.**
