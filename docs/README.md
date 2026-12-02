# Material de la documentación

| Archivo | Contenido |
|---|---|
| `pulsedash-demo.mp4` | Recorrido de 2 minutos sobre la demo: guía del tablero, guía del editor, armado de un indicador y resultado. |
| `pulsedash-indicador.gif` | Fragmento del video con el armado de un indicador (portada del README). |
| `record-video.mjs` | Script de Playwright que graba el recorrido. |

## Volver a grabar el video

Con la demo levantada (`sh demo/start.sh`), desde la carpeta del proyecto:

```bash
docker run --rm --network pulsedash-demo_default -v "$PWD/docs:/work" -w /work \
  mcr.microsoft.com/playwright:v1.49.1-noble \
  sh -c "npm init -y >/dev/null && npm i -s playwright@1.49.1 && node record-video.mjs"
```

El video queda en `docs/raw/` (WebM). Para convertirlo a MP4:

```bash
docker run --rm -v "$PWD/docs:/work" -w /work jrottenberg/ffmpeg:6.1-alpine \
  -i raw/<archivo>.webm -c:v libx264 -pix_fmt yuv420p -crf 26 -movflags +faststart pulsedash-demo.mp4
```

El script agrega un indicador a la demo; para volver al estado inicial, recrear la demo (`down -v` y `demo/start.sh`).
