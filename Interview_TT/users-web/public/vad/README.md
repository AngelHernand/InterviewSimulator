# Assets del detector de actividad de voz (VAD)

Copias de archivos que vienen en `node_modules`; se versionan porque nginx los
sirve como estáticos y el contenedor del frontend no tiene `node_modules`.

Solo están los que el navegador pide de verdad, comprobado mirando las
peticiones de red:

| Archivo | De dónde sale | Para qué |
|---|---|---|
| `silero_vad_legacy.onnx` | `@ricky0123/vad-web/dist` | El modelo que decide si hay voz |
| `ort-wasm-simd-threaded.mjs` | `onnxruntime-web/dist` | Cargador del runtime |
| `ort-wasm-simd-threaded.wasm` | `onnxruntime-web/dist` | El runtime |
| `vad.worklet.bundle.min.js` | `@ricky0123/vad-web/dist` | Worklet que procesa el audio |

**No se incluyen** las variantes `jsep` (22 MB, son el proveedor de WebGPU y no
se usan: corremos en WASM sobre CPU) ni `silero_vad_v5.onnx`, porque el código
fija `model: 'legacy'` a propósito — la v5 tiene el issue abierto #262 que la
degrada justo con voz baja.

Para regenerarlos tras un `npm install`:

```bash
npm run vad:assets
```

**Nota de nginx:** el `.mjs` necesita servirse con tipo MIME `text/javascript` o
el navegador se niega a importarlo y onnxruntime falla con "no available backend
found". Ya está resuelto en `nginx.conf`; si algún día se cambia ese archivo, no
se quite ese bloque.
