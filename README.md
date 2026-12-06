# Steam Sentiment Analysis — API

API REST en .NET 8 que extrae las reseñas de un juego desde la Web API oficial de Steam, las
almacena sin duplicados en MongoDB, clasifica cada una según su **relevancia** y su
**sentimiento hacia el juego**, calcula estadísticas y genera **informes PDF** con QuestPDF.

Es el backend de [`steam-sentiment-analysis-wpa`](../steam-sentiment-analysis-wpa), el dashboard en React.
Además, aplica a cada reseña los **tres modelos del cuaderno `ScriptModelos/ComentariosSteam.ipynb`**
(léxico, TF-IDF + regresión logística y Transformer) a través del servicio Python
[`steam-sentiment-analysis-models`](../steam-sentiment-analysis-models), y los compara.

---

## Contenido

1. [Arquitectura y tecnologías](#arquitectura-y-tecnologías)
2. [Estructura de carpetas](#estructura-de-carpetas)
3. [Requisitos](#requisitos)
4. [Configuración](#configuración)
5. [Ejecución en desarrollo](#ejecución-en-desarrollo)
6. [Endpoints](#endpoints)
7. [Extracción de reseñas de Steam](#extracción-de-reseñas-de-steam)
8. [Deduplicación](#deduplicación)
9. [Análisis de relevancia y sentimiento](#análisis-de-relevancia-y-sentimiento)
   * [Los tres modelos del cuaderno](#los-tres-modelos-del-cuaderno)
10. [Estadísticas](#estadísticas)
11. [Reportes PDF](#reportes-pdf)
12. [Pruebas](#pruebas)
13. [Despliegue con Docker](#despliegue-con-docker)
14. [Integración con el frontend](#integración-con-el-frontend)

---

## Arquitectura y tecnologías

| Capa | Tecnología |
|------|------------|
| Framework | ASP.NET Core 8 (controladores + Swagger) |
| Base de datos | MongoDB (driver `MongoDB.Driver` 3.9) |
| Fuente de datos | Steam Web API `IUserReviewsService/GetAppReviews/v1` (gratuita, sin API key) y `store.steampowered.com/api/appdetails` |
| Análisis de texto | `SentimentAnalyzer.Onnx.Multilingual` 3.0 (DistilBERT multilingüe sobre ONNX Runtime, se ejecuta en local) + léxico bilingüe propio |
| Reportes | QuestPDF 2024.10.4 (licencia Community) con gráficos SVG vectoriales |
| Modelos del cuaderno | Servicio Python `steam-sentiment-analysis-models` (FastAPI): `sentiment-analysis-spanish`, scikit-learn + NLTK y pysentimiento |
| Scraping auxiliar | HtmlAgilityPack (búsqueda en la tienda y respaldo del detalle del juego) |
| Pruebas | xUnit v3 |

Flujo de datos:

```
Steam Web API ──► SteamReviewsClient ──► ReviewSyncService ─┬─► ReviewAnalyzer (relevancia + sentimiento)
   (paginación por cursor,                (cola en segundo    └─► CommentRepository (upsert por id de Steam)
    reintentos, 429/5xx)                   plano, 1 juego a la vez)            │
                                                                               ▼
   Dashboard React ◄── Controllers ◄── GameStatisticsService ◄──────────── MongoDB
                              └──────── ReportService (QuestPDF) ◄───────────┘
```

* `Controllers/` expone la API HTTP.
* `Services/Sync/` contiene la cola (`ReviewSyncCoordinator`), el servicio en segundo plano
  (`ReviewSyncWorker`) y el flujo de sincronización (`ReviewSyncService`).
* `Services/Analysis/` contiene la normalización de texto, el clasificador de relevancia, el léxico,
  el envoltorio del modelo DistilBERT y la combinación de señales (`ReviewAnalyzer`).
* `Services/GameStatisticsService.cs` calcula todas las cifras a partir de MongoDB; lo usan tanto
  los endpoints como los reportes, así que el dashboard y el PDF muestran exactamente lo mismo.
* `Services/Reports/` contiene los documentos QuestPDF y el generador de gráficos SVG.

## Estructura de carpetas

```
steam-sentiment-analysis-api/
├── Dockerfile
├── .github/workflows/ci-cd.yml        # build de la imagen y despliegue por SSH
├── SteamSentimentAnalysis.sln
├── SteamSentimentAnalysis/
│   ├── Program.cs                     # registro de servicios, CORS, Swagger, licencia QuestPDF
│   ├── appsettings.json
│   ├── SteamSentimentAnalysis.http    # peticiones de ejemplo
│   ├── Context/MongoDbContext.cs      # colecciones e índices
│   ├── Controllers/                   # Comment, Game, Sentiment, Report
│   ├── DTOs/
│   ├── Entities/                      # Comment, GameInfo, etiquetas de sentimiento/relevancia
│   ├── Helpers/                       # settings y validación de App IDs
│   ├── Repositories/                  # CommentRepository, GameRepository
│   └── Services/
│       ├── Analysis/                  # TextNormalizer, OpinionLexicon, RelevanceClassifier,
│       │                              # TextSentimentModel, ReviewAnalyzer
│       ├── Reports/                   # GameReportDocument, RankingReportDocument, SvgCharts, ReportTheme
│       ├── Models/                    # cliente del servicio Python, aplicación de los 3 modelos
│       │                              # y comparativa (ModelComparisonBuilder)
│       ├── Steam/SteamReviewsClient.cs
│       ├── Sync/                      # coordinador, worker y servicio de sincronización
│       ├── CommentService.cs  GameService.cs  SentimentService.cs
│       ├── GameStatisticsService.cs  InsightBuilder.cs  Statistics.cs  ReportService.cs
└── SteamSentimentAnalysis.Tests/      # pruebas unitarias y de integración (MongoDB)
```

## Requisitos

* [.NET SDK 8](https://dotnet.microsoft.com/download) o superior (el proyecto apunta a `net8.0`).
* MongoDB 6 o superior (local, Docker o Atlas).
* Conexión a internet para consultar Steam.
* ~300 MB libres: la primera vez que se analiza una reseña, el paquete
  `SentimentAnalyzer.Onnx.Multilingual` descarga el modelo DistilBERT (~270 MB) desde las releases de
  GitHub del proyecto y lo guarda en `%LOCALAPPDATA%\SentimentAnalyzer\models` (Windows) o
  `~/.local/share/SentimentAnalyzer/models` (Linux). A partir de ahí funciona sin conexión.
  Si la descarga falla, la API sigue funcionando con el léxico bilingüe como respaldo y lo indica en
  las estadísticas (`analysisEngine`).

## Configuración

`appsettings.json`:

```json
"MongoDbSettings": {
  "DatabaseName": "SteamSentimentAnalysisDb",
  "CommentsCollectionName": "Comments",
  "GamesCollectionName": "Games"
},
"SteamReviews": {
  "Language": "spanish",
  "PageSize": 100,
  "MaxReviewsPerSync": 5000,
  "DelayBetweenRequestsMs": 1000,
  "MaxRetries": 5,
  "RequestTimeoutSeconds": 30
}
```

La cadena de conexión **no** está en el repositorio. Defínela con una variable de entorno
(los `__` equivalen a `:` en la configuración de .NET):

```powershell
$env:MongoDbSettings__ConnectionString = "mongodb://localhost:27017"
```

o en un `appsettings.Development.json` (ignorado por git):

```json
{ "MongoDbSettings": { "ConnectionString": "mongodb://localhost:27017" } }
```

| Clave | Descripción |
|-------|-------------|
| `MongoDbSettings:ConnectionString` | **Obligatoria.** Cadena de conexión de MongoDB. |
| `SteamReviews:Language` | Idioma de las reseñas a extraer (código de Steam: `spanish`, `latam`, `english`, `all`…). Si se cambia, el histórico de cada juego se vuelve a recorrer. |
| `SteamReviews:PageSize` | Reseñas por petición (máx. 100, el límite de Steam). |
| `SteamReviews:MaxReviewsPerSync` | Reseñas descargadas como máximo por sincronización (ver más abajo). |
| `SteamReviews:DelayBetweenRequestsMs` | Pausa entre páginas para no superar el límite de peticiones. |
| `SteamReviews:MaxRetries` | Reintentos ante timeouts, HTTP 429 y 5xx (espera exponencial, respeta `Retry-After`). |
| `SteamReviews:RequestTimeoutSeconds` | Tiempo máximo de cada petición. |
| `ModelService:Enabled` | Activa los tres modelos del cuaderno (por defecto `true`). |
| `ModelService:BaseUrl` | URL del servicio Python de modelos (por defecto `http://localhost:8000`). |
| `ModelService:BatchSize` | Reseñas por petición al servicio (100). |
| `ModelService:TimeoutSeconds` | Tiempo máximo por petición al servicio (300). |

La base de datos y las colecciones se crean solas. Los índices (incluido el índice único de
deduplicación) se crean al arrancar la API.

## Ejecución en desarrollo

```powershell
cd steam-sentiment-analysis-api
dotnet restore
$env:MongoDbSettings__ConnectionString = "mongodb://localhost:27017"
dotnet run --project SteamSentimentAnalysis --launch-profile http
```

* API: `http://localhost:5181`
* Swagger: `http://localhost:5181/swagger`
* `SteamSentimentAnalysis/SteamSentimentAnalysis.http` contiene peticiones de ejemplo.

Si no tienes MongoDB instalado, puedes levantar uno con Docker:

```powershell
docker run -d --name mongo -p 27017:27017 mongo:8
```

## Endpoints

| Método | Ruta | Descripción |
|--------|------|-------------|
| GET | `/api/game/list?search=` | Busca juegos en la tienda de Steam (máx. 20). |
| GET | `/api/game?gameId=` | Detalle del juego (API `appdetails`; respaldo: scraping de la página). |
| POST | `/api/comment/sync?gameId=` | Encola la extracción de reseñas. Responde `202` con el estado; si ya hay una en curso, devuelve esa. |
| POST | `/api/comment/sync/pause?gameId=` | Pausa la extracción en curso de forma segura. Para reanudar desde el mismo punto se vuelve a llamar a `POST /api/comment/sync`. |
| GET | `/api/comment/sync-status?gameId=` | Progreso: estado (`Idle`, `Queued`, `Running`, `Paused`, `Completed`, `Failed`), si se está pausando, fase, páginas, reseñas nuevas/actualizadas, almacenadas, total en Steam, pendientes, reintentos y errores. |
| GET | `/api/comment/list?gameId=&page=&pageSize=&sentiment=&search=&startDate=&endDate=&sort=` | Reseñas almacenadas paginadas. `sentiment`: `Positive`, `Neutral`, `Negative`, `Irrelevant`. `sort`: `recent`, `helpful`, `hours`. Si el juego nunca se sincronizó, encola su extracción. |
| GET | `/api/comment/highlights?gameId=&limit=` | Reseñas más votadas como útiles para cada sentimiento. |
| GET | `/api/sentiment/stats?gameId=&startDate=&endDate=` | Estadísticas completas del juego (ver [Estadísticas](#estadísticas)). |
| GET | `/api/sentiment/histogram?gameId=&startDate=&endDate=` | Histograma de horas jugadas (clases logarítmicas). |
| GET | `/api/sentiment/ranked` | Juegos analizados ordenados por el límite inferior de Wilson. |
| GET | `/api/sentiment/top?gameId=&startDate=&endDate=` | Los 10 textos más repetidos entre reseñas relevantes (`gameId` opcional). |
| GET | `/api/report/game?gameId=&startDate=&endDate=` | Informe estadístico del juego en PDF. |
| GET | `/api/report/ranking` | Informe comparativo de todos los juegos en PDF. |
| GET | `/api/models/status` | Estado del servicio de los tres modelos (nunca falla: indica si no responde). |

Las fechas se envían como `yyyy-MM-dd`; la fecha final es inclusiva.

## Extracción de reseñas de Steam

### Fuente: Web API oficial

Se usa el endpoint gratuito y documentado por Valve
`GET https://api.steampowered.com/IUserReviewsService/GetAppReviews/v1/?input_json={...}`,
que **no requiere API key**. Sustituye a:

* el scraping de `steamcommunity.com/app/{id}/reviews`, que solo veía las reseñas que la web carga
  con el scroll infinito (la versión anterior se detenía en ~50 reseñas);
* el antiguo endpoint `store.steampowered.com/appreviews/{id}?json=1`, retirado por Valve el
  22/10/2026 (ahora responde con una redirección 302 a la portada de la tienda).

Parámetros usados: `filter = 1` (Recent, de la más nueva a la más antigua: es el único orden que
permite recorrer *todas* las reseñas y llegar al final), `review_type = 0` (todas),
`purchase_type = 1` (todas las compras), `languages = [SteamReviews:Language]`,
`num_per_page = 100` y `filter_offtopic_activity = false` (se incluye la actividad marcada como
«review bombing»; el clasificador de relevancia decide después).

### Paginación

Cada respuesta incluye un `cursor` que se envía en la siguiente petición. Steam no indica
explícitamente el final, así que la extracción termina cuando llega una página vacía o se repite
un cursor. La primera página incluye `query_summary.total_reviews`, que se usa para informar
cuántas reseñas quedan pendientes.

Cada sincronización hace, en este orden:

1. **Completar huecos**: si una sincronización incremental anterior se cortó por el límite, continúa
   desde el cursor guardado (`GapCursor`).
2. **Reseñas nuevas**: recorre desde la más reciente y se detiene en la primera página que no
   aporta reseñas nuevas, evitando peticiones innecesarias.
3. **Histórico**: continúa hacia reseñas más antiguas desde `BackfillCursor`. El cursor se guarda en
   MongoDB después de cada página, así que una extracción interrumpida se reanuda donde quedó.
4. **Re-análisis**: vuelve a analizar las reseñas almacenadas con una versión anterior del algoritmo.

**Límite técnico (`MaxReviewsPerSync`, 5.000 por defecto).** Hay juegos con cientos de miles de
reseñas: descargar todas en una sola ejecución supondría miles de peticiones (~1 s cada una más la
pausa) y horas de inferencia. Con el límite, cada sincronización tarda unos minutos y las siguientes
continúan el histórico hasta completarlo. El estado (`/sync-status` y el panel del dashboard)
muestra las reseñas almacenadas, las disponibles en Steam y las pendientes.

### Pausar y reanudar

`POST /api/comment/sync/pause` detiene la extracción sin perder nada:

* Si el trabajo aún estaba en cola, se retira de la cola.
* Si se está ejecutando, se cancela de forma cooperativa: la petición HTTP o la espera en curso se
  interrumpe al momento, y durante el análisis se comprueba antes de cada reseña. Las páginas ya
  guardadas se conservan; la página que se estaba analizando no se guarda a medias y se vuelve a pedir
  al reanudar.
* El punto de reanudación está siempre en MongoDB: `BackfillCursor` para el histórico y `GapCursor`
  para las reseñas nuevas (se actualiza tras cada página), así que reanudar no deja huecos ni duplica
  reseñas.
* El juego queda con estado `Paused` y no se vuelve a encolar automáticamente al consultar sus
  reseñas. Si se pide reanudar mientras todavía se está pausando, se reanuda al terminar de pausarse.
* Si el servidor se detiene a mitad de una sincronización, el estado se guarda igual que en una pausa.

### Errores y límites de peticiones

* Timeouts, errores de red, HTTP 429 y 5xx se reintentan hasta `MaxRetries` veces con espera
  exponencial (2 s, 4 s, 8 s… máx. 60 s) más una variación aleatoria, respetando `Retry-After`.
* Otros 4xx no se reintentan.
* Entre páginas se espera `DelayBetweenRequestsMs`.
* La cola procesa un juego a la vez, y un mismo juego no puede sincronizarse dos veces a la vez.
* Si una sincronización falla, el error se guarda en el juego (`LastSyncError`) y se muestra en el
  dashboard; lo ya almacenado se conserva.

### Validación y normalización

Por cada reseña se descartan las que no tienen `recommendationid`, se decodifican entidades HTML, se
eliminan etiquetas BBCode (`[b]`, `[h1]`, `[spoiler]`, `[url=…]`…) y URLs, se normalizan espacios y
saltos de línea, y las citas `[quote]` (palabras de otros usuarios) se separan del texto del autor.
Se guardan la fecha de creación y de edición, las horas jugadas al reseñar y totales, el voto
(recomienda / no recomienda), los votos de utilidad, el idioma y el tipo de compra.

## Deduplicación

La deduplicación está garantizada **en la base de datos**, no solo en el código:

* El `_id` de cada documento es el `recommendationid` de Steam (único por definición).
* Además existe un **índice único** `ux_steam_review_id` sobre `SteamReviewId`.
* Las escrituras son **upserts** (`ReplaceOne` con `IsUpsert`) en lotes no ordenados: insertar dos
  veces la misma reseña la actualiza, nunca la duplica.
* Si dos upserts concurrentes chocan con el índice (error 11000), se repiten como reemplazo.
* Antes de analizar, se consulta en bloque qué reseñas de la página ya existen: las que no han
  cambiado (misma fecha de edición y misma versión de análisis) no se vuelven a procesar; las que el
  autor editó se actualizan conservando su fecha de inserción.
* Dentro de una misma ejecución se descartan las reseñas repetidas entre páginas.

**Migración del esquema anterior.** Los comentarios guardados por la versión basada en scraping no
tienen id de Steam ni fecha (su `_id` era un hash del texto). Cuando se sincroniza un juego, esos
documentos se eliminan y se sustituyen por los de la API, porque de lo contrario la misma reseña
quedaría almacenada dos veces.

## Análisis de relevancia y sentimiento

Cada reseña se clasifica en dos dimensiones (`Services/Analysis/`).

### 1. Relevancia: ¿habla del juego?

`RelevanceClassifier` descarta y etiqueta:

| Motivo | Ejemplos |
|--------|----------|
| `Empty` — sin texto | «.», «:)» |
| `Spam` — spam o arte ASCII | dibujos con caracteres braille/bloques, palabras repetidas |
| `ReplyToUsers` — dirigido a otros usuarios | «@pepe tu comentario no tiene sentido» |
| `InsufficientContext` — sin contexto | «Virginia», «xd», «a» |
| `OffTopic` — fuera de tema | bromas sin relación con el juego |

Además, de las reseñas relevantes se eliminan las frases dirigidas a otros usuarios o que reproducen
opiniones ajenas («la gente dice que es malo, **pero** a mí me encanta» → se analiza solo «a mí me
encanta») y las citas `[quote]`.

Las reseñas no clasificables reciben la categoría `Irrelevant` y **no cuentan** en los porcentajes
de sentimiento.

### 2. Sentimiento hacia el juego

`ReviewAnalyzer` combina tres señales independientes:

1. **Modelo DistilBERT multilingüe** (local, ONNX). Medido sobre reseñas reales en español, el modelo
   asigna ≈ 0,6 a textos sin carga emocional (sesgo positivo), por lo que su salida se recalibra
   tomando 0,6 como punto neutro. Las reseñas largas se evalúan por su inicio y su final (límite de
   512 tokens).
2. **Léxico bilingüe** (español/inglés) con jerga habitual («juegazo», «piola», «una mierda»),
   raíces para faltas de ortografía («exelente», «bugeado»), manejo de negaciones («no es bueno»),
   alargamientos («buenooo»), calificaciones explícitas («7/10», «4 de 10») y detección de opiniones
   mixtas («buenos gráficos, pero…»). El modelo y el léxico pesan lo mismo en la polaridad del texto.
3. **Recomendación explícita del autor** en Steam (pulgar arriba/abajo): es su postura hacia el juego.

Reglas de decisión:

| Situación | Resultado |
|-----------|-----------|
| El texto es claramente polar y coincide con el voto | Esa polaridad, confianza alta |
| El texto es claramente polar y **contradice** el voto (sarcasmo, ironía, quejas a terceros) | Prevalece el voto; se marca `ToneConflict` y, si hay marcadores («/s», «10/10 would…», «🙄»…), `SarcasmSuspected` |
| Aspectos positivos y negativos equilibrados unidos por un contraste | `Neutral` |
| Texto descriptivo sin polaridad ni términos de opinión | `Neutral` |
| Texto con polaridad débil | Decide el voto, confianza baja |

Se guarda también una puntuación continua en [−1, 1] (`SentimentScore = 0,6·voto + 0,4·texto`), la
confianza, la polaridad del texto y la versión del algoritmo (`AnalysisVersion`). Si el algoritmo
cambia, se incrementa la versión y la siguiente sincronización re-analiza lo almacenado.

Como control de calidad, las estadísticas incluyen la **concordancia** entre la polaridad del texto y
el voto del autor (≈ 94 % en las pruebas con reseñas reales en español).

**Alternativas evaluadas.** Se valoró sustituir el modelo por uno de 3 clases más grande (p. ej.
XLM-RoBERTa) ejecutado con ONNX Runtime, pero requiere implementar su tokenizador SentencePiece en
.NET y triplica el tamaño del modelo. Las APIs en la nube (de pago) se descartaron. La combinación
actual es gratuita, se ejecuta en local y aprovecha la señal más fiable disponible: la recomendación
del propio autor.

### Los tres modelos del cuaderno

El cuaderno `ScriptModelos/ComentariosSteam.ipynb` define tres modelos de complejidad creciente. Se
ejecutan en el servicio Python `steam-sentiment-analysis-models` (son librerías de Python) con el mismo
código y parámetros del cuaderno:

| Nivel | Modelo | Cómo se aplica |
|-------|--------|----------------|
| 1 | Léxico (`sentiment-analysis-spanish`, positivo si > 0,5) | A cada reseña nueva o editada, página a página durante la sincronización. |
| 2 | TF-IDF + regresión logística (scikit-learn) | Al terminar la sincronización se entrena con las reseñas del juego (etiqueta: recomendación de Steam; 80 % entrenamiento, 20 % prueba, `random_state=42`) y predice todas. Se reentrena cuando hay reseñas nuevas. Requiere al menos 30 reseñas con texto y 5 de cada clase. |
| 3 | Transformer RoBERTuito (pysentimiento) | Igual que el léxico; distingue positivo, neutral y negativo. |

Los resultados se guardan en cada reseña (`Models.Lexicon`, `Models.TfIdf`, `Models.Transformer`) y la
información del último entrenamiento de TF-IDF en el juego (`TfIdfModel`). Las reseñas que ya estaban
almacenadas se analizan en la fase «Analizando con los 3 modelos» de la siguiente sincronización.

Son **adicionales**: no cambian el análisis combinado del sistema (relevancia + sentimiento) ni sus
estadísticas. Si el servicio no responde, la sincronización continúa sin ellos, muestra un aviso y la
siguiente sincronización completa lo pendiente.

**Comparativa (`stats.models`).** Igual que el cuaderno, la referencia es la recomendación del autor en
Steam. Para que la comparación sea justa, los tres modelos se evalúan sobre el **20 % de prueba de
TF-IDF** (reseñas que TF-IDF no vio al entrenar). Se calculan exactitud, exactitud sin neutrales,
precisión, recall y F1 de cada clase y **F1 macro**; una predicción neutral cuenta como fallo porque la
referencia es binaria. El mejor modelo se elige por F1 macro, porque con clases desbalanceadas (en
muchos juegos más del 90 % recomienda) un modelo que responde siempre «positivo» tiene una exactitud
alta sin distinguir nada. También se incluyen la distribución de cada modelo, la concordancia entre
pares y el porcentaje de reseñas en las que coinciden los tres. El informe PDF del juego tiene la
sección «9. Comparativa de modelos de análisis».

## Estadísticas

`GET /api/sentiment/stats` devuelve, para el rango de fechas indicado:

* Cobertura: reseñas almacenadas, total informado por Steam, pendientes y porcentaje cubierto.
* Conteos y porcentajes de positivo/neutral/negativo (sobre relevantes) y de no clasificables.
* Límite inferior de Wilson (95 %) de la proporción positiva.
* Porcentaje de recomendaciones en Steam y concordancia texto–voto.
* Estadística descriptiva de la puntuación y de las horas (n, media, mediana, desviación estándar
  muestral, cuartiles, mínimo, máximo, coeficiente de variación).
* Índice de polarización (|puntuación| > 0,6) y correlación de Pearson horas–puntuación.
* Evolución temporal (por día, semana o mes según el rango) con conteos por sentimiento y % positivo.
* Sentimiento por grupos de horas jugadas, histograma de la puntuación, motivos de irrelevancia e idiomas.
* Resumen ejecutivo y conclusiones redactadas a partir de los datos (`InsightBuilder`), que solo se
  emiten si hay datos suficientes para sostenerlas.

El ranking (`/api/sentiment/ranked`) usa una agregación de MongoDB por juego y ordena por el límite
inferior de Wilson, que penaliza los juegos con pocas reseñas.

## Reportes PDF

Se generan con **QuestPDF** (licencia Community, configurada en `Program.cs`):

* **Informe del juego** (`/api/report/game`): portada con título, juego, imagen, periodo y fecha de
  generación; resumen ejecutivo con indicadores; datos y metodología; distribución de sentimientos;
  comparativa Steam vs. análisis; evolución temporal; sentimiento por horas jugadas; estadística
  descriptiva con histograma; relevancia; reseñas representativas; conclusiones. Secciones numeradas,
  figuras y tablas numeradas, encabezado y pie con «Página X de Y».
* **Ranking comparativo** (`/api/report/ranking`): metodología, gráfico de la puntuación de Wilson,
  distribución del sentimiento por juego y tabla comparativa.

Los gráficos se generan como **SVG vectorial** (`Services/Reports/SvgCharts.cs`) y QuestPDF los dibuja
como vectores, por lo que se ven nítidos a cualquier zoom o resolución de impresión. La tipografía es
Lato, incluida en el paquete de QuestPDF. Todas las cifras provienen de `GameStatisticsService`, la
misma fuente que el dashboard.

> Nota de versión: la versión indicada inicialmente (2024.10.5) no existe en NuGet; se usa
> **2024.10.4**, el último parche publicado de esa línea.

## Pruebas

```powershell
cd steam-sentiment-analysis-api
dotnet test
```

* Pruebas unitarias: normalización de texto, léxico, relevancia, reglas de combinación del análisis
  (con un modelo simulado, sin descargar DistilBERT), estadística, generación de SVG, la lógica de
  pausa/reanudación de la cola de sincronización y las métricas de la comparativa de modelos.
* `global.json` activa el ejecutor `Microsoft.Testing.Platform`, necesario para `dotnet test` con el
  SDK de .NET 10 (los SDK anteriores lo ignoran).
* Pruebas de integración de deduplicación contra MongoDB (re-extracción, edición, upserts
  concurrentes y rechazo por el índice único). Se ejecutan si se define `MONGO_TEST_CONNECTION`;
  crean una base de datos temporal y la eliminan al terminar:

```powershell
$env:MONGO_TEST_CONNECTION = "mongodb://localhost:27017"
dotnet test
```

## Despliegue con Docker

```powershell
docker build -t steam-sentiment-api .
docker run -d -p 5002:8080 -e "MongoDbSettings__ConnectionString=mongodb://host.docker.internal:27017" steam-sentiment-api
```

El workflow `.github/workflows/ci-cd.yml` construye la imagen, la publica en GitHub Container Registry
y la despliega por SSH con la cadena de conexión del secreto `DB_CONNECTION_STRING`. Dentro del
contenedor el modelo DistilBERT se descarga la primera vez que se analiza una reseña.

## Integración con el frontend

El dashboard (`steam-sentiment-analysis-wpa`) consume esta API mediante `VITE_API_URL`
(por ejemplo `http://localhost:5181/api`). CORS permite cualquier origen y expone la cabecera
`Content-Disposition` para que el navegador use el nombre de archivo de los PDF.

Para ejecutar los tres proyectos:

1. Arranca MongoDB.
2. Arranca el servicio de modelos (`steam-sentiment-analysis-models`, ver su README):
   `uvicorn app.main:app --port 8000`. Es opcional: sin él, todo funciona salvo los tres modelos.
3. Arranca la API (sección [Ejecución en desarrollo](#ejecución-en-desarrollo)).
4. En `steam-sentiment-analysis-wpa`: `npm install`, crea `.env` a partir de `.env.example` y ejecuta `npm run dev`.
5. Abre `http://localhost:5173`, busca un juego y espera a que se descarguen sus reseñas.
