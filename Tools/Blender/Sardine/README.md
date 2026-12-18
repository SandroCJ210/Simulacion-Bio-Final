# Sardina del Pacífico (*Sardinops sagax*): modelo 3D para Unity 6.3 LTS (URP)

Modelo original con la misma dirección artística que el marlín (`Tools/Blender/Marlin`), generado con Blender 5.3 y Python.
Está optimizado para que la simulación muestre cientos de sardinas a la vez. Es arte opcional: sólo es la vista y no afecta a la simulación ni a las métricas.

## Archivos

| Archivo | Contenido |
|---|---|
| `Tools/Blender/Sardine/build_sardine.py` | Script reproducible que genera todo lo demás |
| `Tools/Blender/Sardine/Sardine.blend` | Escena editable. `Sardine_LOD1` está oculta en la vista. |
| `Assets/Art/Sardine/Sardine.fbx` | `Sardine_LOD0` y `Sardine_LOD1` con skin sobre el mismo esqueleto, y 3 clips |
| `Assets/Art/Sardine/Textures/Sardine_BaseColor.png` | Albedo, 1024², sRGB |
| `Assets/Art/Sardine/Textures/Sardine_MetallicSmoothness.png` | R = metálico, A = suavidad, 512², lineal |
| `Assets/Art/Sardine/Scripts/SardineSwimAnimator.cs` | Vista: velocidad, intensidad y desfase por individuo |

### Optimización

| | LOD0 | LOD1 |
|---|---|---|
| Triángulos | 536 | 116 |
| Vértices | 296 | 64 |
| Detalle | Cuerpo de 10 lados, ojos en malla, todas las aletas | Cuerpo de 6 lados, sólo caudal y dorsal; el ojo va pintado en la textura |

- **Esqueleto:** 5 huesos (`Root`, `Head`, `Spine_1`, `Spine_2`, `Tail`). Sólo 4 deforman y cada vértice tiene **como máximo 2 influencias**.
- **Material:** uno solo (`M_Sardine`) compartido por los dos LOD y todas las instancias, compatible con el SRP Batcher.
- **Texturas:** sólo dos y pequeñas. No hay normal map: a la distancia del cardumen no se nota y ahorra una lectura de textura por píxel.

### Forma y escala

- Longitud de **1,35 unidades** desde el hocico hasta las puntas de la cola. Alto de 0,41 (con la caudal) y ancho de 0,16.
- Mira hacia +Z en Unity, con +Y hacia arriba.
- Pivote en el centro de la longitud, sobre el eje del cuerpo.

### Apariencia

- Dorso azul verdoso, con una franja iridiscente en el límite con el flanco.
- Flancos y vientre plateados y metálicos.
- Una fila de manchas oscuras laterales, más una segunda fila tenue.
- Opérculo, ojo grande y cola profundamente ahorquillada con el borde oscuro.

### Animación (30 fps, en el sitio, sin root motion)

| Clip | Frames | Amplitud de la cola (ángulo acumulado) |
|---|---|---|
| `Swim_Glide` | 0–20 | ±8° |
| `Swim` | 0–20 | ±23° |
| `Swim_Burst` | 0–20 | ±41° |

Los tres clips son el mismo ciclo, con la misma fase y duración (0,667 s, es decir 1,5 batidos/s a velocidad 1). Sólo cambia la amplitud. Por eso se mezclan sin desfases en un Blend Tree 1D: el parámetro `SwimIntensity` equivale directamente al factor de amplitud (0,35 / 1 / 1,8).

La onda es progresiva: la cabeza contrarrota levemente, la columna se curva poco y la cola mucho. El frame 20 es igual al 0, así que el bucle es perfecto. `Root` no se anima nunca.

## Importación en Unity

Los archivos ya están en `Assets/Art/Sardine/`. Unity los importa al volver a la ventana del editor.

### 1. Texturas
- **Sardine_BaseColor**: Texture Type `Default`, sRGB activado, Max Size 1024.
- **Sardine_MetallicSmoothness**: Texture Type `Default`, **sRGB desactivado**, Alpha Source `Input Texture Alpha`, Max Size 512.

### 2. Material compartido `M_Sardine`
1. Crea el material con **Create → Material** en `Assets/Art/Sardine/`.
2. Shader **Universal Render Pipeline/Lit**, Metallic, Opaque, Render Face `Front`.
3. Base Map `Sardine_BaseColor`. Metallic Map `Sardine_MetallicSmoothness`, Smoothness Source **Metallic Alpha**, Smoothness 1.
4. Deja **Enable GPU Instancing** desactivado: con el SRP Batcher activo (por defecto en URP) es más eficiente, y los SkinnedMeshRenderer no se instancian igualmente.

### 3. Modelo (`Sardine.fbx`)

**Model**
- Scale Factor `1`, Convert Units activado y **Bake Axis Conversion** activado.
- Import Cameras/Lights desactivados.
- Unity detecta los sufijos `_LOD0`/`_LOD1` y crea un **LODGroup** automáticamente.

