# Entorno submarino y capa visual (Unity 6.3 · URP 17.3)

Capa artística **opcional e independiente** del motor: lee `SimulationWorld` (posición, dirección,
rapidez, estado y eventos) y nunca escribe en él. Q-Learning, capturas, sensores, métricas y los
experimentos por lotes no dependen de nada de esta carpeta.

## Construir la demo

1. Abre el proyecto en Unity y espera a que compile.
2. Menú **Cardumen > Construir demo del océano**. Genera (y regenera sin duplicar):
   - `Assets/Art/Ocean/Materials/` – M_Marlin, M_Sardine (URP Lit), M_WaterSurface (Shader Graph),
     M_UnderwaterSky, M_LightShafts, M_Plankton, M_CaptureBurst.
   - `Assets/Art/Ocean/Settings/OceanVolumeProfile.asset` – Tonemapping Neutral, ajuste de color,
     bloom moderado y viñeta suave.
   - `Assets/Art/Animation/` – SardineAnimator (blend tree 1D Swim_Glide/Swim/Swim_Burst, velocidad y
     desfase por parámetro) y MarlinAnimator (Swim + disparadores Attack/Bite).
   - `Assets/Art/Prefabs/` – Sardine, Marlin, OceanEnvironment, OceanCamera.
   - `Assets/Scenes/Demo_OceanoAbierto.unity` – 150 sardinas y 2 marlines (sólo en la escena de demo).
3. Abre la escena y pulsa Play.

Por línea de comandos (con el editor cerrado), además guarda capturas de verificación en `Logs/OceanCaptures`:

```
Unity.exe -batchmode -projectPath . -executeMethod Cardumen.EditorTools.OceanDemoBuilder.BuildAndCapture -logFile Logs/ocean_build.log -quit
```

La escena no se añade a Build Settings ni modifica los assets de URP del proyecto.

## Controles

| Entrada | Acción |
|---|---|
| Clic derecho + ratón | Mirar |
| W A S D / flechas | Moverse (plano horizontal) · en órbita: distancia y giro |
| Q / E | Bajar / subir · en órbita: inclinación |
| Shift | Más rápido |
| Rueda | Velocidad de vuelo · en órbita: distancia |
| F | Enfocar el agente seleccionado o el centro de la simulación |
| O | Alternar cámara libre / orbital |
| R | Restaurar la vista inicial |
| Clic izquierdo / Esc | Seleccionar agente / soltar |
| Espacio | Pausa (la cámara sigue funcionando) |
| [ ] | Velocidad de la simulación ×0.25 … ×4 |
| H / F1 | HUD de la simulación / ayuda |

Todos los atajos son `InputAction` serializadas en el Inspector (`FreeFlyCamera`,
`SimulationPlaybackControls`, `SimulationVisualLayer`); el menú contextual *Restaurar atajos por defecto*
los repone.

## Componentes

| Componente | Función | Parámetros principales |
|---|---|---|
| `UnderwaterAtmosphere` | Niebla exponencial azul, luz ambiental en degradado (turquesa → azul profundo), intensidad del sol y horizonte del fondo según la profundidad de la cámara | alturas de superficie/fondo, densidades y colores de niebla, colores ambientales, intensidad del sol |
| `WaterSurface` + `WaterSurface.shadergraph` | Malla de superficie que sigue a la cámara; ondas suaves en el vértice; desde abajo, ventana de Snell brillante y reflexión total oscura | tamaño y resolución de la malla · colores, amplitud, longitud y velocidad de onda, opacidad |
| `LightShaftField` + `LightShafts.shader` | Rayos de sol: una sola malla de quads aditivos orientados a la cámara, con parpadeo y desvanecimiento cercano | número, radio, longitud, anchura, intensidad, semilla |
| Plancton (Particle System) + `CameraFollowEmitter` | Partículas diminutas, escasas y lentas alrededor de la cámara (espacio mundo) | tasa, tamaño, ruido |
| DestelloCaptura (Particle System) | Destello de escamas en cada captura (emisión manual) | `captureBurstCount` |
| Reflection Probe (tiempo real, una vez) | Reflejos suaves del fondo en las escamas metálicas | resolución 64 |
| Global Volume | Corrección de color, bloom, viñeta | `OceanVolumeProfile` |
| `FreeFlyCamera` | Cámara libre/orbital con tiempo no escalado | velocidades, sensibilidad, límites, distancias de enfoque, altura máxima |
| `SimulationVisualLayer` | Crea las instancias y las sincroniza con el motor; suavizado de posición, alabeo en giros, selección | suavizado, alabeo, radio de selección |
| `SardineSwimAnimator` | Estado (Exploring/Schooling/Evading/Recovering) + rapidez real → velocidad e intensidad del ciclo; desfase aleatorio por sardina | presets por estado, variación, suavizado |
| `MarlinAnimatorView` | Rapidez y estado → velocidad de Swim; `Attack` (evento Attack Started) y `Bite` (evento Captured) | límites, tempo de persecución/recuperación |
| `SimulationPlaybackControls` | Pausa, velocidad, HUD y ayuda | pasos de velocidad |

## Integración con el motor

- `PredatorPreyPreview` sigue siendo la fuente de la simulación. Se añadieron `drawPrimitiveAgents`
  (desactivado en la demo para ocultar las esferas/cápsulas), `showHud` y los accesos de lectura
  `World` / `Config`. Con los valores por defecto se comporta exactamente como antes.
- Las posiciones del motor son locales al transform de `PredatorPreyPreview`; la capa visual las
  convierte con `TransformPoint`.
- Los eventos `Attack` y `Captured` llegan dentro de `SimulationWorld.Step()`; la capa sólo los encola
  y los procesa en `LateUpdate`.

## Rendimiento

- Un material compartido por especie (instancias sin `MaterialPropertyBlock`, aptas para el SRP Batcher).
- Sardinas: LOD0 536 tris / LOD1 116 tris, 2 influencias por vértice, `Optimize Game Objects`,
  Animator con `Cull Completely`, sin sombras.
- Sol sin sombras; la iluminación ambiental y la niebla sustituyen a la luz volumétrica.
- Rayos: 1 draw call. Superficie: 1 draw call. Plancton: 1 sistema (≤ 3000 partículas).
- Para cardúmenes muy grandes, baja `Plancton > Emission` o la resolución de `WaterSurface`.
