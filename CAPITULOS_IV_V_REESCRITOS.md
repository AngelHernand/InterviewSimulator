# Reescritura de los Capítulos IV y V

Este archivo contiene la reescritura de los capítulos IV y V del reporte con el mismo estilo de redacción que se mantuvo en los capítulos previos (en particular el Capítulo III), pensado para sustituir el contenido actual del documento de Word. La estructura general y los identificadores de sección se conservan para no romper la numeración del índice, y los datos numéricos del corpus, de la base vectorial y de la batería de pruebas se mantienen tal cual fueron recopilados durante el desarrollo del prototipo.

---

## Capítulo IV: Prototipo II Web Scrapping

En este capítulo se describe con detalle el análisis, diseño, implementación y resultado del segundo prototipo planteado en el cronograma, que consiste en la elaboración de un módulo automatizado de extracción de datos desde la web (Web Scrapping) que se acompaña, en una segunda fase, de un sistema de procesamiento orientado a la generación aumentada por recuperación (Retrieval-Augmented Generation o RAG, por sus siglas en inglés). El propósito de este segundo prototipo consiste en producir y mantener actualizado un corpus de conocimiento técnico que sirva como base para que el modelo de lenguaje a gran escala del Prototipo III pueda formular preguntas pertinentes y evaluar las respuestas del usuario con sustento en información proveniente de fuentes reales del sector tecnológico.

A diferencia del Prototipo I, en el que la interacción se daba directamente con el usuario final mediante una interfaz web, este segundo prototipo opera como un servicio en segundo plano que se ejecuta sin intervención humana y cuyo único consumidor inmediato es el propio sistema. Su contribución al producto final no es visible para el usuario, pero resulta indispensable, ya que sin un corpus suficientemente amplio y diverso, el modelo de inteligencia artificial del Prototipo III no podría adaptar las entrevistas a los distintos perfiles ni a las distintas tecnologías que se han configurado.

### IV.1 Análisis

En esta sección se desglosan a fondo las necesidades específicas que debe cubrir el módulo de Web Scrapping y el pipeline RAG, identificando los requisitos del sistema y del usuario, las reglas de negocio que delimitan el comportamiento del módulo y los casos de uso que permiten visualizar las interacciones que el sistema mantendrá con sus actores. Cabe aclarar que, dado que este módulo no tiene una interfaz gráfica para el usuario final, los actores relevantes son el propio sistema (en sus distintas componentes) y, en el último escalón, el módulo de entrevistas que consumirá los datos producidos.

#### IV.1.1 Requerimientos del Usuario

Debido a que los requerimientos de usuario buscan describir, en un lenguaje no técnico, qué es lo que el sistema debe hacer para satisfacer las necesidades del producto, en esta sección se enlistan los requisitos funcionales y no funcionales del módulo de scraping y del pipeline RAG, abordándose primero las funcionalidades y posteriormente las propiedades operativas que dan sustento a dichas funcionalidades.

##### IV.1.1.1 Requerimientos funcionales

**ID: WS-1**
**Requerimiento específico:** Extracción automatizada de preguntas de entrevista (Q&A)
**Actores con interacción en este requerimiento:** Sistema (módulo de scraping).
**Datos involucrados:** Texto de la pregunta, texto normalizado para deduplicación, respuesta asociada, URL de la fuente, idioma original, contenido crudo y metadatos del proceso.
**Descripción:** El módulo debe ser capaz de extraer preguntas de entrevista técnica de manera automática a partir de un conjunto de treinta y un fuentes web previamente catalogadas, entre las cuales se contemplan plataformas de blogs como Dev.to y Medium, plataformas de empleo como Glassdoor e Indeed, plataformas de programación como LeetCode e InterviewBit, sitios de documentación oficial como Microsoft Learn y MDN Web Docs, enciclopedias técnicas como W3Schools y GeeksForGeeks, plataformas educativas como Platzi, Simplilearn y KeepCoding, así como foros especializados como Stack Overflow.
**Restricciones:**
- Cada pregunta extraída debe almacenarse junto con su texto normalizado para deduplicación posterior.
- Las preguntas que no cuenten con respuesta asociada deben descartarse durante la fase de filtrado de calidad.
- El módulo no debe interrumpir la ejecución de los demás scrapers si uno de ellos falla.
**Objetivo:** Al finalizar la ejecución, el corpus de preguntas Q&A almacenadas en la base de datos debe haberse actualizado con las nuevas extracciones realizadas durante la sesión.

**ID: WS-2**
**Requerimiento específico:** Extracción de documentos de conocimiento técnico para el corpus RAG
**Actores con interacción en este requerimiento:** Sistema (módulo de scraping).
**Datos involucrados:** Título del documento, contenido completo con bloques de código, URL, sitio de origen, idioma, conteo de palabras, índice de fragmento y referencia al documento padre cuando aplique.
**Descripción:** Además de las preguntas Q&A, el módulo debe extraer documentos y fragmentos de conocimiento técnico desde las mismas fuentes web, con el propósito de construir un corpus de referencia que alimente al sistema de generación aumentada por recuperación. Estos documentos no se utilizan como preguntas, sino como material de contexto que permite al modelo de lenguaje del Prototipo III enriquecer sus preguntas y validar la profundidad de las respuestas del candidato.
**Restricciones:**
- El contenido extraído debe preservar la estructura semántica del documento original, incluyendo encabezados, listas y bloques de código.
- Los documentos cuyo contenido no resulte relevante para el ámbito de tecnologías de la información deben descartarse.
**Objetivo:** Al finalizar, los documentos técnicos almacenados en la base de datos deben constituir un corpus utilizable por el pipeline RAG.

**ID: WS-3**
**Requerimiento específico:** Clasificación automática de preguntas
**Actores con interacción en este requerimiento:** Sistema (clasificador de preguntas).
**Datos involucrados:** Categoría, subcategoría, nivel de dificultad, lista de palabras clave (tags) y tecnología principal.
**Descripción:** Cada pregunta extraída debe clasificarse automáticamente para que el módulo de entrevistas del Prototipo III pueda recuperar preguntas relevantes según el perfil y nivel del candidato. La categoría puede ser Technical, Behavioral, Situational, General o Unknown; las subcategorías aplican únicamente a las preguntas técnicas y contemplan Algoritmos y Estructuras de Datos, Bases de Datos, Redes y Sistemas, Desarrollo Web, Desarrollo Backend, DevOps y Cloud, Sistemas Operativos, Ingeniería de Software y Programación General. El nivel de dificultad se asigna entre Junior, Mid, Senior o Unknown, y se detectan hasta diez palabras clave por pregunta, junto con la tecnología principal cuando es posible identificarla.
**Restricciones:**
- La clasificación se debe realizar mediante un sistema basado en palabras clave, patrones de expresiones regulares y un puntaje de confianza en el rango de 0.0 a 1.0.
- Se requiere un puntaje mínimo de dos puntos para considerar válida la clasificación.
**Objetivo:** Al finalizar, cada pregunta debe contar con sus atributos de clasificación correctamente asignados o, en su defecto, con la categoría Unknown si no se alcanzó el umbral de confianza.

**ID: WS-4**
**Requerimiento específico:** Clasificación automática de documentos para el corpus RAG
**Actores con interacción en este requerimiento:** Sistema (clasificador de contenido).
**Datos involucrados:** Categoría de contenido, tipo de contenido, dificultad, tags, tecnología detectada y puntaje de confianza.
**Descripción:** De forma análoga a la clasificación de preguntas, los documentos del corpus deben clasificarse por categoría de contenido (más de ciento treinta categorías agrupadas en lenguajes de programación, frameworks, bases de datos, herramientas de DevOps, conceptos de programación, arquitectura, estructuras de datos, algoritmos, fundamentos de ciencias de la computación y áreas especializadas), por tipo de contenido (Documentation, Tutorial, Article, Reference, Guide, Cheatsheet, Pattern, Comparison, InterviewQA o GitHubRepo) y por dificultad. Esta clasificación granular permite al pipeline RAG indexar el contenido con metadatos enriquecidos que el módulo de entrevistas posteriormente utiliza para filtrar los fragmentos relevantes.
**Restricciones:**
- La clasificación debe aplicarse tanto al título como al cuerpo del documento.
- Se debe calcular un puntaje de confianza para cada documento.
**Objetivo:** Al finalizar, cada documento debe contar con sus atributos de clasificación y un puntaje de confianza asociado.

**ID: WS-5**
**Requerimiento específico:** Deduplicación de contenido
**Actores con interacción en este requerimiento:** Sistema (servicio de deduplicación).
**Datos involucrados:** Hash SHA-256 del texto normalizado, identificador del registro original y bandera de duplicado.
**Descripción:** Con el fin de garantizar la unicidad del contenido almacenado, el módulo debe implementar un mecanismo de deduplicación basado en coincidencia exacta. El sistema debe calcular un hash SHA-256 sobre el texto normalizado (convertido a minúsculas, sin artículos en español ni en inglés, y sin signos de puntuación) tanto para las preguntas como para los documentos, y debe persistirlo bajo el atributo HashFingerprint con un índice único en la base de datos. Cuando se detecte un duplicado, el registro debe marcarse con la bandera IsDuplicate y debe establecerse una referencia al registro original mediante DuplicateOfId.
**Restricciones:**
- La normalización del texto debe ser determinista para garantizar que el mismo contenido produzca siempre el mismo hash.
- Los documentos deben adicionalmente eliminar los bloques de código y truncarse a quinientos caracteres antes de calcular el hash, debido a que los bloques de código son frecuentemente idénticos entre fuentes distintas sin que ello represente duplicación real del documento.
**Objetivo:** Al finalizar el procesamiento de un lote, no debe existir contenido duplicado en la base de datos.

**ID: WS-6**
**Requerimiento específico:** Filtrado de relevancia para el ámbito de tecnologías de la información
**Actores con interacción en este requerimiento:** Sistema (filtros de relevancia).
**Datos involucrados:** Texto de la pregunta o del documento, listas blancas de keywords IT y listas negras de temas no relacionados.
**Descripción:** El módulo debe filtrar de forma automática todo aquel contenido que no resulte pertinente para el ámbito de tecnologías de la información y desarrollo de software. Para las preguntas Q&A, el filtrado se basa en la detección de palabras clave del ámbito tecnológico y en una lista negra de temas ajenos como cocina, deportes o moda. Para los documentos del corpus RAG, se emplea una función de validación (IsITRelevantContent) que verifica la presencia de términos técnicos en el título y en el cuerpo del documento.
**Restricciones:**
- El filtro debe operar antes de la clasificación, con el fin de evitar gastar recursos clasificando contenido irrelevante.
**Objetivo:** Al finalizar el filtrado, todo el contenido almacenado debe ser pertinente para los perfiles de Ingeniería en Sistemas Computacionales y áreas afines.

**ID: WS-7**
**Requerimiento específico:** Filtrado por idioma
**Actores con interacción en este requerimiento:** Sistema (detector de idioma).
**Datos involucrados:** Texto a analizar y código de idioma detectado.
**Descripción:** Las preguntas Q&A únicamente se almacenan cuando su idioma detectado es español o inglés. El módulo debe detectar el idioma mediante el análisis de palabras frecuentes, acentos y patrones lingüísticos exclusivos de cada idioma. Las preguntas en portugués deben rechazarse de manera explícita, dado que durante el desarrollo se identificó que algunas fuentes incluyen rúbricas de evaluación brasileñas que contaminarían el corpus si se persistieran.
**Restricciones:**
- El detector debe ejecutarse antes de la clasificación.
- La decisión sobre el idioma debe ser estricta: contenido en idiomas distintos a español o inglés debe descartarse sin excepciones.
**Objetivo:** Al finalizar el procesamiento, todas las preguntas almacenadas deben estar en español o en inglés.

**ID: WS-8**
**Requerimiento específico:** Filtrado por calidad de respuesta
**Actores con interacción en este requerimiento:** Sistema.
**Datos involucrados:** Texto de la respuesta y longitud en caracteres.
**Descripción:** El módulo debe persistir únicamente aquellas preguntas que cuenten con una respuesta asociada no vacía y con un mínimo de veinte caracteres después de la limpieza HTML. Las respuestas se truncan a un máximo de cuatro mil caracteres para mantener acotado el tamaño del campo y, asimismo, deben rechazarse las respuestas que contengan rúbricas de evaluación, identificables por la presencia de palabras como "Nível", "Resposta", "Indicadores" o "Dedução".
**Restricciones:**
- El umbral mínimo de veinte caracteres se aplica después de remover etiquetas HTML.
**Objetivo:** Al finalizar, las respuestas almacenadas deben tener una calidad mínima utilizable por el módulo de entrevistas.

**ID: WS-9**
**Requerimiento específico:** División de documentos largos en fragmentos
**Actores con interacción en este requerimiento:** Sistema (chunker de documentos).
**Datos involucrados:** Texto del documento, número de palabras y referencia al documento padre.
**Descripción:** Aquellos documentos cuya extensión supere un umbral determinado deben dividirse en fragmentos (chunks) de entre quinientas y mil quinientas palabras. La estrategia de división debe priorizar los encabezados de nivel H2 y H3 como puntos naturales de corte; cuando no existan encabezados suficientes, la división debe realizarse por párrafos. Cada fragmento debe conservar una referencia al documento padre mediante ParentDocumentId y su índice de posición mediante ChunkIndex.
**Restricciones:**
- Los fragmentos no deben romper bloques de código ni listas a la mitad.
**Objetivo:** Al finalizar, los documentos largos deben estar divididos en fragmentos manejables que el modelo de embeddings pueda procesar dentro de su ventana de contexto.

**ID: WS-10**
**Requerimiento específico:** Conversión de HTML a Markdown
**Actores con interacción en este requerimiento:** Sistema (procesador de contenido).
**Datos involucrados:** HTML crudo extraído y Markdown limpio.
**Descripción:** El módulo debe convertir el contenido HTML extraído a formato Markdown limpio, preservando la estructura semántica del contenido original. Esta conversión abarca bloques de código, encabezados jerárquicos, listas, formato de negritas e itálicas, y código en línea.
**Restricciones:**
- La conversión no debe alterar el contenido textual ni la posición relativa de los elementos.
**Objetivo:** Al finalizar, el contenido almacenado debe estar en Markdown legible y procesable.

**ID: WS-11**
**Requerimiento específico:** Ejecución programada mediante expresiones cron
**Actores con interacción en este requerimiento:** Sistema (scheduler).
**Datos involucrados:** Expresión cron configurable y hora actual del sistema.
**Descripción:** El módulo debe ejecutar los scrapers de forma automática conforme a una expresión cron configurable mediante el archivo appsettings.json. El valor por defecto corresponde a una ejecución diaria a las 3:00 AM UTC, expresada como "0 3 * * *". Adicionalmente, el sistema debe realizar una ejecución inmediata al iniciar el servicio para no esperar al siguiente disparo del cron en el primer arranque.
**Objetivo:** Al finalizar, el corpus debe mantenerse actualizado de manera periódica sin requerir intervención humana.

**ID: WS-12**
**Requerimiento específico:** Control de frecuencia por fuente
**Actores con interacción en este requerimiento:** Sistema (orquestador).
**Datos involucrados:** FrequencyHours por fuente y fecha de la última ejecución.
**Descripción:** Cada fuente de datos cuenta con una frecuencia de scraping configurable expresada en horas. El orquestador debe verificar si una fuente requiere ser procesada comparando la suma de LastScrapedAt más FrequencyHours contra la hora actual. Las frecuencias configuradas varían según la naturaleza de la fuente, desde doce horas en el caso de Dev.to hasta trescientas treinta y seis horas (dos semanas) en el caso de RefactoringGuru.
**Restricciones:**
- Una fuente que nunca ha sido procesada debe ejecutarse de manera inmediata.
**Objetivo:** Al finalizar, ninguna fuente debe consultarse con mayor frecuencia de la configurada, evitando así sobrecargar a los servidores externos.

**ID: WS-13**
**Requerimiento específico:** Gestión del catálogo de fuentes
**Actores con interacción en este requerimiento:** Sistema y administrador (mediante modificación del archivo de configuración).
**Datos involucrados:** Nombre, URL base, tipo de fuente, estado activo/inactivo, frecuencia de scraping y fecha de última ejecución.
**Descripción:** El módulo debe mantener un catálogo persistente de fuentes de scraping (entidad ScrapedSources) que registre las propiedades operativas de cada una. Se contemplan diez tipos de fuente: BlogPlatform, JobBoard, CodingPlatform, ProfessionalNetwork, Forum, OfficialDocumentation, TechnicalEncyclopedia, EducationalPlatform, GitHubRepository y ArchitectureReference.
**Objetivo:** Al finalizar, el sistema debe ser capaz de incorporar nuevas fuentes simplemente agregando un registro al catálogo sin modificar el código existente.

