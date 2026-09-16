# Modelos del módulo de voz (MS4)

Esta carpeta **no se versiona**: pesa cerca de 1.3 GB. Va como *bind mount* al
contenedor `voz-api`, igual que `./data/qdrant` para Qdrant.

| Carpeta | Qué es | Peso |
|---|---|---|
| `supertonic/` | Supertonic 3 int8 — síntesis de voz, 10 estilos, 44.1 kHz | ~129 MB |
| `ggml-small.bin` | Whisper small — reconocimiento. Se descarga solo si falta | ~466 MB |
| `nemotron/` | Nemotron 3.5 ASR streaming 0.6B int8, fragmentos de 560 ms — texto en vivo mientras el candidato habla | ~653 MB (descarga de ~475 MB) |

## Cómo poblarla

```bash
# Síntesis: Supertonic 3 (el .tar.bz2 trae los cuatro .onnx + tts.json + voice.bin)
curl -L -O https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/sherpa-onnx-supertonic-3-tts-int8-2026-05-11.tar.bz2
tar -xf sherpa-onnx-supertonic-3-tts-int8-2026-05-11.tar.bz2
mv sherpa-onnx-supertonic-3-tts-int8-2026-05-11 supertonic
```

```bash
# Texto en vivo: Nemotron 3.5 ASR streaming (encoder, decoder, joiner y tokens.txt)
curl -L -o nemotron.tar.bz2 https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-nemotron-3.5-asr-streaming-0.6b-560ms-int8-2026-06-11.tar.bz2
tar -xf nemotron.tar.bz2
mv sherpa-onnx-nemotron-3.5-asr-streaming-0.6b-560ms-int8-2026-06-11 nemotron
rm nemotron.tar.bz2
```

Si `nemotron/` no está, el servicio arranca igual y la entrevista funciona sin el
texto en vivo: el ticket responde 400 y el navegador deja de intentarlo.

El modelo de Whisper no hace falta bajarlo a mano: si `ggml-small.bin` no está,
el servicio lo descarga al primer arranque. Ponerlo aquí solo evita esa espera.

## Notas

- **Licencias:** los pesos de Supertonic son OpenRAIL-M (uso académico y de
  investigación permitido, con anexo de usos prohibidos). El binario nativo de
  sherpa-onnx embebe espeak-ng, que es GPL-3.0. Ambas cosas hay que citarlas en
  el reporte y tenerlas presentes si el simulador llegara a distribuirse.
- **Licencia de Nemotron:** OpenMDW-1.1 (NVIDIA). Hay que citarla junto con las
  anteriores.
- **Texto en vivo ≠ transcripción guardada:** Nemotron solo alimenta la vista
  previa en pantalla. Lo que se guarda y se manda al entrevistador sigue siendo la
  transcripción de Whisper al terminar el turno. El idioma se fija por conexión
  (`Voz:EnVivo:Idioma`, por omisión `es-US`). Medido en esta laptop con 2 hilos:
  unas 3.8 veces más rápido que el tiempo real, primer texto a ~2 s de empezar a
  hablar, y unos 0.8 GB más de RAM en `voz-api`.
- **Acento:** las 10 voces de Supertonic son estilos compartidos entre los 31
  idiomas que soporta; el proveedor no declara locale. El acento se verificó de
  oído, no está documentado.
