# Marco Teórico — Vectorización de información obtenida por *web scraping*

> **Sección sugerida:** *Capítulo II — Marco Teórico, subsección NLP / Procesamiento del lenguaje natural*.
>
> **Propósito de este documento:** entregar al equipo redactor de la tesis (a) la explicación teórica del pipeline de vectorización aplicado en *InterviewSimulator*, (b) la conexión con el código del repositorio para que el contenido sea verificable, y (c) la bibliografía académica formal lista para citar. El texto está redactado en español académico; las citas siguen estilo IEEE numerado y pueden adaptarse a APA o ACM cambiando el formato (los datos bibliográficos completos están en la §7).

---

## Tabla de contenidos

1. [Introducción](#1-introducción)
2. [Fundamentos teóricos](#2-fundamentos-teóricos)
   - 2.1 De representaciones simbólicas a representaciones distribuidas
   - 2.2 Embeddings densos contextuales
   - 2.3 *Retrieval-Augmented Generation* (RAG)
3. [Pipeline de vectorización del contenido scrapeado](#3-pipeline-de-vectorización-del-contenido-scrapeado)
   - 3.1 Adquisición y limpieza del texto (HTML → texto plano)
   - 3.2 Segmentación del texto (*chunking*)
   - 3.3 Modelo de *embeddings*: `nomic-embed-text`
   - 3.4 Indexación vectorial: Qdrant y el algoritmo HNSW
   - 3.5 Búsqueda por similitud y *reranking*
4. [Implementación específica en *InterviewSimulator*](#4-implementación-específica-en-interviewsimulator)
5. [Métricas y consideraciones de calidad](#5-métricas-y-consideraciones-de-calidad)
6. [Limitaciones reconocidas](#6-limitaciones-reconocidas)
7. [Referencias bibliográficas](#7-referencias-bibliográficas)

---

## 1. Introducción

Los modelos de lenguaje de gran escala (LLM, *Large Language Models*) presentan tres limitaciones bien documentadas: alucinación (generación de información factualmente incorrecta), conocimiento congelado en la fecha de corte de su entrenamiento, y opacidad en la trazabilidad de las respuestas [1]. Para mitigar estos efectos, la arquitectura *Retrieval-Augmented Generation* (RAG) propuesta por Lewis *et al.* [2] combina el modelo generativo con un componente de recuperación que aporta contexto factual extraído de una base de conocimiento externa al modelo.

Aplicar RAG sobre información obtenida por *web scraping* exige convertir páginas HTML heterogéneas en una representación numérica densa y comparable: un **espacio vectorial** donde la cercanía geométrica codifique similitud semántica. Este proceso, denominado **vectorización** o **generación de *embeddings***, es el puente entre el texto crudo y la búsqueda por similitud que alimenta al LLM en tiempo de inferencia.

El presente apartado desarrolla los fundamentos teóricos de la vectorización de texto, describe el pipeline específico empleado en *InterviewSimulator* —desde la limpieza del HTML hasta la inserción de vectores en Qdrant— y enumera las técnicas y modelos que respaldan cada etapa.

---

## 2. Fundamentos teóricos

### 2.1 De representaciones simbólicas a representaciones distribuidas

La representación tradicional de texto en NLP se basa en codificaciones dispersas tipo *bag-of-words* o *TF-IDF*, cuya principal limitación es la incapacidad de capturar similitud semántica entre términos diferentes pero relacionados (sinonimia, polisemia, contexto) [3, cap. 6].

Mikolov *et al.* [3] formalizan la idea de **representación distribuida** mediante *Word2Vec*: cada palabra se proyecta a un vector denso de baja dimensión donde la geometría codifica relaciones lingüísticas (`vec("rey") − vec("hombre") + vec("mujer") ≈ vec("reina")`). Pennington *et al.* [4] generalizan el enfoque combinando estadísticas globales de co-ocurrencia (GloVe). Ambos métodos son, sin embargo, **estáticos**: cada palabra recibe un vector único independiente del contexto en el que aparezca.

### 2.2 Embeddings densos contextuales

La introducción de la arquitectura *Transformer* por Vaswani *et al.* [5] habilitó modelos de lenguaje preentrenados como BERT [6], donde el *embedding* de cada *token* depende de toda la oración —son **contextuales**—. A partir de este punto, la generación de *embeddings* a nivel de oración o documento se profesionaliza con dos contribuciones clave:

- **Sentence-BERT** (Reimers y Gurevych [7]) propone una arquitectura siamesa que proyecta oraciones completas a un único vector, optimizado para tareas de similitud semántica con costo de inferencia compatible con búsqueda en grandes corpus.
- **Dense Passage Retrieval** (Karpukhin *et al.* [8]) demuestra que codificadores duales entrenados con aprendizaje contrastivo superan ampliamente a *BM25* en preguntas-respuesta de dominio abierto, estableciendo el patrón de recuperación denso que hoy domina el ecosistema RAG.

La calidad de los modelos de *embedding* se mide actualmente con MTEB (Muennighoff *et al.* [9]), un *benchmark* abierto que evalúa 8 tareas (recuperación, *clustering*, clasificación, *re-ranking*, etc.) sobre 58 *datasets* y 112 lenguas. MTEB se ha convertido en el estándar *de facto* para comparar modelos de *embedding*, y es la base sobre la que se publica el *leaderboard* de Hugging Face [10].

Específicamente para *InterviewSimulator*, el modelo `nomic-embed-text-v1.5` (Nussbaum *et al.* [11]) es relevante porque (i) es completamente abierto en pesos, código y datos de entrenamiento, (ii) admite contexto largo (8192 *tokens*), (iii) supera a `text-embedding-ada-002` y `text-embedding-3-small` de OpenAI en MTEB en la categoría short-context, y (iv) puede ejecutarse localmente con sólo 137 millones de parámetros, lo que evita costos por API y problemas de fuga de datos sensibles a un proveedor externo.

### 2.3 *Retrieval-Augmented Generation* (RAG)

Lewis *et al.* [2] formalizan RAG como una generación condicionada por una recuperación previa, modelada en dos pasos:

$$ p(y \mid x) \approx \sum_{z \in \text{top-}k(p(\cdot \mid x))} p_\eta(z \mid x) \cdot p_\theta(y \mid x, z) $$

donde $x$ es la *query*, $z$ son los pasajes recuperados por el componente $p_\eta$ (denso o disperso), e $y$ es la salida generada por $p_\theta$ (LLM). Gao *et al.* [1] catalogan el ecosistema RAG en tres paradigmas evolutivos —*Naive RAG*, *Advanced RAG* y *Modular RAG*— y descomponen su arquitectura en tres bloques: *retrieval*, *generation* y *augmentation*. *InterviewSimulator* se sitúa en el paradigma *Advanced RAG*, ya que incorpora *re-ranking* posterior a la recuperación y filtrado por metadatos antes de la generación (véase §3.5).

---

## 3. Pipeline de vectorización del contenido scrapeado

El proceso convierte una página HTML cruda en uno o varios vectores densos almacenados en una base de datos vectorial. Las cinco etapas son secuenciales y forman parte del módulo `Scraping_module/RAG.*` del repositorio.

```
HTML → [Limpieza] → texto → [Chunking] → segmentos → [Embedding] → vectores → [Indexación] → Qdrant
                                                                                       ↓
                                                          [Búsqueda + Re-ranking] ← query
```

### 3.1 Adquisición y limpieza del texto (HTML → texto plano)

La adquisición se realiza con la biblioteca **HtmlAgilityPack** [12] sobre HTML obtenido vía *scraping* respetuoso (rotación de *User-Agent*, *rate limiting*, deduplicación por *hash*). El producto bruto contiene marcado, navegación, anuncios y secciones irrelevantes que **degradarían la calidad de los *embeddings*** si no se eliminan, ya que el modelo proyectaría ruido sintáctico al espacio semántico.

La limpieza, encapsulada en `HtmlTextCleaner`, aplica:

1. **Eliminación de nodos estructurales irrelevantes:** `script`, `style`, `noscript`, `iframe`, `nav`, `footer`, `header`, *banners* de cookies, *sidebars* y bloques con clases CSS reconocibles como `ad`, `cookie`, `sidebar`, `menu`. La razón teórica es que estos elementos introducen *tokens* ortogonales al contenido informativo —típicamente fragmentos de JavaScript, atribuciones legales o navegación— que sesgan la dirección del vector resultante.
2. **Detección de idioma:** se acepta español e inglés y se rechaza portugués (entre otros). El motivo es práctico: el modelo de *embedding* utilizado tiene rendimiento óptimo en estas dos lenguas y mezclar idiomas en una misma colección reduce la coherencia del espacio vectorial [9].
3. **Normalización ortográfica:** *lowercasing*, eliminación de signos de puntuación residuales del HTML, colapso de espacios.
4. **Verificación de longitud mínima:** los fragmentos por debajo de un umbral de *tokens* (`MinTokensForContent`) son descartados como *Skipped*, ya que no aportan suficiente señal para una recuperación útil.
5. **Deduplicación por hash SHA-256:** se calcula un *fingerprint* sobre el texto normalizado; si el hash ya existe en la base, el documento se descarta antes de gastar cómputo en *embedding*. Es una salvaguarda económica y un mecanismo elemental para evitar que el corpus se sesgue por contenido replicado entre sitios (Stack Overflow, *mirrors*, etc.).

Esta etapa es deliberadamente conservadora: prefiere descartar contenido dudoso a contaminar el espacio vectorial.

### 3.2 Segmentación del texto (*chunking*)

Los modelos de *embedding* tienen una ventana de contexto finita (8192 *tokens* en el caso de `nomic-embed-text-v1.5`) y, además, los vectores resultantes representan al fragmento como un todo: un documento de 5000 palabras proyectado a un único vector pierde resolución semántica para preguntas específicas. Por ello, todo pipeline RAG requiere segmentar el texto en **fragmentos coherentes de tamaño controlado** (*chunks*).

*InterviewSimulator* enruta cada documento a uno de dos *chunkers* según su forma:

- **`InterviewQuestionChunker`** — para contenido con estructura pregunta-respuesta. Detecta patrones interrogativos (`?`, `¿`, encabezados `Q:` / `A:`, `<h3>` con preguntas) y produce un *chunk* por par pregunta-respuesta. El supuesto teórico es que cada par constituye una unidad semántica autocontenida, lo que mejora la precisión de la recuperación [2, 8].
- **`RecursiveTextChunker`** — para artículos y documentación libre. Divide jerárquicamente por separadores (`\n\n`, `\n`, `. `, ` `) con tamaño objetivo de ~750 *tokens* y *overlap* configurable. La lógica es la formalizada por LangChain [13] como `RecursiveCharacterTextSplitter`: respetar primero los límites estructurales más fuertes (párrafos), descender a oraciones sólo si es necesario, y preservar superposición entre fragmentos contiguos para evitar que una idea quede partida exactamente en la frontera.

A cada *chunk* se le añade un **bloque de metadatos** (`ChunkMetadataEnricher`) con la fuente, categoría, tecnología, dificultad y URL de origen. Estos metadatos son la base del filtrado pre-generativo descrito en §3.5.

### 3.3 Modelo de *embeddings*: `nomic-embed-text`

Cada *chunk* se proyecta a un vector denso de **768 dimensiones** mediante el modelo `nomic-embed-text-v1.5` [11], servido localmente por **Ollama** a través de su *endpoint* compatible con la especificación de OpenAI [14] (`POST /v1/embeddings`).

#### 3.3.1 Justificación de la elección del modelo

| Criterio | `text-embedding-ada-002` (OpenAI) | `text-embedding-3-small` (OpenAI) | **`nomic-embed-text-v1.5`** |
|---|---|---|---|
| Dimensión | 1536 | 1536 (configurable) | **768** |
| Contexto máximo | 8191 | 8191 | **8192** |
| Licencia | Comercial cerrada | Comercial cerrada | **Apache 2.0 (pesos + datos + código)** |
| Ejecución local | No | No | **Sí (Ollama)** |
| Rendimiento MTEB (avg) | ~60.99 | ~62.26 | **~62.39** [11] |
| Costo marginal | Por token | Por token | **0** |

La adopción de `nomic-embed-text-v1.5` se justifica académicamente por (i) su carácter abierto y reproducible —requisito metodológico en investigación—, (ii) la equivalencia o superioridad en los *benchmarks* MTEB y LoCo [11], y (iii) la independencia respecto a proveedores externos, que evita problemas de privacidad de datos y costos variables.

#### 3.3.2 Sobre el *endpoint* compatible con OpenAI

Ollama expone una API que reimplementa el contrato de OpenAI para *embeddings* y *chat completions* [14, 15]. Esto permite reutilizar SDKs y bibliotecas escritas originalmente para OpenAI sin modificación, lo cual es un patrón documentado en la propia documentación de Ollama [15]. En el repositorio, el cliente .NET utilizado en `InterviewSimulator.RAG.Embedding` apunta a `http://ollama:11434/v1` y trata el *endpoint* como si fuera OpenAI.

### 3.4 Indexación vectorial: Qdrant y el algoritmo HNSW

Una vez generados, los vectores se insertan en **Qdrant** [16], una base de datos vectorial de código abierto escrita en Rust. Qdrant indexa los vectores mediante **HNSW** (*Hierarchical Navigable Small World*), el algoritmo de búsqueda aproximada de vecinos más cercanos (*Approximate Nearest Neighbor*, ANN) propuesto por Malkov y Yashunin [17].

#### 3.4.1 Fundamento de HNSW

HNSW construye un grafo multinivel donde:

- Cada vector es un nodo conectado a sus vecinos más cercanos.
- Los nodos se distribuyen en capas mediante una probabilidad exponencialmente decreciente: las capas superiores son escasas y permiten "saltos largos"; las inferiores son densas y permiten refinamiento local.
- La búsqueda comienza en la capa superior (logarítmica en tamaño) y desciende greedy al nodo más cercano hasta llegar a la capa base, donde se realiza una exploración local.

El resultado es una complejidad **O(log N)** en consultas con *recall* superior al 95 % en condiciones estándar, lo que hace tratable la búsqueda en colecciones de millones de vectores [17, Tabla 4]. En *InterviewSimulator*, la colección `interview_questions` contiene actualmente **29 371 vectores** y responde *queries* en milisegundos.

#### 3.4.2 Métrica de similitud: distancia coseno

La similitud entre dos *embeddings* $\mathbf{a}$ y $\mathbf{b}$ se mide con el **coseno** del ángulo entre ambos:

$$ \text{sim}_{\cos}(\mathbf{a}, \mathbf{b}) = \frac{\mathbf{a} \cdot \mathbf{b}}{\|\mathbf{a}\| \cdot \|\mathbf{b}\|} $$

Se prefiere coseno sobre distancia euclídea porque elimina el efecto de la magnitud del vector y se concentra en la dirección, que es donde reside la información semántica para *embeddings* normalizados [3, 7]. Qdrant permite configurar `Cosine`, `Dot` o `Euclid` por colección; *InterviewSimulator* usa **`Cosine`**.

#### 3.4.3 *Payload* y filtrado pre-búsqueda

Cada punto en Qdrant lleva asociado un *payload* (JSON) con los metadatos del *chunk* —tecnología, dificultad, categoría, fuente—. Qdrant permite filtros booleanos sobre el *payload* aplicados **antes** del cálculo de similitud, lo que se traduce en (a) recuperación más relevante (sólo se compara con vectores admisibles) y (b) menor costo. *InterviewSimulator* aprovecha esto para filtrar por nivel y por unión OR de tecnologías seleccionadas en el *wizard* de configuración [16].

### 3.5 Búsqueda por similitud y *reranking*

En tiempo de configuración de la entrevista, el sistema construye una *query* implícita —el perfil del candidato— y ejecuta la siguiente secuencia:

1. **Recuperación amplia (over-fetch).** Se solicita a Qdrant `top-K × 4` candidatos en lugar de `top-K`. La sobre-recuperación es una técnica recomendada en el paradigma *Advanced RAG* [1, §3] para dar al *re-ranker* margen de elección y reducir el sesgo de la métrica coseno hacia falsos positivos superficiales.
2. **Mezcla aleatoria (*shuffle*).** Para evitar que sesiones consecutivas con la misma configuración devuelvan contenido idéntico, los candidatos se permutan antes del *reranking*, manteniendo la distribución pero rompiendo el orden determinista.
3. ***Re-ranking* con LLM.** Un modelo `qwen2.5:7b` con temperatura 0.0 recibe los `topK × 4` candidatos junto con el contexto del perfil y devuelve un ordenamiento numérico (índices 1-based, formato JSON). Este enfoque, descrito como *LLM-based reranking* en el survey de Gao *et al.* [1, §3.4], compensa las debilidades del coseno explotando la capacidad de razonamiento contextual del LLM, a cambio de una llamada adicional de coste moderado.
4. **Degradación a orden Qdrant.** Si el LLM responde con JSON inválido o incurre en *time-out*, el sistema preserva el orden original devuelto por Qdrant. Esta caída controlada garantiza que el reranker nunca rompa el flujo de la entrevista, sólo lo enriquece cuando es posible.

El resultado final son `top-K = 10` *chunks* técnicos que, junto con preguntas conductuales muestreadas estratificadamente, conforman el contexto del *system prompt* enviado al LLM generador.

---

## 4. Implementación específica en *InterviewSimulator*

| Etapa | Archivo / proyecto | Tecnología | Configuración relevante |
|---|---|---|---|
| Scraping HTML | `InterviewSimulator.Scraping.Scrapers/` (33 *scrapers* concretos) | HtmlAgilityPack [12] | Rotación de UA, *rate limit*, dedup SHA-256, idiomas `{es, en}` |
| Limpieza | `InterviewSimulator.RAG.Processing/HtmlTextCleaner.cs` | HtmlAgilityPack | `NodesToRemove`, `ClassesToRemove`, `MinTokensForContent` |
| *Chunking* | `InterviewSimulator.RAG.Processing/{InterviewQuestionChunker, RecursiveTextChunker}.cs` | Implementación propia inspirada en LangChain [13] | ~750 *tokens*, *overlap* configurable |
| *Embedding* | `InterviewSimulator.RAG.Embedding/` | Ollama (OpenAI shim) [15] · `nomic-embed-text-v1.5` [11] | 768 dim · contexto 8192 · Polly retry 3× *backoff* exponencial |
| Vector store | `InterviewSimulator.RAG.VectorStore/QdrantVectorStoreService.cs` | Qdrant 1.x [16] · HNSW [17] | Colección `interview_questions` · 29 371 vectores · distancia `Cosine` |
| Recuperación | `Interview_TT/Interview_Base/Services/QdrantSearchClient.cs` | Qdrant Scroll API | `top-K × 4` *over-fetch*, filtros OR multi-tech sobre *payload* |
| *Re-ranking* | `Interview_TT/Interview_Base/Services/LlmReranker.cs` | Ollama · `qwen2.5:7b` | T = 0.0, JSON strict, fallback a orden Qdrant |

El estado de cada documento durante el procesamiento RAG se persiste en la tabla `ProcessingStatuses` mediante una máquina de estados —`Pending → Cleaned → Chunked → Embedded → Stored`— que permite reanudar el pipeline tras fallos sin reprocesar trabajo completado.

---

## 5. Métricas y consideraciones de calidad

La calidad del pipeline de vectorización debe evaluarse en dos dimensiones complementarias:

1. **Calidad intrínseca del modelo de *embedding*** — independiente de la aplicación. Se reporta en términos de las métricas de MTEB [9, 10]: nDCG@10 para tareas de recuperación, *Pearson/Spearman* para STS, *AMI* para *clustering*. `nomic-embed-text-v1.5` reporta **62.39** en el promedio MTEB (8 tareas, 56 *datasets* en inglés) [11].

2. **Calidad extrínseca del pipeline RAG completo** — dependiente del caso de uso. Métricas habituales [1, §5]:
   - **Recall@K:** proporción de *queries* para las cuales al menos un documento relevante está entre los `K` recuperados.
   - **Precision@K:** proporción de los `K` recuperados que son relevantes.
   - **Mean Reciprocal Rank (MRR):** posición promedio inversa del primer documento relevante.
   - **Faithfulness y Answer Relevance** (métricas de la familia *RAGAS*) para evaluar la calidad de la generación condicionada.

En *InterviewSimulator* la evaluación extrínseca se realiza de forma cualitativa mediante revisión humana de las preguntas generadas, ya que la métrica final del sistema es la pertinencia de la entrevista percibida por el candidato. Una evaluación cuantitativa formal con *RAGAS* o equivalente queda como trabajo futuro.

---

## 6. Limitaciones reconocidas

Para que el marco teórico sea honesto académicamente, conviene documentar las limitaciones del pipeline actual:

1. **Sesgo del corpus.** Las preguntas provienen de 30+ sitios web; el espacio vectorial refleja la distribución de temas y estilos predominantes en esas fuentes (mayoritariamente angloparlantes), lo que sub-representa nichos minoritarios.
2. **Naturaleza estática.** El *embedding* de cada *chunk* se calcula una vez y no se reentrena con el uso del sistema. Modelos *online* o *fine-tuned* sobre el dominio específico podrían mejorar la recuperación a costa de complejidad operativa [1, §6].
3. **Granularidad fija del *chunking*.** El umbral de ~750 *tokens* es heurístico. Estrategias semánticas (*semantic chunking* basado en límites detectados por LLM, descrito en [1, §3.2]) podrían reducir la fragmentación de ideas a costa de mayor coste de pre-procesamiento.
4. **Distancia coseno en espacios de alta dimensión.** La distancia coseno tiende a la concentración en dimensiones altas (*curse of dimensionality*) [17]; el *re-ranker* LLM mitiga este efecto pero no lo elimina.
5. **Ausencia de evaluación cuantitativa formal.** Como se señala en §5, no se reportan métricas *Recall@K* ni *RAGAS* sobre un *gold set* de la aplicación. Esta evaluación es uno de los caminos naturales de continuación del trabajo.

---

## 7. Referencias bibliográficas

> Estilo IEEE numerado. Las URLs de arXiv y Hugging Face son persistentes y verificables.

[1] Y. Gao, Y. Xiong, X. Gao, K. Jia, J. Pan, Y. Bi, Y. Dai, J. Sun y H. Wang, "Retrieval-Augmented Generation for Large Language Models: A Survey," *arXiv preprint*, arXiv:2312.10997, 2024. Disponible: https://arxiv.org/abs/2312.10997

[2] P. Lewis, E. Perez, A. Piktus, F. Petroni, V. Karpukhin, N. Goyal, H. Küttler, M. Lewis, W.-t. Yih, T. Rocktäschel, S. Riedel y D. Kiela, "Retrieval-Augmented Generation for Knowledge-Intensive NLP Tasks," en *Advances in Neural Information Processing Systems (NeurIPS)*, vol. 33, 2020, pp. 9459–9474. Disponible: https://arxiv.org/abs/2005.11401

[3] T. Mikolov, K. Chen, G. Corrado y J. Dean, "Efficient Estimation of Word Representations in Vector Space," *arXiv preprint*, arXiv:1301.3781, 2013. Disponible: https://arxiv.org/abs/1301.3781

[4] J. Pennington, R. Socher y C. D. Manning, "GloVe: Global Vectors for Word Representation," en *Proc. of the 2014 Conf. on Empirical Methods in Natural Language Processing (EMNLP)*, 2014, pp. 1532–1543. doi: 10.3115/v1/D14-1162

[5] A. Vaswani, N. Shazeer, N. Parmar, J. Uszkoreit, L. Jones, A. N. Gomez, Ł. Kaiser e I. Polosukhin, "Attention Is All You Need," en *Advances in Neural Information Processing Systems (NeurIPS)*, vol. 30, 2017. Disponible: https://arxiv.org/abs/1706.03762

[6] J. Devlin, M.-W. Chang, K. Lee y K. Toutanova, "BERT: Pre-training of Deep Bidirectional Transformers for Language Understanding," en *Proc. of NAACL-HLT 2019*, 2019, pp. 4171–4186. Disponible: https://arxiv.org/abs/1810.04805

[7] N. Reimers e I. Gurevych, "Sentence-BERT: Sentence Embeddings using Siamese BERT-Networks," en *Proc. of the 2019 Conf. on Empirical Methods in NLP and the 9th Int. Joint Conf. on NLP (EMNLP-IJCNLP)*, 2019, pp. 3982–3992. Disponible: https://arxiv.org/abs/1908.10084

[8] V. Karpukhin, B. Oğuz, S. Min, P. Lewis, L. Wu, S. Edunov, D. Chen y W.-t. Yih, "Dense Passage Retrieval for Open-Domain Question Answering," en *Proc. of EMNLP 2020*, 2020, pp. 6769–6781. Disponible: https://arxiv.org/abs/2004.04906

[9] N. Muennighoff, N. Tazi, L. Magne y N. Reimers, "MTEB: Massive Text Embedding Benchmark," en *Proc. of the 17th Conf. of the European Chapter of the ACL (EACL)*, 2023, pp. 2014–2037. arXiv:2210.07316. Disponible: https://arxiv.org/abs/2210.07316

[10] *MTEB Leaderboard*. Hugging Face. Disponible: https://huggingface.co/spaces/mteb/leaderboard

[11] Z. Nussbaum, J. X. Morris, B. Duderstadt y A. Mulyar, "Nomic Embed: Training a Reproducible Long Context Text Embedder," *arXiv preprint*, arXiv:2402.01613, 2024. Disponible: https://arxiv.org/abs/2402.01613 — Modelo: https://huggingface.co/nomic-ai/nomic-embed-text-v1.5

[12] *HtmlAgilityPack — Documentation*. Disponible: https://html-agility-pack.net/

[13] *Recursive Text Splitter — LangChain Documentation*. Disponible: https://python.langchain.com/docs/concepts/text_splitters/

[14] *OpenAI Embeddings — API Reference*. OpenAI. Disponible: https://platform.openai.com/docs/guides/embeddings

[15] *Ollama OpenAI-Compatible API*. Disponible: https://github.com/ollama/ollama/blob/main/docs/openai.md

[16] *Qdrant — Vector Database Documentation*. Disponible: https://qdrant.tech/documentation/

[17] Y. A. Malkov y D. A. Yashunin, "Efficient and Robust Approximate Nearest Neighbor Search Using Hierarchical Navigable Small World Graphs," *IEEE Transactions on Pattern Analysis and Machine Intelligence*, vol. 42, no. 4, pp. 824–836, abr. 2020. doi: 10.1109/TPAMI.2018.2889473

### Lecturas recomendadas (no citadas directamente pero útiles para la sección)

- D. Jurafsky y J. H. Martin, *Speech and Language Processing*, 3.ª ed. (borrador en línea), Stanford University, 2024 — capítulos 6 (Vector Semantics) y 14 (Question Answering and IR). Disponible: https://web.stanford.edu/~jurafsky/slp3/
- L. Wang, N. Yang, X. Huang, B. Jiao, L. Yang, D. Jiang, R. Majumder y F. Wei, "Text Embeddings by Weakly-Supervised Contrastive Pre-training," *arXiv*, arXiv:2212.03533, 2022 (modelos E5).

---

## Sugerencias para integración en el documento de tesis

1. **Ubicación:** insertar como subsección dentro de *Marco Teórico → Procesamiento del Lenguaje Natural*, después de la sección que describa LLMs y antes de la sección que describa la arquitectura del sistema.
2. **Reducción si hay límite de páginas:** §1, §2.3, §3 y §7 son el núcleo mínimo. §4 puede moverse al *Marco Aplicativo* o capítulo de implementación. §5 y §6 pueden condensarse en un solo párrafo si es necesario.
3. **Figuras recomendadas para acompañar el texto:**
   - Diagrama de flujo del pipeline de §3 (puede generarse a partir del bloque ASCII del inicio o reutilizar `ACT-09` del documento `DIAGRAMAS_UML.md`).
   - Tabla comparativa de modelos de *embedding* (§3.3.1).
   - Esquema visual del grafo HNSW (§3.4.1) — múltiples versiones libres en Wikimedia Commons.
4. **Coherencia terminológica:** mantener "*embedding*" en cursiva (anglicismo no traducido), "*chunking*" en cursiva, "*re-ranking*" con guion. El término "vectorización" es el más usado en español académico para *embedding generation*.

---

**Documento generado el 2026-05-04 a partir del análisis del repositorio en `/home/angel/InterviewSimulator/`.** Las afirmaciones sobre la implementación son verificables en el código fuente referenciado en §4; las afirmaciones teóricas se respaldan en las referencias §7, todas con URL persistente.