**ID: WS-14**
**Requerimiento específico:** Registro de trabajos de scraping
**Actores con interacción en este requerimiento:** Sistema.
**Datos involucrados:** Fuente procesada, hora de inicio, hora de fin, estado del trabajo, cantidad de preguntas y documentos encontrados, cantidad de elementos nuevos y mensaje de error en caso de falla.
**Descripción:** Cada ejecución de un scraper debe generar un registro de trabajo (entidad ScrapingJob) que documente todos los aspectos operativos de la ejecución. Los estados posibles del trabajo son Pending, Running, Completed, CompletedWithErrors y Failed, lo que permite distinguir entre una ejecución completamente exitosa, una ejecución con errores parciales y una ejecución fallida en su totalidad.
**Objetivo:** Al finalizar, el equipo de desarrollo debe poder auditar la ejecución del módulo y diagnosticar fallos sin necesidad de revisar los archivos de log.

**ID: WS-15**
**Requerimiento específico:** Búsqueda y consulta de preguntas almacenadas
**Actores con interacción en este requerimiento:** Sistema consumidor (módulo de entrevistas del Prototipo III).
**Datos involucrados:** Filtros por tecnología, categoría, nivel de dificultad y disponibilidad de respuesta.
**Descripción:** El módulo debe proveer métodos de búsqueda de preguntas con soporte de paginación, permitiendo al sistema consumidor recuperar conjuntos de preguntas filtradas según los criterios necesarios. De igual manera, se debe disponer de un método para obtener la lista de tecnologías disponibles en la base de datos.
**Objetivo:** Al finalizar, el módulo de entrevistas debe poder consumir preguntas filtradas sin necesidad de conocer la estructura interna de la base de datos.

**ID: WS-16**
**Requerimiento específico:** Búsqueda y consulta de documentos del corpus RAG
**Actores con interacción en este requerimiento:** Sistema consumidor.
**Datos involucrados:** Filtros por tecnología, categoría de contenido, tipo de contenido, dificultad e idioma.
**Descripción:** De forma análoga al requerimiento anterior, el módulo debe ofrecer métodos de búsqueda de documentos del corpus, también con soporte de paginación. Se incluyen adicionalmente métodos para obtener conteos agrupados por categoría y por tipo de contenido, lo que permite al sistema consumidor estimar la disponibilidad de material antes de lanzar una búsqueda.
**Objetivo:** Al finalizar, el pipeline RAG debe poder identificar y recuperar el material necesario para responder a las consultas del módulo de entrevistas.

**ID: WS-17**
**Requerimiento específico:** Habilitación y deshabilitación selectiva de scrapers
**Actores con interacción en este requerimiento:** Administrador (mediante archivo de configuración).
**Datos involucrados:** Parámetros EnabledScrapers y Scrapers[nombre].Enabled.
**Descripción:** La configuración del sistema debe permitir habilitar o deshabilitar individualmente cada scraper, sin que la modificación de uno afecte el funcionamiento de los demás. Esto resulta indispensable durante el desarrollo y la depuración, ya que permite aislar problemas específicos de una fuente sin detener el módulo completo.
**Objetivo:** Al finalizar, el administrador debe poder ajustar el funcionamiento del módulo mediante el archivo appsettings.json sin necesidad de recompilar.

##### IV.1.1.2 Requerimientos no funcionales

Los requerimientos no funcionales definen las restricciones de calidad y las características operativas que el módulo debe cumplir para garantizar su correcto desempeño bajo condiciones realistas de ejecución. A continuación se describen cada uno de estos requisitos.

**ID: WS-RNF-1**
**Requerimiento específico:** Rendimiento
**Descripción:** El módulo incorpora un retardo aleatorio (jitter) de entre dos mil y cinco mil milisegundos entre solicitudes HTTP, con el propósito de simular tráfico humano y minimizar el riesgo de bloqueo por parte de los servidores de origen. Asimismo, se establece un tiempo límite (timeout) de treinta segundos por solicitud, y el número máximo de páginas por fuente se configura individualmente, con valores que oscilan entre tres y ochenta páginas según la naturaleza de cada fuente y la cantidad de contenido pertinente que ofrece. Estas restricciones son intencionales y privilegian la sostenibilidad de la relación con las fuentes externas por encima de la velocidad de ingestión.

**ID: WS-RNF-2**
**Requerimiento específico:** Resiliencia y tolerancia a fallos
**Descripción:** El módulo implementa un mecanismo de reintentos con retroceso exponencial (exponential backoff) mediante la biblioteca Polly, permitiendo hasta tres reintentos con tiempos de espera de 2^n segundos, así como un manejo específico para las respuestas HTTP 429 (Too Many Requests). Los errores que pueda emitir un scraper individual no deben interrumpir la ejecución del resto: el orquestador captura las excepciones de cada scraper y continúa con el siguiente, persistiendo el detalle del fallo en el registro de trabajo correspondiente para su revisión posterior.

**ID: WS-RNF-3**
**Requerimiento específico:** Escalabilidad
**Descripción:** La arquitectura modular del módulo permite incorporar nuevos scrapers mediante la implementación de la interfaz IScraper, sin necesidad de modificar el código del orquestador. El registro de los nuevos scrapers se realiza por inyección de dependencias utilizando HttpClients nombrados, lo que permite mantener configuraciones independientes de headers y timeouts para cada fuente. Esta organización ha permitido soportar simultáneamente las treinta y un fuentes actualmente configuradas y dejaría espacio para sumar más en iteraciones futuras.

**ID: WS-RNF-4**
**Requerimiento específico:** Registro de eventos (logging) y observabilidad
**Descripción:** El módulo emplea Serilog como framework de logging estructurado, con salida simultánea a consola y a archivo (rotación diaria, retención de treinta archivos). Se registran métricas de inicio y fin de cada scraper, incluyendo cantidad de preguntas encontradas, nuevas, duplicadas, documentos procesados, errores y duración total. Al finalizar cada sesión completa de scraping se genera un resumen consolidado que permite al equipo evaluar el resultado de la ejecución de un solo vistazo, sin necesidad de revisar la traza completa.

**ID: WS-RNF-5**
**Requerimiento específico:** Seguridad y anti-detección
**Descripción:** Para mitigar la detección por parte de los servidores de origen, el módulo implementa rotación de User-Agent con cinco agentes diferentes (Chrome en Windows, Chrome en Mac, Firefox, Safari y Chrome en Linux), seleccionados de forma aleatoria en cada solicitud. Asimismo, se emplea limitación de la frecuencia de solicitudes (rate limiting) con jitter aleatorio para evitar patrones detectables y, para aquellos sitios que cuentan con mecanismos sofisticados de protección anti-bot, se dispone de la automatización de navegador headless mediante Playwright. Cabe aclarar que estas medidas no buscan eludir restricciones legítimas sino comportarse de forma equivalente a un usuario humano que consulta el sitio con frecuencia razonable.

**ID: WS-RNF-6**
**Requerimiento específico:** Persistencia y consistencia de datos
**Descripción:** La capa de persistencia se construye sobre SQL Server utilizando Entity Framework Core en su versión 8. Se definen índices únicos sobre HashFingerprint para garantizar la no duplicación a nivel de base de datos, índices individuales sobre los campos de búsqueda más frecuentes (Category, DifficultyLevel, Technology, Language, SourceSite) y un índice compuesto para búsquedas combinadas sobre documentos. Las relaciones entre entidades emplean comportamiento Restrict para las eliminaciones en cascada y NoAction para las auto-referencias, evitando con ello la posibilidad de borrados encadenados no deseados.

**ID: WS-RNF-7**
**Requerimiento específico:** Mantenibilidad
**Descripción:** El código se organiza en cinco proyectos de .NET con responsabilidades claramente delimitadas. Cada componente principal se expone a través de una interfaz bien definida (IScraper, IQuestionClassifier, IContentClassifier, IScrapedDataRepository, IScrapingOrchestrator), favoreciendo el desacoplamiento y la posibilidad de probar cada componente de manera independiente. Las reglas de clasificación se encuentran externalizadas en un archivo JSON configurable (classification_rules.json), y el módulo cuenta con una suite de pruebas unitarias desarrollada con xUnit y Moq.

**ID: WS-RNF-8**
**Requerimiento específico:** Configurabilidad
**Descripción:** Toda la configuración del módulo reside en el archivo appsettings.json, lo que permite realizar ajustes sin necesidad de recompilar. Se admite configuración individual por fuente (habilitación, frecuencia, límite de páginas) y configuración global (retardos, timeouts, reintentos, lista de User-Agents, expresión cron). Esta separación entre configuración y código facilita las pruebas y la operación en distintos entornos.

**ID: WS-RNF-9**
**Requerimiento específico:** Disponibilidad
**Descripción:** El servicio opera como un Background Service del runtime de .NET (Hosted Service), de ejecución continua. Ante errores críticos, el sistema registra el error en los logs pero no detiene su ejecución, garantizando la continuidad operativa del módulo aún en presencia de fallos puntuales en alguna fuente. Esta política refleja la naturaleza del módulo: dado que se trata de un servicio en segundo plano sin presencia ante el usuario, resulta preferible perder un ciclo de actualización de una fuente concreta que detener todo el proceso por una excepción aislada.

#### IV.1.2 Reglas de Negocio

Las reglas de negocio del módulo de scraping definen las condiciones y restricciones que gobiernan el procesamiento de cada elemento de contenido durante su tránsito por el pipeline. Estas reglas determinan qué contenido se acepta, cómo se clasifica y bajo qué circunstancias se persiste en la base de datos.

En primer lugar, una pregunta extraída se considera válida únicamente cuando satisface en conjunto las siguientes condiciones: debe tener entre veinte y quinientos caracteres de longitud, debe contener un signo de interrogación antes del carácter cuatrocientos, no debe corresponder a un texto narrativo (lo cual se detecta a partir de inicios típicos como "paso 1:" o "introducción"), no debe contener rúbricas de evaluación brasileñas, no debe estar redactada en portugués y no debe ser una frase vaga de menos de treinta caracteres. La conjunción de estas condiciones busca filtrar texto que, aunque parezca pregunta, no contiene en realidad una formulación interrogativa válida para el contexto de una entrevista.

De manera complementaria, una respuesta se considera válida cuando contiene al menos veinte caracteres después de la limpieza HTML. Las respuestas en portugués y aquellas que incluyan rúbricas de evaluación se rechazan. La longitud máxima admitida es de cuatro mil caracteres, truncándose el contenido excedente para evitar inflar el campo de la base de datos con respuestas excesivamente largas que rara vez aportan información adicional útil para el modelo.

El procesamiento de cada pregunta sigue un pipeline secuencial de siete pasos. En el primero se asigna el identificador de la fuente desde la cual se extrajo la pregunta. En el segundo se aplica el filtro de calidad, verificando que la pregunta cuente con una respuesta de al menos veinte caracteres. En el tercero se aplica el filtro de idioma. En el cuarto se aplica el filtro de relevancia, validando que el contenido sea pertinente al ámbito de tecnologías de la información mediante el cruce con la lista de keywords IT y la lista negra de temas. En el quinto paso se realiza la clasificación automática, asignando categoría, subcategoría, dificultad, tags y tecnología principal. En el sexto se calcula el hash SHA-256 del texto normalizado y se verifica su unicidad en la base de datos. Finalmente, en el séptimo se persiste el registro. Esta secuencia es estricta: si alguno de los filtros de los pasos dos, tres o cuatro descarta el contenido, el procesamiento se detiene inmediatamente y no se incurre en el costo de la clasificación.

El pipeline de procesamiento para los documentos del corpus RAG es análogo, aunque con una estructura algo más sencilla. Se compone de cinco pasos: asignación del identificador de fuente, filtrado de relevancia para el ámbito IT, clasificación automática (que incluye categoría, subcategoría, tipo de contenido, dificultad, tags, tecnología y puntaje de confianza), verificación de deduplicación mediante hash SHA-256 y, finalmente, persistencia en la base de datos. La omisión del filtro de idioma para los documentos es intencional, dado que los documentos técnicos suelen contener fragmentos de código y texto mezclado en varios idiomas, y la detección automática de idioma sobre este tipo de contenido produce resultados poco confiables.

La regla de frecuencia de scraping establece que cada fuente tiene asignada una frecuencia configurable en horas, y que el scraper de una fuente no debe ejecutarse si la hora actual es anterior a la suma de LastScrapedAt más FrequencyHours. Si una fuente nunca ha sido procesada (LastScrapedAt es nulo), el scraper se ejecuta de manera inmediata. Esta política tiene un doble propósito: por una parte, evitar consultas innecesarias a las fuentes externas y, por otra, distribuir la carga del módulo a lo largo del día.

En cuanto a la clasificación de preguntas, se contemplan cuatro categorías principales: Technical, que abarca preguntas sobre tecnología, programación, algoritmos y herramientas; Behavioral, que recoge preguntas sobre comportamiento pasado y experiencias profesionales; Situational, que incluye preguntas hipotéticas del tipo "¿qué harías si...?"; y General, donde se agrupan preguntas generales de entrevista sobre motivación y trayectoria profesional. Cuando ninguna de estas categorías alcanza el puntaje mínimo de confianza, se asigna Unknown.

La normalización del texto para la deduplicación es un proceso determinista que aplica las siguientes transformaciones: conversión a minúsculas, eliminación de artículos en inglés (the, a, an) y en español (el, la, un, una, los, las, unos, unas), remoción de toda puntuación y normalización de los espacios múltiples a uno solo. En el caso particular de los documentos se aplican adicionalmente dos pasos: la remoción de los bloques de código (porque suelen repetirse entre fuentes que comparten ejemplos comunes) y el truncado a quinientos caracteres antes de calcular el hash. Esta variante para documentos privilegia la detección de duplicados sobre el inicio del documento, que es la parte más estable e identitaria.

La clasificación por puntaje funciona de la siguiente manera: para cada pregunta o documento se calcula un puntaje por cada categoría candidata, en el que las coincidencias por patrones de expresiones regulares aportan tres puntos y las coincidencias por keywords aportan un punto cada una. Resulta ganadora la categoría con el mayor puntaje, siempre y cuando supere el umbral mínimo de dos puntos. La confianza de la clasificación se calcula como el cociente entre el puntaje ganador y el puntaje total acumulado sobre todas las categorías, lo que permite obtener una métrica entre 0.0 y 1.0 que representa qué tan dominante fue la categoría ganadora frente a las demás.

#### IV.1.3 Casos de Uso

Con el propósito de brindar una explicación lo suficientemente detallada para comprender las funcionalidades que se requieren construir en este módulo, se presenta a continuación la especificación de los casos de uso relevantes, describiendo el flujo principal que se espera ocurra debido a la interacción del actor con el sistema, los actores que intervienen y las alternativas que puedan generar flujos distintos. Cabe recordar que, al tratarse de un Worker Service sin interfaz gráfica, los actores son siempre componentes del sistema o consumidores programáticos.

**CU-001: Ejecutar scraping programado automático**
**Actor:** Sistema (cron scheduler).
**Precondición:** El Worker Service se encuentra en ejecución.
**Flujo principal:** El ScrapingWorker detecta que es momento de ejecutar, ya sea porque coincide con la expresión cron configurada o porque se trata de la primera ejecución del servicio. A continuación, crea un nuevo scope de inyección de dependencias, obtiene una instancia de IScrapingOrchestrator y, mediante la invocación de RunAllScrapersAsync(), inicia la ejecución coordinada de los scrapers. El orquestador itera sobre cada scraper habilitado, verifica la frecuencia de cada fuente, ejecuta los scrapers que lo requieran, y procesa, clasifica, deduplica y persiste los resultados. Finalmente, registra un resumen de la sesión en los logs.
**Postcondición:** Las nuevas preguntas y documentos quedan almacenados en la base de datos. Los registros de los trabajos de scraping han sido generados.

**CU-002: Ejecutar un scraper específico**
**Actor:** Sistema (invocación programática).
**Precondición:** El scraper solicitado existe en el sistema.
**Flujo principal:** Se invoca el método RunScraperAsync con el nombre del scraper, se localiza el scraper por nombre dentro del catálogo registrado en el contenedor de inyección de dependencias, y se ejecuta el pipeline completo de extracción, clasificación, deduplicación y persistencia.
**Flujo alternativo:** Si el scraper solicitado no existe, el sistema retorna un resultado con Success igual a falso y un mensaje descriptivo.

**CU-003: Extraer preguntas Q&A de una fuente web**
**Actor:** Scraper individual.
**Precondición:** El scraper se encuentra habilitado y la fuente es accesible.
**Flujo principal:** El scraper navega a las URL configuradas de la fuente, aplica rate limiting entre solicitudes, analiza el HTML o la respuesta de la API correspondiente para extraer pares pregunta-respuesta, crea objetos ScrapedQuestion con su normalización y hash, y retorna un ScrapingResult que contiene la lista completa de preguntas extraídas.

**CU-004: Extraer documentos técnicos para el corpus RAG**
**Actor:** Scraper individual.
**Precondición:** El scraper soporta extracción de documentos.
**Flujo principal:** El scraper navega a las URL de la fuente, extrae el contenido HTML de las páginas, convierte el HTML a Markdown limpio, divide el contenido extenso en chunks de entre quinientas y mil quinientas palabras, crea objetos ScrapedDocument para cada fragmento y retorna un ScrapingResult con la lista de documentos producidos.

