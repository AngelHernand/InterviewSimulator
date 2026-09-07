# Modelos del módulo de voz (MS4)

Esta carpeta **no se versiona**: pesa cerca de 600 MB. Va como *bind mount* al
contenedor `voz-api`, igual que `./data/qdrant` para Qdrant.

| Carpeta | Qué es | Peso |
|---|---|---|
| `supertonic/` | Supertonic 3 int8 — síntesis de voz, 10 estilos, 44.1 kHz | ~129 MB |
| `ggml-small.bin` | Whisper small — reconocimiento. Se descarga solo si falta | ~466 MB |

## Cómo poblarla

```bash
# Síntesis: Supertonic 3 (el .tar.bz2 trae los cuatro .onnx + tts.json + voice.bin)
curl -L -O https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/sherpa-onnx-supertonic-3-tts-int8-2026-05-11.tar.bz2
tar -xf sherpa-onnx-supertonic-3-tts-int8-2026-05-11.tar.bz2
mv sherpa-onnx-supertonic-3-tts-int8-2026-05-11 supertonic
```

El modelo de Whisper no hace falta bajarlo a mano: si `ggml-small.bin` no está,
el servicio lo descarga al primer arranque. Ponerlo aquí solo evita esa espera.

## Notas

- **Licencias:** los pesos de Supertonic son OpenRAIL-M (uso académico y de
  investigación permitido, con anexo de usos prohibidos). El binario nativo de
  sherpa-onnx embebe espeak-ng, que es GPL-3.0. Ambas cosas hay que citarlas en
  el reporte y tenerlas presentes si el simulador llegara a distribuirse.
- **Acento:** las 10 voces de Supertonic son estilos compartidos entre los 31
  idiomas que soporta; el proveedor no declara locale. El acento se verificó de
  oído, no está documentado.
