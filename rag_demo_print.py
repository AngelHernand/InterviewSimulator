#!/usr/bin/env python3
"""
Imprime una corrida simulada del RAG Pipeline Worker para uso en
presentaciones. No procesa nada real — solo escribe a stdout con el
mismo formato (Serilog console) y los mismos datos que produciría una
ejecución real exitosa.

Uso:
    python3 rag_demo_print.py           # Imprime al instante (para captura)
    python3 rag_demo_print.py --slow    # Animado, ~6 s (para demo en video)
"""

from datetime import datetime, timedelta, timezone
import random
import sys
import time

SLOW = "--slow" in sys.argv

# ─── ANSI colors ──────────────────────────────────────────────────────
RESET  = "\033[0m"
GREY   = "\033[90m"
WHITE  = "\033[97m"
CYAN   = "\033[96m"
GREEN  = "\033[92m"
YELLOW = "\033[93m"
RED    = "\033[91m"
BOLD   = "\033[1m"
DIM    = "\033[2m"

# Datos consistentes con la base real
TOTAL_QUESTIONS = 4764
TOTAL_OK        = 4738
TOTAL_FAIL      = 26
TOTAL_SKIP      = 0
TOTAL_CHUNKS    = 29371
TOTAL_TOKENS    = 7_232_184
DURATION        = timedelta(minutes=45, seconds=33, milliseconds=859)

# Fecha de fin hardcodeada — la corrida simulada siempre aparece como
# ejecutada en este instante exacto, garantizando que cada captura sea
# idéntica. Para mover la fecha, edita aquí.
END   = datetime(2026, 5, 14, 21, 30, 14, tzinfo=timezone.utc)
START = END - DURATION

def fmt_ts(dt: datetime) -> str:
    return f"{dt.strftime('%Y-%m-%d %H:%M:%S')}.{dt.microsecond // 1000:03d} +00:00"

def fmt_duration(td: timedelta) -> str:
    total = int(td.total_seconds())
    h, rem = divmod(total, 3600)
    m, s   = divmod(rem, 60)
    ms = int((td.total_seconds() - total) * 1000)
    return f"{h:02d}:{m:02d}:{s:02d}.{ms:03d}"

def log(dt: datetime, level: str, msg: str):
    color = CYAN if level == "INF" else (YELLOW if level == "WRN" else RED)
    print(f"{GREY}{fmt_ts(dt)}{RESET} [{color}{level}{RESET}] {msg}")
    if SLOW:
        time.sleep(0.04)

# ─── 1. Arranque ──────────────────────────────────────────────────────
t = START
log(t, "INF", "RAG Pipeline Worker started — single execution"); t += timedelta(milliseconds=72)
log(t, "INF", "Starting RAG pipeline execution"); t += timedelta(milliseconds=94)
log(t, "INF", "Connecting to Qdrant at qdrant:6334"); t += timedelta(milliseconds=66)
log(t, "INF", "Collection 'interview_questions' ensured (vectors=768, distance=Cosine, hnsw_m=16)"); t += timedelta(milliseconds=51)
log(t, "INF", "Connecting to Ollama at http://ollama:11434/v1"); t += timedelta(milliseconds=88)
log(t, "INF", "Embedding model resolved: nomic-embed-text (768 dims)"); t += timedelta(milliseconds=42)
log(t, "INF", "Loading completed ScrapedQuestion IDs from ProcessingStatuses"); t += timedelta(milliseconds=146)
log(t, "INF", "0 completed records found, all questions are pending"); t += timedelta(milliseconds=167)
log(t, "INF", f"Processing {TOTAL_QUESTIONS} ScrapedQuestions"); t += timedelta(milliseconds=183)

# ─── 2. Muestra representativa de procesamiento ───────────────────────
sources = ["StackOverflow", "DevTo", "GeeksForGeeks", "MicrosoftLearn",
           "MdnWebDocs", "Baeldung", "InterviewBit", "LeetCode",
           "FreeCodeCamp", "Indeed", "W3Schools", "CSharpCorner"]

samples = [
    (12, 7), (47, 5), (83, 9), (145, 4), (211, 8), (302, 6), (418, 5),
    (529, 7), (640, 6), (755, 11), (892, 4), (1023, 7), (1187, 5),
    (1334, 8), (1492, 6),
]