**CU-005: Clasificar una pregunta de entrevista**
**Actor:** Orquestador.
**Precondición:** La pregunta ha superado los filtros de calidad e idioma.
**Flujo principal:** Se normaliza el texto de la pregunta, se calcula el puntaje por cada categoría mediante keywords y patrones, se selecciona la categoría ganadora (con un score mínimo de dos puntos), y se determinan la subcategoría técnica, la dificultad, la tecnología principal y los tags asociados. El resultado se retorna como un ClassificationResult que el orquestador adjunta al objeto de la pregunta antes de su persistencia.

**CU-006: Clasificar un documento del corpus RAG**
**Actor:** Orquestador.
**Precondición:** El documento ha superado el filtro de relevancia IT.
**Flujo principal:** Se normalizan el título y el contenido, se calcula el puntaje por cada ContentCategory de las más de ciento treinta disponibles, se determina el tipo de contenido y la dificultad, se extraen los tags y se calcula el puntaje de confianza. El resultado se retorna como un DocumentClassificationResult.

**CU-007: Deduplicar contenido**
**Actor:** Orquestador.
**Precondición:** El contenido ha sido clasificado.
**Flujo principal:** Se normaliza el texto del registro, se calcula su SHA-256 sobre el texto normalizado y se consulta la base de datos por el HashFingerprint resultante. Si el hash ya existe, el contador de duplicados se incrementa y el registro se marca como duplicado, estableciendo la referencia al registro original. En caso contrario, el registro se persiste como contenido nuevo.

**CU-008: Consultar preguntas almacenadas**
**Actor:** Módulo consumidor (típicamente el módulo de entrevistas del Prototipo III).
**Precondición:** Existen preguntas en la base de datos.
**Flujo principal:** Se invoca el repositorio con los filtros opcionales correspondientes a tecnología, categoría, dificultad y disponibilidad de respuesta. Se retornan las preguntas activas y no duplicadas, ordenadas por fecha de creación descendente y con soporte para paginación mediante skip/take.

**CU-009: Consultar documentos del corpus RAG**
**Actor:** Sistema RAG (pipeline de procesamiento e indexación vectorial).
**Precondición:** Existen documentos en la base de datos.
**Flujo principal:** Se invoca el repositorio con los filtros opcionales de tecnología, categoría, tipo de contenido, dificultad e idioma. Se retornan los documentos activos y no duplicados, ordenados por fecha descendente y con soporte de paginación.

### IV.2 Diseño

El paso necesario, posterior al análisis realizado y previo a la implementación de este prototipo, consiste en modelar con precisión y detalle la estructura y funcionamiento de cada una de las partes que conformarán al módulo. En esta sección se describen los patrones de diseño aplicados, los principios de ingeniería de software seguidos, la arquitectura lógica y de despliegue del módulo, así como el diseño de la base de datos y los diagramas que ilustran los flujos principales de ejecución.

#### IV.2.1 Patrones de diseño utilizados

La selección de patrones de diseño responde a tres requerimientos transversales del módulo: la posibilidad de incorporar nuevos scrapers sin alterar el código existente (extensibilidad), la posibilidad de mantener el código de forma sostenible en el tiempo (mantenibilidad) y la separación clara entre componentes con responsabilidades distintas (desacoplamiento). Atendiendo a estas tres preocupaciones, se aplicaron los siguientes patrones.

El patrón Strategy se aplica a cada uno de los scrapers, en tanto que todos ellos implementan la interfaz IScraper con su propia estrategia de extracción específica para la fuente que les corresponde. Esto permite intercambiar los algoritmos de scraping sin modificar el orquestador. Sobre esta base se aplica adicionalmente el patrón Template Method en la clase BaseScraper, que define el esqueleto del algoritmo general (rate limiting, manejo de errores, registro en logs) y deja a las clases derivadas la implementación del método ScrapeAsync con la lógica concreta de su fuente. De esta manera se evita repetir en cada scraper el código común de infraestructura.

El patrón Repository se aplica a través de ScrapedDataRepository, que abstrae el acceso a datos detrás de la interfaz IScrapedDataRepository y desacopla la lógica de negocio del orquestador respecto de la capa de persistencia. Esta abstracción facilita además la elaboración de pruebas unitarias mediante mocks. El patrón Orchestrator se materializa en ScrapingOrchestrator, que coordina la ejecución secuencial de todos los scrapers y gestiona el ciclo de vida de los trabajos de scraping registrados en la tabla ScrapingJobs.

El patrón Factory se aplica indirectamente mediante el uso de IHttpClientFactory, el cual permite crear clientes HTTP nombrados por scraper, con configuración independiente de headers y timeouts. Asimismo, todos los componentes del módulo se registran y resuelven mediante el contenedor de inyección de dependencias provisto por .NET, lo que constituye una aplicación práctica del patrón Dependency Injection y del principio de inversión de dependencias.

Para la configuración del módulo se aplica el patrón Options Pattern, vinculando la sección ScrapingSettings del archivo appsettings.json a una clase fuertemente tipada mediante IOptions de T. Esto provee tipado estático sobre la configuración y previene errores comunes de tipeo o de cambios de nombre. Finalmente, el patrón Worker Service de .NET se aplica para que ScrapingWorker opere como Background Service, gestionando el ciclo de vida completo del proceso de scraping, y el patrón Chain of Responsibility se manifiesta en el pipeline de procesamiento, que encadena de manera secuencial los filtros (calidad de respuesta, idioma, relevancia IT, clasificación y deduplicación) de modo que cada eslabón puede detener el procesamiento si su condición no se satisface.

#### IV.2.2 Principios SOLID aplicados

Más allá de los patrones de diseño concretos, el módulo se construyó respetando los cinco principios SOLID, los cuales han guiado tanto la división en proyectos como la definición de las interfaces de cada componente.

El principio de responsabilidad única (Single Responsibility) se manifiesta en la división del módulo en cinco proyectos, cada uno con una responsabilidad bien delimitada: Core define los contratos y modelos, Data gestiona la persistencia, Classifier encapsula la lógica de clasificación, Scrapers contiene la lógica de extracción y Worker controla la ejecución del servicio. Ningún proyecto asume responsabilidades de otro.

El principio abierto-cerrado (Open/Closed) se cumple gracias a que la incorporación de nuevos scrapers se realiza simplemente implementando la interfaz IScraper, sin necesidad de modificar el orquestador existente. De manera similar, el principio de sustitución de Liskov (Liskov Substitution) se respeta en tanto que todos los scrapers son intercambiables a través de la interfaz IScraper sin alterar el comportamiento esperado del sistema. El principio de segregación de interfaces (Interface Segregation) se aplica al definir interfaces especializadas: IQuestionClassifier se ocupa exclusivamente de las preguntas, mientras que IContentClassifier se ocupa exclusivamente de los documentos. Por último, el principio de inversión de dependencias (Dependency Inversion) se garantiza por el hecho de que las capas superiores (Worker, Scrapers) dependen de las abstracciones definidas como interfaces en Core, y no de las implementaciones concretas.

#### IV.2.3 Arquitectura

El sistema sigue una arquitectura en capas (Layered Architecture) con una separación clara de responsabilidades entre cinco proyectos. A continuación se describen tres elementos complementarios: la organización lógica del módulo, las dependencias entre proyectos y la arquitectura de despliegue del Worker Service.

##### IV.2.3.1 Arquitectura lógica

Las capas del módulo se organizan, desde el punto de entrada hasta la capa más interna de contratos, en el siguiente orden. La capa Worker constituye el punto de entrada del módulo y aloja al ScrapingWorker, que es la clase BackgroundService encargada de la programación cron. Inmediatamente por debajo se encuentra la capa Scrapers, que aloja al ScrapingOrchestrator junto con los treinta y un scrapers concretos, apoyados en la clase BaseScraper que actúa como Template Method. Por debajo se ubica la capa Classifier, que contiene el KeywordClassifier para las preguntas Q&A y el ContentClassifier para los documentos del corpus. Más abajo se encuentra la capa Data, responsable del acceso a datos y de la persistencia mediante ScrapingDbContext y ScrapedDataRepository sobre Entity Framework Core. Finalmente, en la base se sitúa la capa Core, que aloja las interfaces, los modelos de dominio, las enumeraciones y las clases de configuración.

##### IV.2.3.2 Dependencias entre proyectos

La estructura de dependencias entre los cinco proyectos sigue un flujo unidireccional. La capa Worker depende de las capas Scrapers, Classifier, Data y Core. Las capas Scrapers, Classifier y Data dependen, todas ellas, únicamente de Core. El proyecto Core no presenta dependencias internas hacia otros proyectos del módulo, lo que lo convierte en la base estable sobre la que se construye toda la arquitectura. Esta disposición garantiza que un cambio en la capa más superficial no se propague involuntariamente hasta las capas más profundas.

##### IV.2.3.3 Arquitectura de despliegue

Desde el punto de vista del despliegue, el módulo consiste en un Worker Service que se ejecuta como un proceso de .NET 8 dentro de su propio contenedor de Docker (scraping-worker en el archivo docker-compose.yml). Dicho proceso se comunica con una instancia de SQL Server para la persistencia de los datos producidos, accede a las treinta y un fuentes web mediante HTTP/HTTPS para realizar las extracciones, y escribe los archivos de log en el directorio local logs/ mediante Serilog. Cabe aclarar que este Worker Service forma parte del perfil pipeline de Docker Compose, lo que significa que no se inicia automáticamente con el resto del sistema, sino que debe lanzarse explícitamente con el comando `docker compose --profile pipeline up scraping-worker`. Esta decisión es deliberada y se basa en que el módulo no debe ejecutarse durante el uso normal del sistema, sino únicamente cuando el equipo de desarrollo decide actualizar el corpus.

#### IV.2.4 Diseño de Base de Datos

La base de datos del módulo de scraping se denomina InterviewSimulator y se compone de cuatro tablas principales que almacenan, respectivamente, las fuentes de datos catalogadas, las preguntas Q&A extraídas, los documentos técnicos del corpus RAG y el historial de trabajos de scraping ejecutados. A continuación se describe cada una de estas tablas, indicando para cada columna su tipo de datos, restricciones aplicables y propósito dentro del modelo.

La tabla ScrapedSources almacena el catálogo de fuentes de scraping configuradas. Sus columnas son Id (entero, llave primaria con identidad), Name (cadena de hasta cien caracteres, no nula, única), BaseUrl (cadena de hasta quinientos caracteres, no nula), SourceType (entero correspondiente a la enumeración de tipos de fuente, no nulo), IsActive (booleano que indica si la fuente está activa, con valor por defecto verdadero), ScrapingFrequencyHours (entero que indica la frecuencia en horas, con valor por defecto veinticuatro), LastScrapedAt (datetime2 nullable que registra la última ejecución), CreatedAt (datetime2 no nullable con la fecha de creación del registro) y Notes (cadena de hasta quinientos caracteres, nullable, para notas operativas).

La tabla ScrapedQuestions almacena las preguntas de entrevista extraídas y procesadas. Sus columnas son Id (entero, llave primaria con identidad), SourceId (entero, llave foránea hacia ScrapedSources, no nulo), QuestionText (cadena de hasta dos mil caracteres, no nula, con el texto original de la pregunta), QuestionTextNormalized (cadena de hasta dos mil caracteres, no nula, con el texto ya normalizado para deduplicación), Category (entero correspondiente a la enumeración de categorías, no nulo), Subcategory (cadena de hasta doscientos caracteres, nullable, con la subcategoría técnica cuando aplique), DifficultyLevel (entero correspondiente a la enumeración de niveles, no nulo), Tags (cadena de hasta quinientos caracteres, nullable, que almacena un arreglo JSON con las palabras clave detectadas), OriginalLanguage (cadena de hasta diez caracteres, con valor por defecto "en"), SourceUrl (cadena de hasta mil caracteres, nullable, con la URL exacta donde se encontró la pregunta), AnswerText (cadena nvarchar(max), nullable, con el texto de la respuesta), Technology (cadena de hasta cien caracteres, nullable, con la tecnología principal detectada), RawContent (cadena nvarchar(max), nullable, con el HTML crudo extraído), IsActive (booleano no nulo, con valor por defecto verdadero), IsDuplicate (booleano no nulo que indica si el registro es un duplicado), DuplicateOfId (entero, llave foránea auto-referencial, nullable, que apunta al registro original cuando el actual es un duplicado), HashFingerprint (cadena de sesenta y cuatro caracteres, no nula, única, que contiene el SHA-256 del texto normalizado), ScrapedAt (datetime2 no nullable con la fecha de la extracción), CreatedAt (datetime2 no nullable con la fecha de creación) y UpdatedAt (datetime2 nullable con la fecha de última actualización).

La tabla ScrapedDocuments almacena los documentos técnicos que conforman el corpus RAG. Su estructura es análoga a la de ScrapedQuestions con algunas diferencias significativas: en lugar de los campos QuestionText y AnswerText, contiene Title (hasta quinientos caracteres) y Content (nvarchar(max)) para el contenido del documento; incorpora el campo WordCount para almacenar el conteo de palabras; incorpora ContentCategory (entero) y ContentType (entero) en lugar de Category y Subcategory; e incluye los campos ParentDocumentId (auto-referencia nullable hacia el documento original cuando el registro corresponde a un fragmento) y ChunkIndex (entero, nullable, que indica la posición del fragmento dentro de su documento padre). Los demás campos (HashFingerprint, IsDuplicate, DuplicateOfId, etcétera) replican el modelo de ScrapedQuestions.

Finalmente, la tabla ScrapingJobs registra el historial de ejecuciones del módulo. Cada registro contiene Id (llave primaria con identidad), SourceId (llave foránea hacia ScrapedSources), Status (entero correspondiente a la enumeración ScrapingStatus), StartedAt y CompletedAt (datetime2 que delimitan la duración de la ejecución), QuestionsFound, QuestionsNew, DocumentsFound y DocumentsNew (enteros con las métricas de resultado) y ErrorMessage (nvarchar(max), nullable, con el detalle del error cuando la ejecución terminó en estado Failed o CompletedWithErrors).

Sobre estas tablas se definen los índices necesarios para asegurar el desempeño de las consultas más frecuentes: un índice único sobre HashFingerprint en ScrapedQuestions y en ScrapedDocuments para garantizar la deduplicación a nivel de motor de base de datos, índices individuales sobre Category, DifficultyLevel, Technology, Language y SourceSite para soportar los filtros del módulo de entrevistas, un índice compuesto para búsquedas combinadas sobre documentos y un índice sobre StartedAt en ScrapingJobs para facilitar la consulta cronológica de las ejecuciones.

##### IV.2.4.1 Modelo de Datos

El modelo de datos del módulo se compone de cuatro entidades principales con las siguientes relaciones, las cuales se materializan en la base de datos mediante las llaves foráneas descritas anteriormente.

Una ScrapedSource se relaciona con muchas ScrapedQuestion: una fuente puede generar múltiples preguntas a lo largo de las ejecuciones del módulo. Análogamente, una ScrapedSource se relaciona con muchas ScrapedDocument y con muchas ScrapingJob, dado que cada ejecución sobre una fuente genera un nuevo registro de trabajo. Adicionalmente, ScrapedQuestion mantiene una auto-referencia opcional consigo misma a través del campo DuplicateOf, lo que permite indicar que un registro es duplicado de otro previamente persistido. ScrapedDocument presenta dos auto-referencias: una para la relación padre-fragmento (ParentDocument) y otra para los duplicados (DuplicateOf).