**Rig**
- Animation Type **Generic**, Avatar `Create From This Model` y Root node **None**.
- **Optimize Game Objects activado**: oculta los transforms de los huesos y abarata mucho el Animator con cientos de instancias.
- Skin Weights: `Standard (4 Bones)` funciona; el modelo ya usa 2.

**Animation**
- Clips `Swim_Glide`, `Swim` y `Swim_Burst` con **Loop Time** activado. Si aparecen con el prefijo `Sardine_Armature|`, renómbralos.
- Anim. Compression `Optimal`.

**Materials**
- Location `Use External Materials (Legacy)`, o en On Demand Remap asigna `M_Sardine` al slot `M_Sardine`.

Pulsa **Apply**.

### 4. Animator Controller `SardineAnimator`
1. Crea los parámetros (float): `SwimSpeed` = 1, `SwimIntensity` = 1 y `CycleOffset` = 0.
2. Crea un estado **Swim** de tipo **Blend Tree** y márcalo como estado por defecto:
   - Blend Type `1D`, parámetro `SwimIntensity`. Desactiva **Automate Thresholds**.
   - Motions: `Swim_Glide` → 0,35, `Swim` → 1 y `Swim_Burst` → 1,8.
3. En el estado Swim (no dentro del Blend Tree):
   - Speed 1, con **Multiplier** marcado y el parámetro `SwimSpeed`.
   - **Cycle Offset** marcado, con el parámetro `CycleOffset`.

### 5. Prefab
1. Arrastra `Sardine.fbx` a la escena y añade `SardineSwimAnimator` en el objeto raíz (el que tiene el Animator).
2. En el **Animator**:
   - Controller `SardineAnimator`.
   - **Apply Root Motion desactivado**.
   - **Culling Mode `Cull Completely`**: las sardinas fuera de cámara no se animan.
3. En el **LODGroup** puedes usar estos valores de partida:
   - LOD0 hasta 12 %, LOD1 hasta 2 % y Culled por debajo.
   - Ajústalos según la cámara y el volumen de la simulación.
4. Guárdalo como `Assets/Art/Sardine/Sardine.prefab`.

### 6. Desfase, velocidad e intensidad

Cada `SardineSwimAnimator` hace lo siguiente al despertar:
- Elige un `CycleOffset` aleatorio en [0, 1) y una variación de velocidad propia (±8 % por defecto). Así el cardumen no bate la cola al unísono.
- Si quieres una demostración reproducible, pon una `Seed` distinta de 0.

La capa de vista sólo tiene que pasarle el estado de la presa cuando cambie:

```csharp
// En la vista (AgentView/SceneView), sin escribir nunca en la simulación:
sardineView.SetState(prey.State);   // Exploring, Schooling, Evading, Recovering
// o valores continuos, por ejemplo derivados de la rapidez:
sardineView.SetSwim(cycleSpeed: 1.0f + 1.5f * speed01, amplitude: 0.6f + 1.2f * speed01);
```

Valores por defecto (editables en el Inspector):

| Estado | SwimSpeed | SwimIntensity |
|---|---|---|
| Exploring | 1,0 | 0,8 |
| Schooling | 1,2 | 1,0 |
| Evading | 2,6 | 1,8 |
| Recovering | 0,7 | 0,5 |

Los cambios se suavizan durante `Smoothing` (0,25 s), así que una sardina que empieza a evadir no salta de pose. La posición y la orientación las sigue asignando el motor de simulación.

### Más rendimiento, si hiciera falta
- Edit → Project Settings → Player → **GPU Skinning: GPU (Batched)**.
- En Quality, **Skin Weights** a 2 Bones.
- Si se superan holgadamente las 300 sardinas, la alternativa es animar el cuerpo en el vertex shader sin Animator. Este modelo sirve también para eso: el eje del cuerpo es Y en Blender y Z en Unity, de -0,675 a 0,675.

## Regenerar el modelo

Desde la raíz del repositorio:

```powershell
& "C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe" -b --factory-startup -P Tools/Blender/Sardine/build_sardine.py
```

Parámetros útiles en el script:
- `BODY_KEYS`: silueta del cuerpo.
- `SWIM_AMP` y `SWIM_PHASE`: onda de natación por hueso.
- `CYCLE`: duración del ciclo.
- `INTENSITIES`: amplitudes de los tres clips.
- `generate_textures()`: colores y manchas.

Si cambias `INTENSITIES`, actualiza los umbrales del Blend Tree y el rango que acepta `SetSwim`.

Si exportas a mano desde el `.blend`:
- Haz visible `Sardine_LOD1` y selecciona el armature y las dos mallas.
- Usa los mismos ajustes que el marlín: Forward `-Z`, Up `Y`, y conserva el giro de 180° en Z del objeto armadura, Apply Scale `FBX All`, sin Leaf Bones, **NLA Strips** activado y All Actions desactivado.