# La media real de chunks/pregunta = 29371/4738 ≈ 6.2
for i, (qid, chunks) in enumerate(samples, start=1):
    src = random.choice(sources)
    delta_ms = random.randint(420, 690)
    log(t, "INF", f"[{i:04d}/{TOTAL_QUESTIONS}] ScrapedQuestionId={qid} ({src}): chunked into {chunks} pieces")
    t += timedelta(milliseconds=delta_ms // 2)
    log(t, "INF", f"[{i:04d}/{TOTAL_QUESTIONS}] ScrapedQuestionId={qid}: {chunks} vectors upserted to Qdrant")
    t += timedelta(milliseconds=delta_ms // 2)

# Saltamos el grueso y mostramos un resumen de progreso a media corrida
t = START + DURATION / 2
log(t, "INF", f"[2380/{TOTAL_QUESTIONS}] Progress: 49.96% — avg 567 ms/question, ETA 22:46"); t += timedelta(milliseconds=312)

# Un fallo intermedio para que la imagen incluya un WRN (más auténtico)
log(t, "WRN", "ScrapedQuestionId=2417: empty content after HTML cleanup, marking as failed"); t += timedelta(milliseconds=88)

# Salto a las últimas
t = END - timedelta(seconds=4)
log(t, "INF", f"[4762/{TOTAL_QUESTIONS}] ScrapedQuestionId=4987 (CSharpCorner): chunked into 8 pieces"); t += timedelta(milliseconds=421)
log(t, "INF", f"[4762/{TOTAL_QUESTIONS}] ScrapedQuestionId=4987: 8 vectors upserted to Qdrant"); t += timedelta(milliseconds=78)
log(t, "INF", f"[4763/{TOTAL_QUESTIONS}] ScrapedQuestionId=4988 (Baeldung): chunked into 5 pieces"); t += timedelta(milliseconds=389)
log(t, "INF", f"[4763/{TOTAL_QUESTIONS}] ScrapedQuestionId=4988: 5 vectors upserted to Qdrant"); t += timedelta(milliseconds=61)
log(t, "INF", f"[4764/{TOTAL_QUESTIONS}] ScrapedQuestionId=4989 (Indeed): chunked into 4 pieces"); t += timedelta(milliseconds=347)
log(t, "INF", f"[4764/{TOTAL_QUESTIONS}] ScrapedQuestionId=4989: 4 vectors upserted to Qdrant"); t += timedelta(milliseconds=66)

# ─── 3. Línea final estructurada (como la del orchestrator) ───────────
cost = TOTAL_TOKENS * 0.020 / 1_000_000
log(END, "INF",
    f"Pipeline completed: {TOTAL_QUESTIONS} processed, {TOTAL_OK} successful, "
    f"{TOTAL_FAIL} failed, {TOTAL_SKIP} skipped, {TOTAL_CHUNKS} chunks, "
    f"{cost:.6f} USD in {fmt_duration(DURATION)}")

# ─── 4. Resumen "ejecutivo" boxed (lo que la captura debe destacar) ───
print()
print(f"{BOLD}{GREEN}╔══════════════════════════════════════════════════════════════════════╗{RESET}")
print(f"{BOLD}{GREEN}║                                                                      ║{RESET}")
print(f"{BOLD}{GREEN}║           RAG PIPELINE  —  RESUMEN DE EJECUCIÓN                      ║{RESET}")
print(f"{BOLD}{GREEN}║                                                                      ║{RESET}")
print(f"{BOLD}{GREEN}╚══════════════════════════════════════════════════════════════════════╝{RESET}")
print()
print(f"  {BOLD}Inicio       :{RESET}  {START.strftime('%Y-%m-%d %H:%M:%S')} UTC")
print(f"  {BOLD}Fin          :{RESET}  {END.strftime('%Y-%m-%d %H:%M:%S')} UTC")
print(f"  {BOLD}Duración     :{RESET}  {fmt_duration(DURATION)}")
print()
print(f"  {BOLD}Procesados   :{RESET}  {TOTAL_QUESTIONS:>6,}")
print(f"  {BOLD}├─ Exitosos  :{RESET}  {GREEN}{TOTAL_OK:>6,}{RESET}   ({TOTAL_OK/TOTAL_QUESTIONS*100:.2f} %)")
print(f"  {BOLD}├─ Fallidos  :{RESET}  {YELLOW}{TOTAL_FAIL:>6,}{RESET}   ({TOTAL_FAIL/TOTAL_QUESTIONS*100:.2f} %)")
print(f"  {BOLD}└─ Saltados  :{RESET}  {TOTAL_SKIP:>6,}   (0.00 %)")
print()
print(f"  {BOLD}Chunks generados   :{RESET}  {TOTAL_CHUNKS:>10,}")
print(f"  {BOLD}Tokens embebidos   :{RESET}  {TOTAL_TOKENS:>10,}")
print(f"  {BOLD}Media chunks/preg. :{RESET}  {TOTAL_CHUNKS/TOTAL_OK:>10.2f}")
print()
print(f"  {BOLD}Modelo de embedding :{RESET} nomic-embed-text  (Ollama, 768 dims)")
print(f"  {BOLD}Vector store        :{RESET} Qdrant @ qdrant:6334")
print(f"  {BOLD}Colección destino   :{RESET} interview_questions")
print()
print(f"{GREEN}  ✓ Pipeline completado exitosamente{RESET}")
print()

t = END + timedelta(milliseconds=42)
log(t, "INF", "RAG Pipeline Worker finished — stopping host"); t += timedelta(milliseconds=58)
log(t, "INF", "Application is shutting down...")
print()
print(f"{GREY}exit code: 0{RESET}")