Las enumeraciones definidas en el modelo son las siguientes. QuestionCategory contiene los valores Technical (0), Behavioral (1), Situational (2), General (3) y Unknown (99). ContentCategory cuenta con más de ciento treinta valores organizados en grupos por lenguajes (Java, C#, Python, entre otros), frameworks (React, Angular, entre otros), bases de datos (SQL, MongoDB, entre otras), herramientas DevOps (Docker, Kubernetes, entre otras), conceptos de programación, arquitectura, estructuras de datos, algoritmos y áreas especializadas. ContentType admite los valores Documentation (0), Tutorial (1), Article (2), Reference (3), Guide (4), Cheatsheet (5), Pattern (6), Comparison (7), InterviewQA (8), GitHubRepo (9) y Unknown (99). DifficultyLevel contempla Junior (0), Mid (1), Senior (2) y Unknown (99). ScrapingStatus contiene Pending (0), Running (1), Completed (2), CompletedWithErrors (3) y Failed (4). Por último, SourceType admite BlogPlatform (0), JobBoard (1), CodingPlatform (2), ProfessionalNetwork (3), Forum (4), OfficialDocumentation (5), TechnicalEncyclopedia (6), EducationalPlatform (7), GitHubRepository (8), ArchitectureReference (9) y Other (99).

Una vez expresado el modelo de datos del módulo, las relaciones entre sus entidades pueden representarse de forma gráfica mediante un diagrama Entidad-Relación. En dicha representación, la tabla ScrapedSources constituye la entidad central, con relaciones de uno a muchos hacia ScrapedQuestions, ScrapedDocuments y ScrapingJobs. ScrapedQuestions presenta una auto-referencia opcional hacia sí misma para la relación de duplicados. ScrapedDocuments presenta dos auto-referencias, una para la relación padre-fragmento y otra para duplicados. Este diagrama permite visualizar de un solo vistazo cómo se vinculan las cuatro tablas principales del módulo y constituye la base sobre la que se sustenta el pipeline de procesamiento.

#### IV.2.5 Diagramas de Flujo

##### IV.2.5.1 Flujo general del sistema

El flujo general del módulo comienza con el inicio del Worker Service, momento en el cual se ejecuta una sesión de scraping inmediata sin esperar al siguiente disparo del cron. Posteriormente, se calcula la próxima ejecución según la expresión cron configurada y el Worker entra en un ciclo de espera. Dentro de cada sesión se obtienen los scrapers habilitados desde el contenedor de inyección de dependencias y se itera sobre cada uno verificando si está habilitado individualmente y si requiere ejecución según su frecuencia. Para los scrapers que cumplen ambas verificaciones, se crea un registro de trabajo (Job) con estado Running, se ejecuta el método ScrapeAsync sobre el scraper correspondiente, se procesan las preguntas Q&A y los documentos RAG resultantes a través de sus respectivos pipelines, y finalmente se actualiza el estado del Job a Completed (o a CompletedWithErrors o Failed según el caso). Al concluir la sesión se registra un resumen consolidado en los logs y el ciclo se repite indefinidamente.

##### IV.2.5.2 Flujo de procesamiento de preguntas Q&A

Cada pregunta extraída por un scraper atraviesa un flujo secuencial de validación antes de ser persistida. En primer lugar, se verifica que la pregunta cuente con una respuesta de al menos veinte caracteres; en caso negativo, se descarta. A continuación, se valida que el idioma detectado sea español o inglés. Posteriormente se evalúa que el contenido sea relevante para el ámbito de tecnologías de la información, cotejando contra las listas de keywords y la lista negra de temas no relacionados. Si la pregunta supera estos tres filtros, se clasifica automáticamente y se calcula el hash SHA-256 sobre su texto normalizado. Si dicho hash ya existe en la base de datos, la pregunta se marca como duplicada y se actualiza la referencia al registro original; en caso contrario, se persiste como pregunta nueva con todos sus atributos de clasificación.

#### IV.2.6 Diagramas de Actividades

##### IV.2.6.1 Actividad: Sesión de scraping completa

La actividad inicia con el registro del evento "INICIO DE SCRAPING ORQUESTADO" en los logs. A continuación se obtienen las fuentes activas desde la base de datos y se inicia un ciclo iterativo sobre los scrapers disponibles. Para cada scraper se realizan cuatro verificaciones: primero se evalúa si hay una solicitud de cancelación pendiente, en cuyo caso se aborta la sesión; luego se verifica si el scraper está habilitado en el parámetro EnabledScrapers del archivo de configuración; a continuación se verifica si su configuración individual Config.Enabled es verdadera; y finalmente se evalúa si su frecuencia de ejecución permite que el scraper se ejecute en este momento. Solo aquellos scrapers que superan las cuatro verificaciones se ejecutan mediante el método RunSingleScraper, el cual se encuentra protegido con un bloque try/catch para evitar que un error en un scraper interrumpa el resto. Los resultados se acumulan y, al finalizar el recorrido de todos los scrapers, se genera un resumen consolidado y se actualiza el catálogo con las nuevas fechas de ejecución.

#### IV.2.7 Diagramas de Secuencia

##### IV.2.7.1 Secuencia: Ejecución del Worker

La secuencia de ejecución del Worker involucra seis participantes: el ScrapingWorker, el Orchestrator, un scraper individual (representado como Scraper(N)), los clasificadores (Classifier(s)), el Repository y la base de datos subyacente. El flujo comienza cuando el Worker invoca el método RunAllScrapersAsync sobre el Orchestrator. Este último consulta las fuentes activas a través del Repository y, para cada scraper habilitado, crea o recupera el registro de la fuente, registra un nuevo Job, ejecuta el método ScrapeAsync sobre el scraper correspondiente, clasifica cada pregunta y documento mediante los clasificadores, verifica los duplicados consultando el Repository y persiste el contenido nuevo. Al finalizar el procesamiento del scraper, el Orchestrator actualiza el estado del Job y la fecha de último scraping de la fuente, y retorna el resultado consolidado al Worker para su registro en logs.

##### IV.2.7.2 Secuencia: Clasificación de una pregunta

La clasificación de una pregunta involucra tres participantes: el Orchestrator, el KeywordClassifier y el archivo classification_rules.json en el que se encuentran codificadas las reglas. El Orchestrator invoca el método Classify pasando el texto de la pregunta. El clasificador normaliza el texto y, a continuación, itera sobre cada categoría definida en el archivo de reglas. Para cada categoría se cuentan las coincidencias de keywords (que aportan un punto cada una) y se evalúan los patrones de expresiones regulares (que aportan tres puntos cada coincidencia). Se selecciona la categoría con el mayor puntaje siempre que supere el umbral de dos puntos, se determinan adicionalmente la dificultad, la tecnología principal, la subcategoría y los tags, y el resultado se retorna como un objeto ClassificationResult.

#### IV.2.8 Mapa de Navegación

Dado que el módulo opera como un Worker Service sin interfaz de usuario, el mapa de navegación no describe pantallas sino el flujo de ejecución del proceso a lo largo del tiempo. El flujo comienza con el inicio del Worker mediante el comando `dotnet run`, seguido de una fase de configuración que incluye la carga del archivo appsettings.json, el registro del contenedor de inyección de dependencias, la configuración de Serilog y la inicialización de Entity Framework Core. A continuación se verifica la existencia de la base de datos mediante el método EnsureCreatedAsync. Una vez completada la fase de configuración, el Worker ingresa a su ciclo principal, que consiste en una ejecución inmediata seguida de sesiones periódicas de acuerdo con el cron configurado. Cada sesión ejecuta los scrapers habilitados (Dev.to mediante su API REST, Medium mediante Playwright, LeetCode mediante su API GraphQL, y así sucesivamente para el resto de las treinta y un fuentes), procesa los resultados a través de los pipelines de Q&A y de documentos RAG, registra el resumen, calcula la próxima ejecución y se queda en espera. El ciclo puede interrumpirse en cualquier momento mediante un CancellationToken propagado desde el host.

Los datos almacenados por el Worker alimentan tres consumidores principales del sistema: las preguntas Q&A nutren al módulo de simulación de entrevistas del Prototipo III, el corpus técnico alimenta al pipeline RAG que se describe en la siguiente sección, y el historial de trabajos se mantiene disponible para un eventual dashboard de monitoreo en iteraciones posteriores.

#### IV.2.9 Resultados del módulo de scraping

Tras varios ciclos de ejecución del módulo sobre el conjunto de las treinta y un fuentes configuradas, se recopilaron los siguientes resultados consolidados al cierre de esta iteración del prototipo. El total de ejecuciones registradas en la tabla ScrapingJobs ascendió a ciento treinta y uno, de las cuales ciento catorce (un ochenta y siete por ciento) se completaron de forma exitosa, quince (un once por ciento) finalizaron con errores parciales en alguno de los scrapers, y dos (un dos por ciento) permanecían aún en proceso al momento de cerrar la recopilación. El corpus resultante alcanzó cuatro mil setecientas sesenta y cuatro preguntas Q&A almacenadas en ScrapedQuestions y treinta y cuatro mil cincuenta y ocho documentos técnicos en ScrapedDocuments. La duración de cada ejecución completa, considerando todos los scrapers habilitados, varió entre quince y veinte horas, lo cual es consistente con los retardos intencionales descritos en el requerimiento de rendimiento.

##### IV.2.9.1 Distribución por idioma

El filtro de idioma aplica exactamente lo establecido en el requerimiento WS-7: se admite contenido en español y en inglés, y se rechaza el contenido en portugués. La distribución resultante sobre el corpus de preguntas Q&A muestra que cuatro mil quinientas cincuenta y nueve preguntas (un noventa y cinco coma siete por ciento del total) están en inglés, doscientas cinco preguntas (un cuatro coma tres por ciento) están en español, y ninguna pregunta en portugués llegó a persistirse, lo cual confirma la efectividad del filtro. El predominio del inglés se explica de manera natural por la mayor disponibilidad de preguntas técnicas en ese idioma en las fuentes configuradas, dado que sitios como LeetCode, InterviewBit, GeeksForGeeks, Microsoft Learn, MDN Web Docs y Stack Overflow operan mayoritariamente en inglés. Las fuentes que más aportaron al corpus en español fueron DigitalOcean, KeepCoding y CSharpCorner. Cabe aclarar que esta mezcla bilingüe resulta funcional para el caso de uso del prototipo, dado que tanto el modelo de chat Qwen 2.5 7B como el modelo de embeddings nomic-embed-text manejan ambos idiomas de forma nativa.

##### IV.2.9.2 Diversidad tecnológica

El clasificador automático identificó noventa y ocho tecnologías únicas dentro del conjunto de preguntas Q&A, y un universo más amplio en los documentos del corpus RAG, donde se incluyen variantes ortográficas, abreviaturas y combinaciones detectadas en títulos y contenidos. Las tecnologías más representadas en el corpus de preguntas incluyen, entre otras, JavaScript, Python, Java, C#, .NET, React, Angular, Node.js, SQL, Docker, AWS, Azure, Kubernetes, Spring, Django, Flask, TypeScript, Go, Rust, PHP, Ruby, Swift y Kotlin. Esta diversidad cubre satisfactoriamente el requisito del proyecto de abarcar las tecnologías más comunes del sector de desarrollo de software, en alineación con el catálogo de veinticinco perfiles IT que se introduce en el Prototipo III.

##### IV.2.9.3 Eficacia de la deduplicación

El mecanismo de deduplicación basado en el hash SHA-256 sobre el texto normalizado (descrito en el requerimiento WS-5) operó con efectividad máxima durante el período de ejecución: el cien por ciento de las preguntas y documentos persistidos son únicos, sin registros marcados como duplicados. Esto valida que la normalización aplicada (conversión a minúsculas, remoción de artículos en español y en inglés, eliminación de toda la puntuación y compresión de espacios) es suficiente para detectar las coincidencias exactas entre fuentes distintas que pudieran replicar el mismo contenido.

##### IV.2.9.4 Almacenamiento

El corpus completo se almacena en la base de datos InterviewSimulator sobre SQL Server. El tamaño físico de las tablas principales tras la ingestión total fue de aproximadamente quince megabytes para ScrapedQuestions (cuatro mil setecientos sesenta y cuatro registros), aproximadamente doscientos ochenta megabytes para ScrapedDocuments (treinta y cuatro mil cincuenta y ocho registros), menos de un megabyte para ScrapingJobs (ciento treinta y un registros) y menos de un megabyte para ScrapedSources (treinta y un registros). Estos datos en su forma cruda sirven como entrada al pipeline RAG, descrito a continuación, que los transforma en una representación vectorial consultable mediante Qdrant.

### IV.3 Pipeline RAG (Retrieval-Augmented Generation)

El módulo de scraping documentado en las secciones anteriores produce datos crudos: por un lado, las preguntas Q&A almacenadas en la tabla ScrapedQuestions, y por otro, los documentos técnicos almacenados en la tabla ScrapedDocuments, ambos sobre SQL Server. Para que estos datos puedan alimentar al Motor IA del Prototipo III mediante búsqueda semántica, se hace necesario un segundo pipeline, denominado pipeline RAG, que transforma el corpus en una representación vectorial consultable. Esta sección describe la arquitectura, los componentes y los datos producidos por dicho pipeline.

#### IV.3.1 Objetivo del pipeline

El pipeline RAG cumple cuatro funciones esenciales. En primer lugar, limpia el contenido HTML de las preguntas y los documentos, removiendo etiquetas, scripts y artefactos que no aportan información semántica. En segundo lugar, fragmenta los documentos largos en chunks de tamaño manejable, preservando la coherencia semántica de cada fragmento. En tercer lugar, vectoriza cada fragmento mediante un modelo de embeddings, produciendo representaciones numéricas de setecientas sesenta y ocho dimensiones que capturan el significado del texto. En cuarto lugar, persiste estos vectores en una base de datos vectorial (Qdrant) optimizada para búsqueda por similitud cosine.

El resultado final del pipeline es una colección de veintinueve mil trescientos setenta y un vectores almacenados en Qdrant, organizados en la colección llamada interview_questions, lista para ser consultada por el Motor IA con filtros estructurados por categoría, dificultad y tecnología, y reordenada por relevancia mediante el reranker basado en LLM que se describe en el Capítulo V.

#### IV.3.2 Arquitectura del módulo RAG

El módulo RAG se organiza, al interior de la carpeta Scraping_module/src/, en siete proyectos de .NET 8 con responsabilidades claramente delimitadas. El proyecto InterviewSimulator.RAG.Core aloja las interfaces, los modelos del pipeline y la configuración tipada (RagPipelineSettings). El proyecto InterviewSimulator.RAG.Data contiene la entidad ProcessingStatus y el DbContext que permiten realizar el seguimiento del procesamiento. El proyecto InterviewSimulator.RAG.Processing concentra la lógica de limpieza HTML mediante la clase HtmlTextCleaner, el chunking inteligente mediante InterviewQuestionChunker para los pares pregunta-respuesta y RecursiveTextChunker para los documentos largos, así como el enriquecimiento de los metadatos previos a la vectorización. El proyecto InterviewSimulator.RAG.Embedding alberga el cliente para la generación de embeddings, que apunta a Ollama mediante el shim compatible con la API de OpenAI que el propio Ollama expone en el endpoint /v1. El proyecto InterviewSimulator.RAG.VectorStore expone el cliente HTTP para Qdrant, encapsulando las operaciones de upsert de puntos, la gestión de colecciones y el manejo de los payloads. El proyecto InterviewSimulator.RAG.Retrieval define el RetrievalService que el Motor IA del Prototipo III utiliza para realizar búsquedas semánticas. Finalmente, el proyecto InterviewSimulator.RAG.Worker contiene el BackgroundService que orquesta la ejecución completa del pipeline.

El Worker del pipeline RAG se ejecuta como un contenedor independiente, denominado rag-worker en docker-compose.yml, y forma parte del mismo perfil pipeline al que pertenece el Worker de scraping. Esto significa que no se inicia automáticamente con el resto del sistema, sino que debe lanzarse explícitamente con el comando `docker compose --profile pipeline up rag-worker`. Habitualmente se lanza después de que scraping-worker haya terminado de poblar las tablas ScrapedQuestions y ScrapedDocuments, con el fin de procesar el corpus recién actualizado.

#### IV.3.3 Pipeline de procesamiento

Por cada pregunta o documento sin procesar que se encuentre en SQL Server, el pipeline ejecuta de manera secuencial los siguientes pasos: limpieza del HTML para obtener únicamente el contenido textual, segmentación del contenido en chunks coherentes mediante el chunker apropiado según el tipo de registro, enriquecimiento de metadatos para que el payload final en Qdrant contenga toda la información necesaria para los filtros del Motor IA, generación del embedding mediante una llamada al modelo nomic-embed-text servido por Ollama, y persistencia del vector resultante junto con su payload en la colección interview_questions de Qdrant.

#### IV.3.4 Modelo de embeddings: nomic-embed-text

Para la generación de embeddings se eligió el modelo nomic-embed-text por cinco razones principales. En primer lugar, se trata de un modelo de código abierto que puede ejecutarse localmente sin necesidad de depender de APIs comerciales, lo cual está alineado con el requisito de privacidad de datos del proyecto. En segundo lugar, produce embeddings de setecientas sesenta y ocho dimensiones, lo que constituye un compromiso razonable entre expresividad semántica y footprint en memoria y disco. En tercer lugar, soporta múltiples idiomas, incluyendo de manera nativa el español, condición indispensable dado que el corpus contiene contenido tanto en español como en inglés. En cuarto lugar, se sirve a través del mismo servidor Ollama que aloja el modelo de chat utilizado en el Prototipo III, sin necesidad de levantar un servicio adicional. En quinto lugar, es accesible mediante un endpoint compatible con la API de OpenAI (concretamente /v1/embeddings), lo que permite emplear el SDK oficial de OpenAI para .NET sin modificación alguna.

#### IV.3.5 Vector database: Qdrant

Como base de datos vectorial se seleccionó Qdrant, debido a un conjunto de propiedades que se alinean con las restricciones del proyecto. En primer lugar, se despliega como contenedor Docker, lo cual mantiene la coherencia con el resto del stack del sistema. En segundo lugar, expone tanto una API REST como una API gRPC, ambas fáciles de consumir desde .NET. En tercer lugar, ofrece soporte nativo para filtros estructurados sobre el payload (cláusulas must, should y must_not), lo cual resulta crítico para las consultas del Motor IA que filtran simultáneamente por categoría, dificultad y tecnología. En cuarto lugar, dispone de un dashboard web accesible en http://localhost:6333/dashboard que facilita la inspección manual de la colección durante el desarrollo. Finalmente, su persistencia se materializa mediante un bind mount al directorio local ./data/qdrant/, lo cual permite migrar la colección entre máquinas con solo copiar dicho directorio.

La colección interview_questions, que es la única colección utilizada en el proyecto, se configura con un nombre interno de "interview_questions", vectores de setecientas sesenta y ocho dimensiones, métrica de similitud cosine, una cantidad actual de veintinueve mil trescientos setenta y un puntos y un tamaño aproximado en disco de seiscientos cuarenta megabytes. La estructura del payload de cada punto contiene los campos text (texto completo del fragmento), question_text (texto de la pregunta cuando aplica), category, difficulty_level, technology, tags y source_name, los cuales permiten al Motor IA construir filtros precisos sobre la colección.

#### IV.3.6 Configuración del pipeline

El comportamiento del pipeline se gobierna desde la sección RagPipeline del archivo appsettings.json. Los parámetros principales son ChunkSizeTargetTokens, que define el tamaño objetivo de cada chunk en tokens y cuyo valor por defecto es de setecientos cincuenta; ChunkOverlapTokens, que define el solapamiento entre chunks consecutivos para preservar contexto en las fronteras y cuyo valor por defecto es de cien; BatchSize, que define el número de embeddings a generar por lote y cuyo valor por defecto es de treinta y dos; SimilarityThreshold, que define el umbral de similitud para detectar duplicados semánticos y cuyo valor por defecto es de cero coma ochenta y cinco; EmbeddingModel, que indica el modelo de embeddings a utilizar y cuyo valor por defecto es nomic-embed-text; y QdrantCollectionName, que indica el nombre de la colección destino y cuyo valor por defecto es interview_questions.

#### IV.3.7 Resiliencia

El pipeline implementa varios mecanismos para tolerar los fallos transitorios que pueden ocurrir durante una ejecución prolongada sobre miles de registros. La biblioteca Polly se utiliza para definir políticas de reintento sobre las llamadas HTTP tanto a Ollama (para la generación de embeddings) como a Qdrant (para el upsert de puntos), con backoff exponencial y hasta tres reintentos por llamada. Asimismo, se incorpora un circuit breaker que abre el circuito tras cinco fallos consecutivos dentro de una ventana de treinta segundos, evitando con ello saturar servicios que se encuentran degradados. El seguimiento por pregunta y por documento se realiza mediante la tabla ProcessingStatuses, donde cada registro tiene un estado (Pending, Processing, Completed o Failed) y un campo ErrorMessage. Si el pipeline se interrumpe por cualquier razón, al reiniciarse continúa procesando únicamente los registros que se encuentran en estado Pending o Failed, lo cual permite reanudar trabajos largos sin perder lo ya procesado. Finalmente, la operación de upsert sobre Qdrant es naturalmente idempotente: un upsert con el mismo identificador actualiza el punto existente, lo cual permite reprocesar sin generar duplicados.

#### IV.3.8 Resultado del pipeline

Tras la ejecución completa del pipeline sobre el corpus disponible, se obtuvieron los siguientes resultados consolidados. El total de vectores almacenados en Qdrant ascendió a veintinueve mil trescientos setenta y uno, distribuidos en cuarenta y siete tecnologías únicas detectadas durante la indexación, provenientes de más de treinta fuentes web del catálogo. El tamaño de la colección en disco se ubicó en aproximadamente seiscientos cuarenta megabytes. La cobertura por nivel comprende Junior, Mid y Senior, con un énfasis natural en los niveles Junior y Mid por la mayor disponibilidad de material en las fuentes consultadas. Adicionalmente, se cuenta con un banco semilla de cincuenta preguntas conductuales cargadas mediante el script init-all-databases.sql, las cuales se mantienen separadas del pipeline RAG y se persisten en la tabla BehavioralQuestions sobre SQL Server. Esta colección constituye la fuente única de contexto técnico que consume el Motor IA del Prototipo III a través del servicio QdrantSearchClient y del reranker basado en LLM, ambos descritos en el Capítulo V que se presenta a continuación.

---

## Capítulo V: Prototipo III Motor IA

En este capítulo se describe el análisis, diseño, implementación, pruebas y validación empírica del tercer prototipo del cronograma, el cual constituye el núcleo conversacional del sistema y culmina la integración de los dos prototipos anteriores. Sobre la base del Prototipo I, que aportó la gestión de usuarios, la autenticación y la persistencia general del sistema, y del Prototipo II, que produjo el corpus técnico vectorizado en Qdrant junto con el banco de preguntas conductuales en SQL Server, se introduce ahora un Motor IA que orquesta entrevistas dinámicas en tiempo real, sustituye el flujo estático de quince preguntas de opción múltiple por una conversación adaptativa con un modelo de lenguaje a gran escala ejecutado de forma local, y produce una evaluación estructurada al término de cada sesión.

A diferencia de los dos prototipos previos, donde el desafío central residía en la correcta implementación de funcionalidades bien conocidas (gestión de usuarios y extracción de datos), el Prototipo III enfrentó el reto adicional de adaptar el comportamiento del modelo de lenguaje al rol de entrevistador, lo cual requirió un conjunto de decisiones empíricas que se describen al final del capítulo. Las próximas secciones detallan los requisitos cubiertos por este prototipo, las decisiones de diseño tomadas durante su construcción, la arquitectura de los componentes que lo integran, la batería de pruebas automatizadas con la que se valida su correcto funcionamiento y la validación empírica que respalda las decisiones más relevantes.

### V.1 Reglas de Negocio

El Motor IA opera bajo un conjunto de reglas que se validaron durante el desarrollo y que dan forma al comportamiento del sistema en cada interacción con el usuario.

En primer lugar, cada entrevista se materializa como una sola sesión activa con un identificador único de tipo GUID, almacenado en el campo Id de la entidad InterviewSession. La sesión se compone de mensajes ordenados, cuyo orden de aparición se persiste en el campo Orden de la entidad InterviewMessage. El estado de la sesión transita por dos valores principales, EnCurso y Finalizada, sin estados intermedios visibles al usuario.

En segundo lugar, toda entrevista se estructura siempre en doce turnos del entrevistador: una apertura conversacional que sirve para distender el inicio de la conversación, cinco preguntas conductuales consecutivas, cinco preguntas técnicas consecutivas y un cierre con marcador explícito. La estructura es determinista del lado del servidor, conforme al diseño que se describe en la sección V.2.5, lo cual garantiza que todas las entrevistas cubran el mismo número de temas y mantengan una experiencia homogénea entre usuarios.

En tercer lugar, el sistema utiliza como única fuente de verdad de las preguntas conductuales la tabla BehavioralQuestions, que contiene noventa registros en su versión actual. Cada entrevista realiza un muestreo aleatorio estratificado de cinco preguntas, garantizando diversidad de competencias y variabilidad entre sesiones distintas. Cabe aclarar que el modelo de lenguaje no genera preguntas conductuales por su cuenta: estas se inyectan al prompt y se fuerzan turno a turno desde el servidor, con el fin de evitar que la variabilidad propia del modelo afecte la consistencia evaluativa del sistema.

En cuarto lugar, el contexto técnico de cada entrevista proviene exclusivamente de la colección interview_questions de Qdrant, descrita en el Capítulo IV. Esta colección contiene veintinueve mil trescientos setenta y un vectores de setecientas sesenta y ocho dimensiones generados mediante el modelo nomic-embed-text. Las consultas hacia esta colección se filtran por el nivel del candidato y por las tecnologías que el usuario haya seleccionado, se aleatoriza el pool de candidatos resultante y posteriormente se reordena por relevancia mediante un reranker semántico basado en el propio modelo de lenguaje.

En quinto lugar, la evaluación de la entrevista se produce al final y no por turno. El sistema deliberadamente no muestra puntuaciones intermedias durante la conversación. La evaluación se genera únicamente al invocar EndInterviewAsync y su resultado se persiste como un objeto JSON estructurado en el campo EvaluacionJson de la sesión.

En sexto lugar, el sistema mantiene la confidencialidad de su lógica interna frente al candidato. El system prompt y las directrices internas del entrevistador (la agenda de turnos, el reranker, los criterios de evaluación) son confidenciales y nunca se filtran al usuario. El propio system prompt incluye instrucciones explícitas para impedir que el modelo mencione su lógica interna durante la conversación.

Finalmente, toda llamada al servicio de inferencia se ejecuta con una estrategia de tres reintentos escalonados. Si los tres reintentos fallan, el mensaje del candidato se elimina del historial para permitir un reintento limpio sin generar registros duplicados. Este mecanismo se describe en detalle en la sección V.3.5.

#### V.1.2 Requerimientos del sistema

##### Requerimientos funcionales

**ID: RFM-1**
**Requerimiento específico:** Configuración de la entrevista mediante perfil, nivel y tecnologías.
**Descripción:** El sistema debe permitir al usuario iniciar una entrevista seleccionando un perfil IT del catálogo (Backend Developer, Frontend Developer, DevOps Engineer, entre otros), un nivel de seniority (Junior, Mid o Senior) y un subconjunto de tecnologías del stack asociado al perfil. La elección debe persistirse en la sesión y debe condicionar la recuperación de preguntas desde la base vectorial.

**ID: RFM-2**
**Requerimiento específico:** Construcción dinámica del system prompt.
**Descripción:** El sistema debe construir dinámicamente el system prompt que se envía al modelo de lenguaje, agregando el rol del entrevistador, el nivel objetivo, el perfil del candidato, el contexto técnico recuperado del RAG (diez fragmentos rerankeados), el material de referencia (cinco documentos adicionales) y la agenda conductual (cinco preguntas sorteadas de la base de datos). Esta construcción debe realizarse antes de la apertura de la conversación con el modelo.

**ID: RFM-3**
**Requerimiento específico:** Cobertura garantizada de los temas conductuales.
**Descripción:** El sistema debe garantizar que cada entrevista cubra los cinco temas conductuales sorteados, mediante una agenda controlada del lado del servidor que inyecta instrucciones forzadas turno a turno. Esto evita que el modelo de lenguaje omita preguntas conductuales o las repita por su cuenta.

**ID: RFM-4**
**Requerimiento específico:** Cobertura mínima de preguntas técnicas distintas.
**Descripción:** El sistema debe garantizar que cada entrevista incluya al menos cinco preguntas técnicas sobre temas distintos, mediante instrucciones explícitas al modelo de lenguaje que prohíben la repetición temática durante el bloque técnico.

**ID: RFM-5**
**Requerimiento específico:** Persistencia de la conversación.
**Descripción:** El sistema debe persistir cada turno de la conversación con su rol (sistema, candidato o entrevistador), su contenido, su orden y su timestamp, en la tabla InterviewMessages.

**ID: RFM-6**
**Requerimiento específico:** Detección de cierre de la entrevista.
**Descripción:** El sistema debe detectar el cierre de la entrevista mediante tres mecanismos complementarios: la presencia de un marcador explícito [FIN_ENTREVISTA] capturado con una expresión regular tolerante a variantes, la detección automática de despedidas naturales mediante una heurística (LooksLikeFarewell), y la acción manual del usuario desde la interfaz mediante un botón Finalizar entrevista.

**ID: RFM-7**
**Requerimiento específico:** Generación de la evaluación final.
**Descripción:** El sistema debe generar una evaluación final estructurada al concluir la entrevista, que contenga una puntuación general en el rango cero a cien, una puntuación por competencia en el rango uno a cinco, fortalezas, áreas de mejora y una recomendación final (Apto, Con reservas o No apto). Esta evaluación se construye a partir del historial completo de la conversación.

**ID: RFM-8**
**Requerimiento específico:** Idempotencia al solicitar la evaluación.
**Descripción:** El sistema debe ser idempotente al solicitar la evaluación de una sesión ya finalizada, devolviendo la evaluación previamente persistida sin reprocesar. Esto evita inconsistencias derivadas de reintentos del frontend y previene el gasto innecesario de recursos de inferencia.

**ID: RFM-9**
**Requerimiento específico:** Publicación de eventos de dominio.
**Descripción:** El sistema debe publicar eventos de dominio (EntrevistaIniciada, RespuestaRecibida, SesionFinalizada) a un bus de mensajes (RabbitMQ) para su consumo por parte de futuros prototipos. Si RabbitMQ no se encuentra disponible, el sistema debe degradar elegantemente, persistiendo la sesión y permitiendo continuar el flujo principal sin romperlo.

##### Requerimientos no funcionales

**ID: RNFM-1**
**Requerimiento específico:** Latencia por turno.
**Descripción:** La latencia por turno del entrevistador debe mantenerse en un rango aceptable para no romper la sensación de conversación, con un objetivo entre dos y cinco segundos sobre una GPU NVIDIA con al menos ocho gigabytes de VRAM. Latencias mayores deben tratarse como una degradación tolerable, pero no esperada, y deben investigarse durante el desarrollo.

**ID: RNFM-2**
**Requerimiento específico:** Operación local sin dependencia de APIs comerciales.
**Descripción:** El sistema debe operar localmente sin depender de APIs comerciales de inferencia tales como OpenAI o Anthropic, tanto por consideraciones de privacidad de los datos del candidato como por independencia respecto a servicios externos que puedan introducir costos recurrentes o caducar.

**ID: RNFM-3**
**Requerimiento específico:** Intercambiabilidad del modelo.
**Descripción:** El modelo de lenguaje debe ser intercambiable mediante una variable de entorno, sin necesidad de recompilar la aplicación, con el fin de facilitar la experimentación con distintos modelos de código abierto a lo largo del desarrollo.

**ID: RNFM-4**
**Requerimiento específico:** Ventana de contexto adecuada.
**Descripción:** La ventana de contexto del modelo debe permitir prompts de aproximadamente ocho mil tokens más un historial de hasta doce turnos sin que se produzca truncado silencioso. Este requisito es indispensable para que el modelo conserve las reglas del system prompt durante toda la entrevista.

**ID: RNFM-5**
**Requerimiento específico:** Tolerancia a fallos del modelo.
**Descripción:** El sistema debe ser tolerante a respuestas vacías o malformadas del modelo, así como a interrupciones temporales del servicio Ollama, mediante una estrategia de reintentos escalonados y mecanismos de fallback que eviten que un fallo aislado interrumpa la entrevista.

#### V.1.3 Modificaciones a los prototipos anteriores

La integración del Prototipo III modifica el comportamiento de los prototipos previos sin romper su contrato externo, manteniéndose la compatibilidad con el frontend y con las pantallas administrativas ya construidas.

##### V.1.3.1 Modificación al Prototipo I (Entrevista básica)

El flujo de entrevista del usuario regular, que en el Prototipo I consistía en responder quince preguntas estáticas de opción múltiple, fue reemplazado por la conversación dinámica con el modelo de lenguaje. El módulo legacy de las quince preguntas estáticas, conformado por QuestionsController.cs y QuestionBank.cs, permanece presente en el código por razones de compatibilidad histórica, pero ya no es invocado por el frontend. Las nuevas pantallas InterviewSetup, InterviewChat, InterviewResults e InterviewHistory dirigen al usuario al endpoint POST /api/interviews/configure, que orquesta el flujo conversacional descrito en este capítulo.

Lo que se conserva íntegro del Prototipo I es toda la gestión de usuarios y de autenticación: los roles, el registro, el inicio de sesión, la rotación de refresh tokens, el cifrado de contraseñas con BCrypt, el bloqueo de cuentas por intentos fallidos y la auditoría. El esquema de la base UsersDB también se conserva, agregándole únicamente las tablas InterviewSessions e InterviewMessages necesarias para persistir las conversaciones del nuevo flujo, así como las tablas del catálogo de perfiles IT (ITArea, ITProfile, Technology, ProfileTechnology, ProfileLevel y ProfileCertification).

##### V.1.3.2 Modificación al Prototipo II (Web Scraping y RAG)

El pipeline de scraping y procesamiento RAG opera sin modificaciones estructurales. Su salida, que es la colección interview_questions en Qdrant, pasa ahora a ser consumida directamente por el Motor IA a través del servicio QdrantSearchClient y del reranker LlmReranker. La integración es estrictamente unidireccional: el Motor IA solo lee de Qdrant, nunca escribe en él ni dispara la ejecución del scraping. De este modo, las dos partes del sistema permanecen desacopladas y pueden evolucionar de manera independiente.

Adicionalmente, se incorpora una capa conductual que no estaba contemplada en el Prototipo II: la tabla BehavioralQuestions, que se carga mediante el script init-all-databases.sql con un seed inicial de cincuenta preguntas. Esta tabla complementa el corpus técnico de Qdrant con preguntas conductuales que el sistema controla de manera explícita para garantizar consistencia evaluativa entre entrevistas.

### V.2 Diseño

#### V.2.1 Arquitectura del Motor IA

El Motor IA se implementa como un conjunto de servicios alojados dentro de la API interview-api (ASP.NET Core 8), orquestados por la clase principal InterviewService. La interacción con los servicios externos (el servidor de inferencia Ollama, la base vectorial Qdrant, SQL Server y RabbitMQ) se realiza siempre mediante clientes especializados que se registran y resuelven por inyección de dependencias, de modo que el orquestador no acopla su lógica a las implementaciones concretas.

#### V.2.2 Patrones de diseño aplicados

En la construcción del Motor IA se aplicaron varios patrones de diseño con el propósito de mantener la mantenibilidad del código y favorecer la posibilidad de evolución futura sin reescribir el orquestador.

El patrón Service Layer se aplica a InterviewService, que encapsula toda la lógica de orquestación de la entrevista. Los Controllers de la API simplemente delegan en este servicio sin contener lógica de negocio propia. El patrón Dependency Injection se aplica al registro de todos los clientes (IOllamaClient, IQdrantSearchClient, IBehavioralQuestionProvider, IChunkReranker e IInterviewSessionStore) en el archivo ServiceExtensions.cs, donde se resuelven por interfaz. El patrón Repository se aplica a InterviewSessionStore, que abstrae la persistencia de sesiones y mensajes detrás de la interfaz IInterviewSessionStore. El patrón Strategy se aplica al reranker mediante la interfaz IChunkReranker, que actualmente cuenta con una implementación basada en LLM (LlmReranker) y que podría reemplazarse por un cross-encoder o por una estrategia distinta sin tocar el orquestador.

El patrón Retry con degradación se aplica en SendMessageAsync, donde la llamada al servicio de inferencia se ejecuta hasta tres veces con estrategias diferentes en cada intento, en lugar de tres intentos idénticos. El patrón Null Object se materializa en NullPublishEndpoint, que reemplaza al bus MassTransit cuando RabbitMQ no está disponible, permitiendo que el código del orquestador siga llamando a Publish sin verificar previamente la disponibilidad del bus. El patrón Idempotencia se manifiesta en EndInterviewAsync, que detecta las sesiones ya finalizadas y devuelve la evaluación existente sin reprocesarla. Por último, la construcción del system prompt se realiza siguiendo un esquema de Pipeline filtering, anexando de forma secuencial los bloques de perfil, preguntas cruzadas, contexto técnico, material de referencia y temas conductuales.

#### V.2.3 Diseño de la integración con Qdrant

Cuando el usuario inicia una entrevista, el sistema construye el contexto técnico del system prompt en cuatro etapas sucesivas. En la primera etapa se invoca el método QdrantSearchClient.SearchAsync con filtros must (categoría igual a Technical y dificultad igual al nivel del candidato) y filtros should (al menos una de las tecnologías seleccionadas por el usuario). Esto se traduce internamente en un filtro OR sobre las tecnologías. Se solicita a Qdrant un pool de topK por PoolMultiplier puntos, lo cual por defecto significa cuarenta candidatos (diez por cuatro).

En la segunda etapa, los puntos devueltos por Qdrant se barajan mediante Random.Shared.Next y se truncan al pool de cuarenta candidatos. Esta aleatorización es deliberada y garantiza la variedad entre entrevistas con los mismos filtros: sin ella, Qdrant devolvería siempre los mismos puntos en el mismo orden y dos entrevistas consecutivas con la misma configuración recibirían exactamente el mismo contexto.

En la tercera etapa interviene el servicio LlmReranker, que llama al modelo de lenguaje con un prompt construido a partir de una consulta sintética que incorpora el perfil, el nivel y el stack del candidato, junto con los cuarenta candidatos truncados a trescientos caracteres cada uno. El modelo se ejecuta con temperatura cero (búsqueda determinista) y devuelve un arreglo JSON con los índices de los diez fragmentos más relevantes. En caso de que el modelo falle o devuelva un JSON inválido, el reranker degrada elegantemente y se queda con los primeros diez del pool barajado original.

En la cuarta etapa, los diez fragmentos rerankeados se insertan en el system prompt bajo el bloque CONTEXTO TÉCNICO, junto con un bloque adicional denominado MATERIAL DE REFERENCIA que contiene cinco documentos distintos extraídos del corpus para servir como referencia interna del entrevistador, y un tercer bloque denominado TEMAS CONDUCTUALES PARA ESTA ENTREVISTA que contiene las cinco preguntas conductuales sorteadas.

#### V.2.4 Diseño de la integración con Ollama

El cliente OllamaClient encapsula toda la comunicación con el servidor de inferencia. La configuración del cliente se centraliza en la clase OllamaOptions, cuyos campos son todos opcionales para permitir overrides parciales por variable de entorno o por llamada. El modelo por defecto es Qwen 2.5 en su variante de siete mil millones de parámetros (qwen2.5:7b), seleccionable mediante la variable de entorno OLLAMA_CHAT_MODEL. La temperatura por defecto se ajusta según el caso de uso: cero coma siete para el chat conversacional, cero coma tres para la evaluación final y cero coma cero para el reranker. El parámetro num_predict, que controla la longitud máxima de la respuesta generada, toma valores de mil veinticuatro tokens para el chat, dos mil cuarenta y ocho para la evaluación y quinientos doce para el reranker. La ventana de contexto (num_ctx) se fija en dieciséis mil trescientos ochenta y cuatro tokens, configurable mediante OLLAMA_NUM_CTX. El timeout HTTP del cliente se establece en ciento veinte segundos, suficiente para absorber el arranque en frío de Ollama tras un reinicio del contenedor.

El cliente expone adicionalmente las métricas prompt_eval_count, eval_count y done_reason como parte del logging, las cuales resultan útiles para diagnosticar truncado silencioso del prompt y comportamientos anómalos del modelo.

#### V.2.5 Estructura conversacional de la entrevista

La estructura de la entrevista se define en InterviewService.cs mediante tres constantes estáticas. El diccionario ForcedBehavioralSchedule asocia cada turno del bloque conductual con el índice de la pregunta que debe formularse, sorteada previamente desde la tabla BehavioralQuestions. El conjunto ForcedTechnicalTurns enumera los turnos correspondientes al bloque técnico, durante los cuales el modelo selecciona preguntas del pool rerankeado bajo la instrucción explícita de no repetir temas. Por último, la constante TurnoCierreObligatorio fija el turno final, en el cual el sistema espera la emisión del marcador [FIN_ENTREVISTA].

La asignación resultante turno a turno se describe a continuación. El primer turno corresponde a la apertura, donde el entrevistador se presenta y plantea una pregunta inicial de warm-up sobre la experiencia del candidato con la tecnología seleccionada. Los turnos del segundo al sexto corresponden al bloque conductual: cada uno de ellos formula una de las cinco preguntas conductuales sorteadas, en el orden en que fueron persistidas en el contexto. Los turnos del séptimo al undécimo corresponden al bloque técnico: en cada uno, el modelo elige una pregunta del pool de diez fragmentos rerankeados, con la única restricción de no repetir temas ya abordados en turnos anteriores. Finalmente, el décimo segundo turno corresponde al cierre, en el cual el entrevistador se despide cordialmente y emite el marcador [FIN_ENTREVISTA] que indica al frontend que la entrevista ha concluido. El total resultante es de doce turnos del entrevistador, equivalentes a una apertura, diez preguntas de contenido (cinco conductuales más cinco técnicas) y un cierre.

Para los turnos del bloque conductual se inyecta el texto literal de la pregunta sorteada (campo QuestionText), de modo que las cinco conductuales seleccionadas se cubran siempre exactamente como fueron persistidas. Para los turnos del bloque técnico se instruye al modelo a escoger del pool disponible bajo la restricción de no repetir tema. En el turno doce se inyecta una directiva imperativa de cierre que obliga al modelo a despedirse y emitir el marcador.

#### V.2.6 Diseño del sistema de evaluación

La evaluación de la entrevista se realiza al final, mediante el método EndInterviewAsync. Este método construye un prompt de evaluación que incorpora la totalidad del historial de la conversación y lo envía al modelo con una temperatura de cero coma tres y un MaxTokens de dos mil cuarenta y ocho, valores conservadores que favorecen una salida JSON estable. El prompt instruye al modelo a actuar como evaluador experto y a devolver exclusivamente un objeto JSON con la estructura definida por InterviewEvaluationDto, la cual contiene los campos puntuacionGeneral (entero entre cero y cien), nivelEvaluado (Junior, Mid, Senior o N/A), competencias (lista de objetos con nombre, puntuación entre uno y cinco, y justificación), resumenGeneral (cadena), fortalezas (lista de cadenas), areasDeMejora (lista de cadenas) y recomendacion (Apto, Con reservas o No apto).

El parser de la respuesta tiene hasta tres reintentos para obtener un JSON válido. Si la respuesta del modelo viene envuelta en bloques de Markdown (lo cual ocurre con cierta frecuencia), un helper interno extrae el contenido entre la primera llave de apertura y la última llave de cierre y reintenta el parseo. Si los tres reintentos fallan, se construye una evaluación de respaldo con puntuacionGeneral igual a cero, nivelEvaluado igual a "N/A" y recomendacion igual a "Con reservas", de modo que el flujo nunca se rompa frente al usuario.

Cabe aclarar que el método STAR (Situación, Tarea, Acción, Resultado) se incluye dentro del system prompt como guía cualitativa para la evaluación de las preguntas conductuales, y no como un cálculo automatizado. El modelo revisa si el candidato estructuró cada respuesta conductual en el formato STAR y refleja esa observación en la justificación de las competencias relevantes, tales como Comunicación o Liderazgo y trabajo en equipo. Cuando el candidato no estructura su respuesta en formato STAR, es el entrevistador (no el evaluador) quien lo guía durante la conversación con preguntas como "¿cuál fue la situación específica?".

### V.3 Implementación

#### V.3.1 Selección y configuración del modelo LLM

El sistema utiliza Qwen 2.5 7B como modelo de chat por defecto, servido mediante Ollama, el cual se ejecuta como contenedor con paso de la GPU NVIDIA a través de nvidia-container-toolkit. La configuración del archivo docker-compose.yml asigna al contenedor todos los dispositivos NVIDIA disponibles con la capacidad gpu. El modelo se descarga en el primer arranque mediante un servicio one-shot denominado ollama-pull, el cual ejecuta los comandos `ollama pull ${OLLAMA_CHAT_MODEL}` y `ollama pull nomic-embed-text`. Una vez descargado, el modelo queda persistido en el volumen ollama_data y sobrevive a los reinicios del contenedor.

#### V.3.2 LlmReranker (Reranking semántico)

El reranker LlmReranker es un componente que reordena los candidatos provenientes de Qdrant antes de su inyección al system prompt. Su algoritmo consta de cinco pasos. En el primer paso construye una consulta sintética con la forma "Entrevista técnica para {profile} nivel {nivel}. Stack: {techs}. Enfocar en preguntas y conceptos clave." En el segundo paso lista los cuarenta candidatos numerados, cada uno truncado a trescientos caracteres para acotar el tamaño del prompt. En el tercer paso llama al modelo de lenguaje con un prompt que solicita ordenar los candidatos por relevancia y devolver únicamente un arreglo JSON con los índices, por ejemplo "[12, 7, 3, 18, 1, 25, 9, 14, 6, 22]". En el cuarto paso toma los primeros diez índices del arreglo y los traduce a los QdrantSearchResult correspondientes. En el quinto paso, en caso de error o de JSON malformado, degrada graciosamente devolviendo los primeros diez candidatos del pool barajado original.

La temperatura del reranker se fija en cero punto cero para favorecer el determinismo en la salida. El costo adicional es de una llamada extra a Ollama por entrevista, aproximadamente entre cinco y diez segundos, lo cual resulta aceptable dado el beneficio obtenido en la calidad del contexto.

#### V.3.3 BehavioralQuestionProvider (Muestreo conductual)

El servicio BehavioralQuestionProvider, mediante su método GetRandomQuestionsAsync, implementa un muestreo aleatorio estratificado para producir las cinco preguntas conductuales de cada entrevista. El proceso consiste en filtrar la tabla BehavioralQuestions por los campos IsActive igual a verdadero y Difficulty igual al nivel solicitado (Junior, Mid o Senior); agrupar las preguntas resultantes por la columna Category (Conflicto interpersonal, Trabajo en equipo, Adaptabilidad, Liderazgo, Manejo de presión, Aprendizaje rápido, entre otras); seleccionar una categoría suficientemente rica en preguntas con el nivel solicitado; tomar de ella las preguntas necesarias mediante EF.Functions.Random; mezclar el resultado con Random.Shared.Next; y cargar los criterios de evaluación y las red flags asociadas mediante Include.

El servicio garantiza diversidad de competencias y aleatoriedad real entre entrevistas. Cuando ninguna categoría individual alcanza las cinco preguntas con el nivel solicitado (situación que ocurre con cierta frecuencia en el nivel Senior), el servicio toma la categoría más rica disponible y completa el faltante con preguntas de otras categorías del mismo nivel. Las cinco preguntas resultantes se persisten en el campo ContextoRecuperado de la sesión, como parte del documento JSON que el orquestador conserva, y se utilizan tanto para alimentar el system prompt inicial como para forzar las preguntas turno a turno en los turnos del segundo al sexto.

#### V.3.4 InterviewService.ConfigureInterviewAsync

Este método es el encargado de orquestar el inicio de una entrevista y su flujo se compone de diez pasos. En el primer paso valida el request, verificando que el nivel sea uno de los valores admitidos, que el tipo de entrevista sea válido y que el perfil seleccionado exista en el catálogo. En el segundo paso carga el catálogo desde el servicio IProfileService mediante el método LoadForInterviewAsync, que devuelve el perfil con sus tecnologías validadas. En el tercer paso recupera el contexto técnico desde Qdrant aplicando el filtrado y reranking descritos previamente, obteniendo finalmente diez fragmentos relevantes. En el cuarto paso recupera el contexto conductual desde SQL Server mediante el BehavioralQuestionProvider, obteniendo las cinco preguntas estratificadas. En el quinto paso construye el system prompt mediante BuildSystemPromptForProfile, anexando los bloques de perfil, contexto técnico, material de referencia y temas conductuales. En el sexto paso crea la sesión y la persiste con sus tecnologías asociadas dentro de una transacción retriable, envuelta mediante CreateExecutionStrategy.ExecuteAsync para mantener la compatibilidad con la opción EnableRetryOnFailure de Entity Framework. En el séptimo paso persiste el system prompt como mensaje de orden cero, lo cual permite reconstruir la conversación exactamente como la vio el modelo en caso de necesitar auditarla. En el octavo paso invoca al cliente Ollama con la lista de mensajes formada por el system prompt y un mensaje sintético del usuario, generando así la apertura T1 de la entrevista. Cabe aclarar que este mensaje sintético del usuario, con texto "Hola, estoy listo/a para empezar la entrevista.", no se persiste: su único propósito es orientar al modelo en su primera generación para evitar que colapse al modo "asistente genérico" y conteste con frases como "¿En qué puedo ayudarte hoy?". En el noveno paso persiste la respuesta del entrevistador como mensaje de orden uno. Finalmente, en el décimo paso audita la operación, publica el evento EntrevistaIniciada al bus y devuelve al frontend el DTO de la sesión junto con el primer mensaje.

#### V.3.5 InterviewService.SendMessageAsync (con schedule y retry)

Este método procesa cada turno de la conversación tras la apertura y se compone de las siguientes operaciones. En primer lugar, valida la sesión (que exista, que pertenezca al usuario solicitante y que se encuentre en estado EnCurso) y persiste el mensaje del candidato. A continuación construye la lista de mensajes para Ollama, formada por el system prompt, el historial completo de la conversación y el mensaje actual del candidato. Posteriormente calcula el número del próximo turno del entrevistador a partir del conteo de turnos previos y, según ese valor, inyecta o no una directiva forzada. Si el próximo turno se encuentra en el diccionario ForcedBehavioralSchedule, anexa al final del system prompt una instrucción que indica al modelo el texto literal de la conductual a cubrir. Si el próximo turno se encuentra en ForcedTechnicalTurns, anexa una instrucción para que el modelo formule una pregunta técnica sobre un tema nuevo respecto a los ya cubiertos. Si el próximo turno es igual o mayor a TurnoCierreObligatorio, anexa una directiva imperativa de cierre con el marcador [FIN_ENTREVISTA].

Cabe destacar que la directiva forzada se anexa al final del contenido del system message principal, y no como un nuevo mensaje de rol system al final de la lista. Durante el desarrollo se observó empíricamente que un trailing system causa que Llama 3.1 emita EOS de manera inmediata (con eval_count igual a uno y done_reason igual a stop), produciendo respuesta vacía. El patrón de "system principal extendido" funciona consistentemente con Qwen 2.5 y con los demás modelos open source probados.

A continuación se invoca al cliente Ollama con una estrategia de retry escalonado de hasta tres intentos. El primer intento usa el input completo, con el system prompt extendido por la directiva forzada y el historial completo. El segundo intento usa el system prompt limpio (sin la directiva forzada), bajo la hipótesis de que la inyección haya podido confundir al modelo. El tercer intento usa el historial recortado a los últimos seis mensajes, bajo la hipótesis de que el contexto se haya desbordado. Si los tres intentos fallan o devuelven una respuesta vacía, el método elimina el mensaje del candidato previamente persistido mediante DeleteMessageByOrdenAsync, con el fin de permitir al usuario un reintento limpio sin generar duplicados, y devuelve al frontend un mensaje de error específico que pide reenviar la respuesta. Si por el contrario alguno de los intentos produce una respuesta válida, el método detecta el cierre de la entrevista mediante las tres capas descritas más adelante, persiste la respuesta del entrevistador y devuelve al frontend el DTO con la bandera EntrevistaFinalizada en verdadero cuando aplica, lo cual permite al frontend disparar automáticamente la evaluación final.

#### V.3.6 InterviewService.EndInterviewAsync (Evaluación final)

Este método se encarga de generar la evaluación final de la entrevista y opera de la siguiente manera. En primer lugar verifica la idempotencia: si la sesión ya se encuentra en estado Finalizada y tiene EvaluacionJson no nulo, devuelve la evaluación existente sin reprocesar. A continuación valida que exista al menos un mensaje del candidato, dado que no tiene sentido evaluar una entrevista vacía. Posteriormente construye el prompt de evaluación serializando el historial filtrado (sin los mensajes con rol system) y combinándolo con la plantilla system-evaluation.txt embebida en el proyecto. A continuación llama al cliente Ollama con temperatura cero coma tres, MaxTokens igual a dos mil cuarenta y ocho, y hasta tres reintentos para obtener un JSON válido. El parser intenta deserializar la respuesta directamente; si falla, extrae el contenido entre la primera llave de apertura y la última llave de cierre, lo cual tolera salidas envueltas en Markdown. Si los tres reintentos fallan, construye una evaluación de respaldo con puntuacionGeneral igual a cero y recomendacion igual a "Con reservas". Una vez obtenida la evaluación, ya sea válida o de respaldo, actualiza la sesión cambiando su Estado a Finalizada, registrando FechaFin y serializando la evaluación en EvaluacionJson. Finalmente audita la operación en AuditLogs, publica el evento SesionFinalizada al bus y devuelve el DTO al frontend para que muestre la pantalla de resultados.

#### V.3.7 Detección de cierre (3 capas)

El cierre de la entrevista se detecta mediante tres mecanismos en cascada, lo cual garantiza robustez ante las variaciones que el modelo de lenguaje puede presentar en su salida. En la primera capa se aplica una expresión regular tolerante que captura todas las variantes que el modelo tiende a generar para el marcador, tales como [FIN_ENTREVISTA], (Fin_Entrevista), \*\*FIN_ENTREVISTA\*\*, [Fin Entrevista], \*\*[FIN_ENTREVISTA]\*\*, "FIN_ENTREVISTA" e incluso simplemente FIN_ENTREVISTA sin delimitadores. La expresión utilizada es `[\[\(\*"']{0,3}\s*FIN[_\s]+ENTREVISTA\s*[\]\)\*"']{0,3}` con la opción IgnoreCase. Cuando el marcador se detecta, se elimina del texto antes de persistirlo, de modo que el candidato no lo vea en la interfaz.

En la segunda capa se aplica el auto-marker LooksLikeFarewell. Si la expresión regular de la primera capa no localiza el marcador, se evalúa si la respuesta contiene al menos dos señales típicas de despedida (de una lista de aproximadamente veinticinco patrones que incluye frases como "agradecerte por tu tiempo", "ha sido un placer", "hemos cubierto todo", "esta entrevista haya sido útil" o "te deseo éxito"), y simultáneamente se verifica que la última línea de la respuesta no termine en un signo de interrogación. Si ambas condiciones se cumplen, la sesión se marca como finalizada desde el servidor y se registra el evento en los logs.

En la tercera capa se ofrece al usuario una acción manual. El frontend siempre muestra un botón Finalizar entrevista que invoca directamente al método EndInterviewAsync. Esta capa resulta útil cuando el modelo no cierra naturalmente la entrevista o cuando el candidato decide terminar antes del turno final.

### V.4 Pruebas

Esta sección documenta el conjunto de pruebas automatizadas implementadas para validar el correcto funcionamiento del Motor IA, así como las pruebas que garantizan que la integración del Prototipo III no haya alterado el comportamiento esperado de los prototipos anteriores. Dado que el sistema sigue un modelo de prototipado evolutivo, las pruebas no se circunscriben únicamente al Motor IA, sino que se extienden hacia los componentes heredados del Prototipo I (gestión de usuarios y autenticación) y se complementan con la batería de pruebas que el Prototipo II contiene por su parte.

#### V.4.1 Marco y herramientas de prueba

El proyecto de pruebas Interview_Base.Tests está desarrollado sobre .NET 8 y reutiliza el mismo stack de herramientas que se documentó en el Capítulo III, ampliándolo con dos paquetes adicionales para soportar las nuevas pruebas. En particular, se hace uso de xUnit como framework principal de pruebas unitarias, FluentAssertions para escribir aserciones expresivas, Moq para generar dobles de prueba que aislen los componentes de sus dependencias externas, coverlet.collector para recopilar métricas de cobertura, Microsoft.NET.Test.Sdk como infraestructura de descubrimiento y ejecución, Microsoft.Extensions.Configuration para construir configuraciones en memoria que repliquen el entorno de producción, y Microsoft.Extensions.Logging.Abstractions para inyectar loggers nulos en los servicios bajo prueba. A estos paquetes ya existentes se sumaron Microsoft.EntityFrameworkCore.InMemory y Microsoft.EntityFrameworkCore.Sqlite, los cuales habilitan la posibilidad de ejecutar pruebas que dependan de Entity Framework Core sin necesidad de levantar una instancia real de SQL Server, así como MassTransit, requerido para satisfacer las dependencias del orquestador InterviewService durante las pruebas.

Cabe aclarar que la decisión de usar dobles de prueba (mocks) para todas las dependencias externas del Motor IA es deliberada. La ejecución del modelo de lenguaje, de la base vectorial Qdrant y de la base de datos SQL Server requiere contenedores activos cuya inicialización (carga del modelo en GPU, construcción del índice HNSW, esquemas de base de datos) puede tardar varios minutos. Si las pruebas dependieran de esos servicios reales, su ejecución sería frágil, lenta y dependiente del hardware del entorno. Mediante mocks, la batería completa de pruebas se ejecuta en aproximadamente dos segundos sobre cualquier máquina con el SDK de .NET 8 instalado, lo cual facilita su incorporación a un pipeline de integración continua y permite que cualquier integrante del equipo valide la consistencia del Motor IA antes de cada commit.

#### V.4.2 Estructura del proyecto de pruebas

El proyecto Interview_Base.Tests se organiza en carpetas que reflejan la arquitectura del proyecto principal, manteniendo la trazabilidad entre el código productivo y sus pruebas correspondientes. La carpeta Services aloja la mayor parte de las clases de prueba relacionadas con los servicios del Motor IA (InterviewServiceTests, LlmRerankerTests, BehavioralQuestionProviderTests, OllamaClientTests, QdrantSearchClientTests e InterviewConcurrencyTests), así como las clases de prueba heredadas del Prototipo I (AuthServiceTests y UserServiceTests). La carpeta Helpers contiene las pruebas de los ayudantes de seguridad (JwtHelperTests y PasswordHelperTests). La carpeta Validators agrupa las pruebas de los validadores de DTO de entrada (LoginRequestValidatorTests, RegisterRequestValidatorTests, ChangePasswordValidatorTests y UserCreateValidatorTests).

#### V.4.3 Pruebas del LlmReranker

El servicio LlmReranker es el componente que reordena los candidatos provenientes de Qdrant antes de su inyección al system prompt, tal como se describió en la sección V.3.2. Dado que se trata de un componente crítico del flujo y que debe degradarse elegantemente cuando el modelo falla, se le dedica una clase de prueba específica, LlmRerankerTests, que abarca tanto el funcionamiento normal como los caminos de fallo. A continuación se describe cada uno de los casos de prueba que conforman dicha clase.

| Caso de prueba | Escenario | Resultado esperado |
|---|---|---|
| Enabled_PorDefecto_DebeSerTrue | El reranker se construye sin configuración explícita | La propiedad Enabled retorna verdadero |
| Enabled_ConfigFalse_DebeSerFalse | La configuración Interview:Reranking:Enabled está en falso | La propiedad Enabled retorna falso y la llamada al modelo no se realiza |
| Rerank_Deshabilitado_DebeRetornarPrimerosTopK_SinLlamarLLM | Reranker deshabilitado con veinte candidatos | Devuelve los primeros cinco sin invocar al modelo |
| Rerank_CandidatosMenorOIgualTopK_DebeRetornarSinLlamarLLM | Cinco candidatos y se solicitan diez | Devuelve los cinco sin invocar al modelo |
| Rerank_RespuestaJsonValida_DebeReordenarYRetornarTopK | El modelo responde con un arreglo JSON válido de índices uno-indexados | El orden del resultado respeta los índices indicados, devolviendo los primeros topK |
| Rerank_RespuestaJsonInvalida_DebeRetornarOrdenOriginal | El modelo responde con texto libre sin formato JSON | El reranker degrada al orden original de Qdrant |
| Rerank_LlmTiraExcepcion_DebeDegradarseAOrdenOriginal | El modelo lanza una excepción HTTP | El reranker captura la excepción y devuelve el orden original |
| Rerank_IndicesFueraDeRango_DebeFiltrarYPaddearConOriginales | El modelo devuelve un arreglo con índices inválidos junto a válidos | Los índices fuera de rango se descartan y el resultado se completa con los candidatos no usados |
| Rerank_IndicesDuplicados_DebeDeduplicar | El modelo devuelve índices duplicados | Los duplicados se eliminan y el resultado se completa hasta cumplir topK distintos |
| Rerank_RespuestaJsonEnvueltaEnTexto_DebeExtraerArray | El modelo envuelve el arreglo en texto explicativo | El reranker extrae el arreglo mediante una expresión regular tolerante |
| Rerank_DebeUsarTemperaturaDeterministaCero | Se inspecciona la solicitud enviada al cliente Ollama | La temperatura es exactamente cero y la etapa se etiqueta como "rerank" |

#### V.4.4 Pruebas del BehavioralQuestionProvider

El proveedor de preguntas conductuales implementa la estrategia de muestreo estratificado descrita en la sección V.3.3. Dado que su comportamiento depende fundamentalmente de la base de datos, se decidió utilizar SQLite en modo memoria para ejercitar el código de Entity Framework Core. El proveedor InMemory de EF Core no se utilizó porque no traduce la función EF.Functions.Random, sobre la que se apoya la selección aleatoria del proveedor. A continuación se describen los casos cubiertos por la clase BehavioralQuestionProviderTests.

| Caso de prueba | Escenario | Resultado esperado |
|---|---|---|
| GetRandom_SinDatos_DebeRetornarListaVacia | Base vacía | Lista vacía sin excepciones |
| GetRandom_CategoriaConSuficientes_DebeRetornarTodosDeMismaCategoria | Diez preguntas Mid en la categoría Liderazgo | Las cinco preguntas devueltas pertenecen a Liderazgo |
| GetRandom_FiltraPorDificultad | Preguntas Junior y Senior mezcladas | Sólo se devuelven preguntas Junior |
| GetRandom_IgnoraInactivas | Dos inactivas y dos activas | Devuelve únicamente las dos activas |
| GetRandom_NingunaCategoriaAlcanza_DebeUsarFallbackOtrasCategorias | Ninguna categoría tiene cinco Senior | Se escoge la más rica y se completa con preguntas de otras categorías al mismo nivel |
| GetRandom_PideMasDeLasDisponiblesGlobalmente_DebeRetornarLoQueHaya | Sólo dos preguntas en total y se piden diez | Devuelve únicamente las dos existentes |
| GetAvailableCategories_DebeRetornarDistintasOrdenadasYSoloActivas | Mezcla de categorías activas e inactivas | Devuelve únicamente las categorías activas, ordenadas alfabéticamente y sin duplicados |
| GetRandom_VariasCategoriasRicas_DebeElegirSoloUna | Dos categorías ricas | Las cinco preguntas provienen todas de una sola categoría |

#### V.4.5 Pruebas del cliente Ollama

El cliente OllamaClient encapsula la comunicación HTTP con el servidor de inferencia. Sus pruebas utilizan un HttpMessageHandler simulado para capturar e inspeccionar las solicitudes que el cliente emite, sin necesidad de un servidor Ollama real en ejecución. La clase OllamaClientTests cubre los siguientes escenarios.

| Caso de prueba | Escenario | Resultado esperado |
|---|---|---|
| Generate_RespuestaValida_DebeRetornarContenido | Respuesta JSON válida con mensaje generado | El cliente devuelve el contenido del mensaje |
| Chat_RespuestaValida_DebeRetornarResultadoConMetricas | Respuesta válida con conteos de tokens | El resultado expone Content, PromptTokens, CompletionTokens, LatencyMs y Model |
| Chat_HttpError_DebeRetornarResultadoConError | Respuesta HTTP 500 del servidor | IsSuccess es falso, Error contiene mensaje y Content queda vacío |
| Chat_RespuestaConContenidoVacio_NoEsExitoso | Respuesta 200 OK pero con cuerpo vacío | IsSuccess es falso, sin excepción |
| Generate_DebeUsarModeloDeConfigCuandoRequestNoLoEspecifica | Modelo personalizado en config y request sin modelo | El cuerpo HTTP envía exactamente el modelo configurado |
| Chat_TemperaturaCero_NoDebeSerSobreescritaPorDefault | Se solicita explícitamente temperatura cero | El cuerpo HTTP envía temperature igual a cero y no se sobrescribe por la temperatura por defecto |
| IsAvailable_RespuestaOK_DebeRetornarTrue | Endpoint /api/tags responde 200 | IsAvailableAsync devuelve verdadero |
| IsAvailable_HttpError_DebeRetornarFalse | Endpoint /api/tags responde 503 | IsAvailableAsync devuelve falso |
| Chat_ExcepcionDeRed_DebeRetornarResultadoConError | Excepción HTTP en el envío | El cliente devuelve un resultado con error en lugar de propagar la excepción |

Cabe destacar que dos de las pruebas anteriores verifican la corrección de defectos históricos del cliente. La prueba Generate_DebeUsarModeloDeConfigCuandoRequestNoLoEspecifica garantiza que el valor configurado mediante variable de entorno sea efectivamente respetado, lo cual no ocurría en una versión previa del cliente debido a un valor literal por defecto en el campo Model que impedía que el operador de asignación condicional (??=) detectara el caso de "no especificado". La prueba Chat_TemperaturaCero_NoDebeSerSobreescritaPorDefault verifica que el valor de temperatura igual a cero (utilizado intencionalmente por el LlmReranker para favorecer el determinismo) no se trate como "no especificado" y sea preservado tal cual hasta llegar al servidor de inferencia.

#### V.4.6 Pruebas del QdrantSearchClient

El cliente QdrantSearchClient construye solicitudes de tipo scroll contra la API REST de Qdrant, aplicando filtros must (AND lógico) sobre categoría y dificultad, y filtros should (OR lógico) cuando se selecciona más de una tecnología. Sus pruebas también utilizan un HttpMessageHandler simulado para inspeccionar los cuerpos de las solicitudes HTTP emitidas. La clase QdrantSearchClientTests cubre los siguientes casos.

| Caso de prueba | Escenario | Resultado esperado |
|---|---|---|
| Search_RespuestaOk_DebeDeserializarPointsAResults | Respuesta exitosa con veinte puntos | El cliente deserializa los puntos a QdrantSearchResult correctamente |
| Search_SinResultados_DebeRetornarListaVacia | Respuesta con cero puntos | Devuelve lista vacía sin excepción |
| Search_HttpError_DebeLanzarExcepcion | Respuesta HTTP 404 | El cliente propaga HttpRequestException al llamador |
| Search_ConCategoriaYDificultad_DebeAgregarFiltroMust | Se especifican categoría y dificultad | El cuerpo HTTP contiene un filtro must con ambas condiciones |
| Search_ConVariasTechs_DebeUsarShouldOR | Se especifican tres tecnologías | El cuerpo HTTP contiene un filtro should con las tres condiciones |
| Search_UnaSolaTech_DebeUsarMustNoShould | Se especifica una sola tecnología | La condición se coloca en must, no en should |
| Search_TechnologyLegacy_DebeUsarMust | Se especifica la propiedad legacy Technology en singular | La condición se coloca en must |
| Search_DebePedirOverFetchPara_AleatorizarSeleccion | Se solicitan diez resultados | El cliente solicita cuarenta para permitir aleatorización |
| Search_DebeLimitarOverFetchA100 | Se solicitan cincuenta resultados | El overfetch se acota al máximo de cien |
| Search_TechsDuplicadasYWhitespace_DebeNormalizar | Lista de tecnologías con duplicados y espacios | La normalización deja únicamente las condiciones distintas |
| Search_DebeGolpearEndpointDeColeccionConfigurada | Se verifica la URL invocada | La URL es /collections/interview_questions/points/scroll y el método es POST |
| IsAvailable_RespuestaOk_DebeRetornarTrue | Endpoint /collections responde 200 | IsAvailableAsync devuelve verdadero |
| IsAvailable_HttpError_DebeRetornarFalse | Endpoint /collections responde 503 | IsAvailableAsync devuelve falso |

#### V.4.7 Pruebas de integración del InterviewService

El servicio InterviewService es el orquestador principal del Motor IA y, por lo tanto, recibe la mayor parte del esfuerzo de pruebas. Las pruebas de esta clase verifican el ciclo completo de una entrevista, desde la configuración inicial hasta la evaluación final, pasando por el envío de cada turno de la conversación. Dado que el orquestador tiene siete dependencias (el cliente Ollama, el cliente Qdrant, el proveedor conductual, el almacenamiento de sesiones, el servicio de auditoría, el servicio de perfiles, el reranker y el publicador de eventos), las pruebas instancian un mock por cada una de ellas y reconstruyen el servicio en cada caso de prueba, garantizando que cada prueba sea independiente y reproducible. A continuación se describen, agrupados por método del orquestador, los casos cubiertos.

Para el método ConfigureInterviewAsync se cubren seis casos: la validación de nivel inválido, la validación de tipo de entrevista inválido, el rechazo por parte del servicio de perfiles cuando la selección no es válida, el flujo feliz con perfil y dos tecnologías que verifica la orquestación completa de Qdrant más reranker más BehavioralQuestionProvider más opener, el caso en que el modelo devuelve un opener vacío y se debe retornar error sin persistir la sesión, y el caso en que Qdrant lanza una excepción y la entrevista debe configurarse sin contexto técnico (resiliencia documentada).

Para el método SendMessageAsync se cubren diecisiete casos. Los primeros cuatro validan los rechazos por parte del orquestador: sesión inexistente, sesión que pertenece a otro usuario, sesión finalizada y mensaje vacío. Los siguientes tres verifican que la inyección de la directiva forzada funcione correctamente en los tres turnos clave del cronograma: el turno dos (primer turno conductual), el turno siete (primer turno técnico) y el turno doce (cierre obligatorio). A continuación, mediante una prueba parametrizada, se verifica que la expresión regular de detección del marcador identifique correctamente cinco variantes distintas que el modelo tiende a producir. Dos pruebas adicionales validan el comportamiento del auto-marker LooksLikeFarewell: una verifica que se active correctamente ante una despedida natural sin marcador, y otra verifica que no se active cuando, a pesar de existir señales de despedida, la respuesta termina con una pregunta abierta. Otras dos pruebas validan el retry escalonado: una verifica que cuando los tres intentos fallan el mensaje del candidato se elimina y se devuelve un mensaje de error específico, y otra verifica que cuando el segundo intento es exitoso el flujo continúa normalmente sin eliminar el mensaje del candidato. Finalmente, una última prueba verifica que el límite máximo de mensajes por sesión (configurable, con valor por defecto de cincuenta) detenga el flujo y devuelva un mensaje pidiendo finalizar la entrevista.

Para el método EndInterviewAsync se cubren siete casos: sesión inexistente, sesión sin respuestas del candidato, sesión ya finalizada (que verifica la idempotencia y la ausencia de llamadas al modelo), flujo feliz con JSON válido (que verifica la actualización de la sesión a Finalizada), JSON inválido en los tres reintentos (que verifica el fallback con puntuación cero y recomendación "Con reservas"), JSON envuelto en Markdown (que verifica que el parser extraiga el contenido entre llaves) y excepción HTTP en los tres reintentos (que verifica el mensaje de error de comunicación con el servicio de IA).

#### V.4.8 Pruebas de concurrencia

Las pruebas de concurrencia validan que el orquestador y el reranker mantengan su contrato externo incluso cuando varios usuarios interactúan con el sistema de manera simultánea. Cabe aclarar que las dependencias externas se simulan mediante mocks, dado que las garantías transaccionales reales de la base de datos exceden el alcance de las pruebas unitarias y se cubren mediante revisiones manuales y pruebas en el entorno de despliegue. La clase InterviewConcurrencyTests cubre cuatro casos.

| Caso de prueba | Escenario | Resultado esperado |
|---|---|---|
| Configure_SesionesParalelas_DebenAislarseEntreSi | Veinte invocaciones simultáneas de ConfigureInterviewAsync con usuarios distintos | Las veinte sesiones se crean exitosamente, sus identificadores son todos distintos y la asociación a su usuario se preserva |
| Send_EnviosParalelos_SesionesDistintas_TodosDebenCompletar | Treinta invocaciones simultáneas de SendMessageAsync sobre treinta sesiones distintas | Todos los envíos completan satisfactoriamente y se persisten exactamente sesenta mensajes (un par candidato/entrevistador por sesión) |
| Reranker_LlamadasConcurrentes_DebeProducirResultadosConsistentes | Cincuenta invocaciones simultáneas de LlmReranker.RerankAsync con el mismo input | Las cincuenta invocaciones devuelven exactamente el mismo orden, lo que confirma la ausencia de estado compartido mutable |
| Send_DosEnviosSimultaneosAMismaSesion_AmbosDebenCompletarSinPerderMensajes | Dos invocaciones simultáneas de SendMessageAsync sobre la misma sesión (doble clic del usuario) | Ambas llamadas completan sin excepciones y se persisten exactamente cuatro mensajes |

#### V.4.9 Pruebas heredadas de los prototipos anteriores

La integración del Prototipo III introdujo modificaciones internas en los servicios del Prototipo I, principalmente en el registro de dependencias del contenedor de inyección y en el paso a la abstracción por interfaz de algunas dependencias del orquestador. Para garantizar que estas modificaciones no rompieran la funcionalidad previamente verificada, las pruebas heredadas del Prototipo I se mantienen y se ejecutan junto con las nuevas. Estas pruebas verifican el registro y la autenticación de usuarios (AuthServiceTests, trece casos), el ciclo completo de gestión de usuarios (UserServiceTests, quince casos), la generación y validación de tokens JWT (JwtHelperTests, nueve casos), el cifrado de contraseñas con BCrypt (PasswordHelperTests, ocho casos) y las validaciones FluentValidation sobre los DTO de entrada, organizadas en cuatro clases: RegisterRequestValidatorTests (ocho casos), LoginRequestValidatorTests (cuatro casos), ChangePasswordValidatorTests (cuatro casos) y UserCreateValidatorTests (dos casos).

Las pruebas correspondientes al Prototipo II (módulo de scraping y pipeline RAG) residen en proyectos separados dentro de Scraping_module/tests/ y se ejecutan también desde la raíz del repositorio mediante el comando `dotnet test InterviewSimulator.sln`. Estas pruebas no se modificaron durante el desarrollo del Prototipo III, dado que el pipeline de scraping y el pipeline RAG operan bajo el perfil pipeline de Docker Compose y no se ejecutan en tiempo de entrevista.

#### V.4.10 Resumen de cobertura

A modo de cierre del apartado de pruebas, se presenta a continuación la tabla consolidada con la cantidad de casos de prueba que conforman la batería del proyecto Interview_Base.Tests, organizados por suite y por prototipo de origen.

| Suite | Prototipo de origen | Cantidad de pruebas |
|---|---|---|
| AuthServiceTests | I | 13 |
| UserServiceTests | I | 15 |
| JwtHelperTests | I | 9 |
| PasswordHelperTests | I | 8 |
| RegisterRequestValidatorTests | I | 8 |
| LoginRequestValidatorTests | I | 4 |
| ChangePasswordValidatorTests | I | 4 |
| UserCreateValidatorTests | I | 2 |
| LlmRerankerTests | III | 11 |
| BehavioralQuestionProviderTests | III | 8 |
| OllamaClientTests | III | 9 |
| QdrantSearchClientTests | III | 13 |
| InterviewServiceTests | III | 30 |
| InterviewConcurrencyTests | III | 4 |
| **Total** | | **138** |

La batería completa se ejecuta desde la raíz del repositorio mediante el comando `dotnet test InterviewSimulator.sln`, el cual compila la solución y corre todas las clases de prueba del proyecto Interview_Base.Tests. En un entorno de desarrollo estándar, sin GPU ni servicios externos activos, la ejecución de la batería toma aproximadamente dos segundos y produce el reporte "Passed!  -  Failed: 0,  Passed: 138,  Skipped: 0,  Total: 138". Esta cifra de ciento treinta y ocho pruebas representa un incremento sustantivo respecto a las ciento una pruebas heredadas del Prototipo I, e incluye los treinta y siete casos nuevos diseñados específicamente para verificar el Motor IA del Prototipo III junto con las pruebas de concurrencia.

### V.5 Decisiones de diseño y validación empírica

Esta sección documenta las decisiones de diseño tomadas durante el desarrollo del Prototipo III junto con la validación empírica que las motivó. Cada decisión surgió de observaciones concretas durante la integración con modelos de lenguaje de código abierto, y queda registrada en este documento con el fin de que iteraciones futuras puedan reproducir o cuestionar la línea de razonamiento.

#### V.5.1 Migración de Llama 3.1 8B a Qwen 2.5 7B

La observación inicial se dio durante las primeras semanas de desarrollo, cuando el modelo por defecto era llama3.1:8b. Tras varias entrevistas de prueba, se identificaron tres problemas reproducibles. En primer lugar, se observaba un eco-leak del prompt, es decir, el modelo filtraba al candidato vocabulario interno del system prompt (palabras como "obligatorias", "agenda", "pendientes"), revelando con ello parte de la lógica de evaluación que se pretendía mantener confidencial. En segundo lugar, el modelo emitía dos preguntas por turno con frecuencia, agregando preguntas extra entre paréntesis al final del mensaje, ignorando con ello la regla de "una pregunta por turno" que el system prompt establecía. En tercer lugar, al inyectar la directiva forzada como un trailing system message (al final del arreglo de mensajes y después del último user), el modelo emitía un token EOS de manera inmediata, dejando eval_count en uno y done_reason en stop, lo que se traducía en una respuesta vacía para el usuario.

Tras estas observaciones, se realizó la migración a qwen2.5:7b con un único cambio en la variable de entorno OLLAMA_CHAT_MODEL. Una nueva ronda de entrevistas de prueba evidenció lo siguiente: cero eco-leak del prompt, cumplimiento estricto de la regla de una pregunta por turno, respuestas no vacías incluso con prompts de aproximadamente ocho mil tokens, fluidez en español igual o superior a la de Llama 3.1 y una latencia comparable con el mismo footprint en VRAM (alrededor de cuatro coma siete gigabytes). En consecuencia, Qwen 2.5 7B quedó como modelo por defecto del sistema. Llama 3.1 8B permanece como una alternativa probada y funcional, aunque con calidad menor en cuanto al seguimiento estricto de instrucciones.

#### V.5.2 Schedule en bloques en lugar de intercalado

El diseño inicial del cronograma de turnos era intercalado: los turnos pares hacían preguntas técnicas y los impares hacían preguntas conductuales (T2 técnica, T3 conductual, T4 técnica, T5 conductual, y así sucesivamente). Esta disposición resultaba estéticamente atractiva porque alternaba los dos tipos de pregunta y simulaba la dinámica habitual de una entrevista real.

Sin embargo, durante las pruebas se observó que los modelos de código abierto del rango siete a ocho mil millones de parámetros trataban las cinco preguntas conductuales como una lista de pendientes y, una vez cubiertas todas, las repetían cíclicamente cada cinco turnos en lugar de pasar al bloque técnico. Una entrevista de doce turnos terminaba con las mismas cinco preguntas conductuales formuladas dos o tres veces y prácticamente sin preguntas técnicas reales.

A raíz de esta observación se rediseñó el cronograma en dos bloques explícitos, donde el modelo tiene claro en cada momento si se encuentra en la fase conductual o en la fase técnica. Tras este cambio, el comportamiento se estabilizó: los turnos dos al seis cubren consistentemente las cinco preguntas conductuales y los turnos siete al once generan preguntas técnicas variadas sin repetición temática.

#### V.5.3 Retry escalonado de Ollama

Durante el desarrollo se observó que, en ocasiones, Ollama devolvía respuestas vacías (con message.content como cadena vacía) sin reportar error HTTP. El cliente retornaba entonces una cadena vacía, el método SendMessageAsync la persistía como mensaje del entrevistador y el frontend mostraba al usuario una burbuja vacía. Este comportamiento, aunque infrecuente, era altamente disruptivo para la experiencia.

La decisión adoptada fue implementar un retry escalonado con tres estrategias diferentes, en lugar de tres intentos idénticos que probablemente fallarían de la misma manera. Cada intento descarta una hipótesis distinta sobre la causa de la respuesta vacía: el primero usa el input completo en su forma habitual; el segundo elimina la directiva forzada, bajo la hipótesis de que la inyección haya podido confundir al modelo en este caso particular; y el tercero recorta el historial a los últimos seis mensajes, bajo la hipótesis de que el contexto se haya desbordado.

Si los tres intentos fallan, el mensaje del candidato previamente persistido se elimina mediante DeleteMessageByOrdenAsync y se devuelve al frontend un mensaje de error específico pidiendo reenviar. Esto permite al usuario reintentar sin generar registros duplicados en la base de datos.

#### V.5.4 Inyección forzada en el system prompt principal

El diseño inicial de la inyección forzada consistía en agregar la directiva como un mensaje system separado al final del arreglo de mensajes enviado a Ollama, es decir, después del último mensaje del candidato. Esta opción parecía la más limpia desde el punto de vista del diseño, ya que separaba la instrucción operativa del system prompt original de la entrevista.

Sin embargo, como se mencionó al describir la migración de modelos, Llama 3.1 reaccionaba ante esta configuración emitiendo EOS de manera inmediata. Se sospecha que el modelo interpreta un system message que aparece después del último user como una señal de "la conversación ha cerrado" y, en consecuencia, emite directamente el token de parada.

La decisión adoptada fue anexar la instrucción forzada al final del contenido del system message principal, mediante la operación ollamaMessages[0].Content += forcedInstruction. Este patrón de "system principal extendido" funciona consistentemente con Qwen 2.5 y mantiene retrocompatibilidad con Llama 3.1, dado que ningún modelo lo interpreta como cierre de conversación.

#### V.5.5 Configuración explícita de num_ctx

Durante las primeras pruebas se detectó que, por defecto, Ollama utiliza num_ctx igual a dos mil cuarenta y ocho tokens, aunque el modelo subyacente soporte hasta ciento veintiocho mil. Como el system prompt del Motor IA pesa aproximadamente entre siete mil y ocho mil tokens y la conversación crece con cada turno, el modelo perdía el inicio del prompt (donde residen las reglas) a media entrevista, generando síntomas como respuestas incoherentes, mezcla de fragmentos de turnos antiguos, repetición de preguntas y omisión de la regla de "una pregunta por turno".

La decisión adoptada fue configurar num_ctx explícitamente en dieciséis mil trescientos ochenta y cuatro tokens dentro de OllamaOptions, y exponer dicho valor como variable de entorno OLLAMA_NUM_CTX para facilitar su ajuste sin recompilar. Este valor es suficiente para entrevistas completas de doce turnos sin truncado silencioso. Para entrevistas más largas o prompts mayores en iteraciones futuras, podría elevarse a treinta y dos mil setecientos sesenta y ocho sin modificar el código.

#### V.5.6 Por qué la evaluación es al final y no turn-by-turn

Durante la fase de diseño se consideró una alternativa que evaluaba cada respuesta del candidato turn-by-turn mediante escalas BARS (Behaviorally Anchored Rating Scales), persistiendo las puntuaciones intermedias y mostrando el progreso del usuario durante la propia entrevista. Tras el análisis, esta alternativa se descartó por cuatro razones.

La primera razón es la coherencia conversacional. Mostrar puntuaciones intermedias rompería el flujo natural de la entrevista y filtraría información interna del sistema, en una variante distinta del eco-leak descrito anteriormente. El sistema mantiene confidencialidad sobre su lógica de evaluación durante la conversación, y romper esa confidencialidad afectaría la sensación de naturalidad de la entrevista.

La segunda razón es la limitación de los modelos del rango siete a ocho mil millones de parámetros. Estos modelos no producen puntuaciones BARS consistentes turn-by-turn. La variabilidad observada en las pruebas hace que la misma respuesta del candidato pueda recibir puntuaciones distintas en evaluaciones repetidas del mismo turno, lo cual erosiona la confianza del usuario en el sistema.

La tercera razón es la calidad de la evaluación. La evaluación al final, con todo el contexto de la entrevista disponible, permite que el modelo razone sobre patrones a lo largo de la conversación completa (consistencia, profundidad de las respuestas, evolución del candidato), produciendo justificaciones más útiles para el usuario que las puntuaciones aisladas turn-by-turn.

La cuarta razón es la latencia acumulada. Evaluar cada turno requeriría una llamada extra a Ollama por respuesta, lo cual añadiría entre cinco y diez segundos por turno. Para una entrevista de doce turnos, esto sumaría aproximadamente dos minutos adicionales de latencia acumulada, afectando negativamente la experiencia del usuario.

Por las razones anteriores, se mantuvo el diseño de evaluación única al final de la entrevista, con la decisión consciente de privilegiar coherencia, calidad y latencia sobre la posible utilidad pedagógica de un feedback en tiempo real.
