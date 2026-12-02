# Material de la documentación

| Archivo | Contenido |
|---|---|
| `pulsedash-demo.mp4` | Recorrido de unos 3 minutos sobre la demo: guía del tablero, guía del editor, armado de un indicador y resultado. Lleva subtítulos en español y música de fondo. |
| `pulsedash-demo.es.srt` | Los mismos subtítulos en un archivo aparte, para reproductores o plataformas que los muestran como opcionales. |
| `pulsedash-indicador.gif` | Fragmento del video con el armado de un indicador (portada del README). |
| `narration.json` | Texto de cada subtítulo, uno por paso del recorrido. |
| `record-video.mjs` | Script de Playwright que graba el recorrido y anota cuándo aparece cada paso (`timeline.json`). |
| `build-srt.mjs` | Genera el `.srt` a partir de `timeline.json` y `narration.json`. |
| `music.sh` | Compone la música de fondo con SoX. Es original y sintetizada, sin material de terceros. |

## Volver a generar el video

Con la demo levantada (`sh demo/start.sh`), desde la carpeta `docs/`:

```bash
# 1. Grabar el recorrido y anotar los tiempos de cada paso.
docker run --rm --network pulsedash-demo_default -v "$PWD:/work" -w /work mcr.microsoft.com/playwright:v1.49.1-noble \
  sh -c "npm init -y >/dev/null && npm i -s playwright@1.49.1 && node record-video.mjs && mkdir -p fonts && cp /usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf fonts/"

# 2. Subtítulos. El video grabado dura un poco más que el tiempo real: el factor es duración del video / duración real.
docker run --rm -v "$PWD:/work" -w /work node:24.15.0-alpine node build-srt.mjs 1.0375

# 3. Música (segundos de duración).
docker run --rm -v "$PWD:/work" alpine:3.20 sh -c "apk add -q sox && sh /work/music.sh 200"

# 4. Video final: franja inferior con los subtítulos y música de fondo.
docker run --rm -v "$PWD:/work" -w /work jrottenberg/ffmpeg:6.1-alpine -y -i raw/<archivo>.webm -i music.wav \
  -filter_complex "[0:v]pad=1280:820:0:0:color=0x0f172a,subtitles=subtitles.srt:fontsdir=/work/fonts:force_style='FontName=Liberation Sans,Bold=1,FontSize=10,PrimaryColour=&H00FFFFFF,BorderStyle=1,Outline=0,MarginV=6'[v];[1:a]volume=0.55[a]" \
  -map "[v]" -map "[a]" -c:v libx264 -pix_fmt yuv420p -crf 24 -c:a aac -b:a 128k -shortest -movflags +faststart pulsedash-demo.mp4
```

El script agrega un indicador a la demo; para volver al estado inicial, recrear la demo (`down -v` y `demo/start.sh`).
