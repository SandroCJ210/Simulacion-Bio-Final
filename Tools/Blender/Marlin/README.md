# Marlín rayado (*Kajikia audax*): modelo 3D para Unity 6.3 LTS (URP)

Modelo original, semirrealista y estilizado, generado de forma procedural con Blender 5.3 y Python.
Es arte opcional (sección 12 del documento del proyecto): sólo es la vista y no afecta a la simulación ni a las métricas.

## Archivos

| Archivo | Contenido |
|---|---|
| `Tools/Blender/Marlin/build_marlin.py` | Script reproducible que genera todo lo demás |
| `Tools/Blender/Marlin/Marlin.blend` | Escena editable: malla, esqueleto, material y acciones en pistas NLA |
| `Assets/Art/Marlin/Marlin.fbx` | Malla con skin, esqueleto y 3 animaciones |
| `Assets/Art/Marlin/Textures/Marlin_BaseColor.png` | Albedo, 2048², sRGB |
| `Assets/Art/Marlin/Textures/Marlin_MetallicSmoothness.png` | R = metálico, A = suavidad (formato URP Lit), 2048², lineal |
| `Assets/Art/Marlin/Textures/Marlin_Normal.png` | Mapa de normales de espacio tangente (OpenGL, Y+), 2048² |

El `.blend` está fuera de `Assets/` a propósito. Así Unity no intenta importarlo a través de Blender.

### Datos del modelo

- 2 850 vértices y 5 628 triángulos en una sola malla (un SkinnedMeshRenderer y un material).
- Longitud de 4,0 unidades desde la punta del pico hasta las puntas de la cola. Alto total de 1,38 (incluida la dorsal) y ancho de 0,49 (incluidas las pectorales).
- Pivote en el centro de la longitud, sobre el eje del cuerpo. La aleta dorsal alta hace que el centro del bounding box quede unos 0,12 por encima del pivote.
- Mira hacia +Z en Unity, con +Y hacia arriba (en el `.blend` mira hacia +Y, con +Z arriba: el objeto armadura está girado 180° en Z; no lo restablezcas o el modelo quedará al revés en Unity).

### Esqueleto (13 huesos)

```
Root                      (nunca se anima: sin root motion)
├── Head ─┬─ Bill         (pico)
│         ├─ Jaw          (mandíbula inferior, bisagra bajo el ojo)
│         ├─ Pectoral_L
│         └─ Pectoral_R
└── Spine_0 ─ Spine_1 ─ Spine_2 ─ Spine_3 ─ Spine_4 ─ Tail (aleta caudal)
    └── Dorsal            (lóbulo anterior de la primera dorsal)
```

Los pesos se reparten de forma suave a lo largo del eje del cuerpo. La aleta caudal sigue a `Tail`. Las pectorales, el lóbulo dorsal y la mandíbula tienen hueso propio.

### Animaciones (30 fps, en el sitio)

| Clip | Frames | Duración | Descripción |
|---|---|---|---|
| `Swim` | 0–30 | 1,0 s | Onda corporal continua: poca amplitud en la cabeza y mucha en la cola. El frame 30 es igual al 0, así que el bucle es perfecto. |
| `Attack` | 0–24 | 0,8 s | Dos coletazos rápidos con el doble de amplitud, barrido lateral del pico (±14°), pectorales pegadas al cuerpo y dorsal erguida. Empieza y termina en la pose de `Swim` frame 0. |
| `Bite` | 0–12 | 0,4 s | La mandíbula se abre 24° (frames 0–4), se mantiene (4–6) y se cierra (6–11), con una onda corporal suave. Empieza y termina en la pose de `Swim` frame 0. |

El hueso `Root` permanece fijo en todos los clips. La posición y la orientación las controla el motor de simulación.

## Importación en Unity

Los archivos ya están en `Assets/Art/Marlin/`. Al volver a la ventana del editor, Unity los importa solo.

### 1. Texturas

Selecciona cada PNG en `Assets/Art/Marlin/Textures/`:

- **Marlin_BaseColor**: Texture Type `Default` y **sRGB activado**.
- **Marlin_MetallicSmoothness**: Texture Type `Default`, **sRGB desactivado** y Alpha Source `Input Texture Alpha`.
- **Marlin_Normal**: Texture Type **`Normal map`**.

Pulsa **Apply** en cada una.

### 2. Material URP

1. En `Assets/Art/Marlin/`, haz clic derecho y elige **Create → Material**. Llámalo `M_Marlin`.
2. Shader: **Universal Render Pipeline/Lit**, Workflow Mode `Metallic` y Surface Type `Opaque`.
3. **Base Map**: `Marlin_BaseColor` (color blanco).
4. **Metallic Map**: `Marlin_MetallicSmoothness`. Smoothness Source: **Metallic Alpha**. Deja el control de Smoothness en 1.
5. **Normal Map**: `Marlin_Normal`, con intensidad 1 (puedes bajarla a 0,5 si se ve demasiado marcada).
6. Render Face `Front`. Las aletas tienen grosor real, así que no hace falta doble cara.

### 3. Modelo (`Marlin.fbx`, Inspector)

**Model**
- Scale Factor `1` y Convert Units activado. El modelo debe medir 4 unidades.
- **Bake Axis Conversion activado**. Así el armature y la malla quedan con rotación (0,0,0) en vez de (-90,0,0). Aunque no lo actives, el pez sigue mirando a +Z.
- Import BlendShapes desactivado. Import Cameras/Lights desactivados.

**Rig**
- Animation Type: **Generic**.
- Avatar Definition: `Create From This Model`.
- Root node: **None**. Es importante: así Unity no extrae root motion de ningún hueso.

**Animation**
- Import Animation activado. Aparecen los clips `Swim`, `Attack` y `Bite`. Si Unity los muestra con prefijo (`Marlin_Armature|Swim`), renómbralos.
- `Swim`: **Loop Time** activado (Loop Pose desactivado: el ciclo ya cierra exacto).
- `Attack` y `Bite`: Loop Time desactivado.
- Anim. Compression `Optimal` o `Keyframe Reduction`.

**Materials**
- Material Creation Mode `Import via MaterialDescription` y Location `Use External Materials (Legacy)`. Otra opción es asignar el material desde el Inspector: en **On Demand Remap**, asigna `M_Marlin` al slot `M_Marlin`.

Pulsa **Apply**.

### 4. Prefab y Animator

1. Arrastra `Marlin.fbx` a la escena y conviértelo en prefab (`Assets/Art/Marlin/Marlin.prefab`).
2. Crea un **Animator Controller** (`MarlinAnimator`) con:
   - Parámetros: `SwimSpeed` (float, 1), `Attack` (trigger) y `Bite` (trigger).
   - Estado por defecto `Swim`, con Speed multiplicado por el parámetro `SwimSpeed` (Multiplier: Parameter).
   - `Any State → Attack` (trigger `Attack`) y `Attack → Swim` con Has Exit Time y transición de 0,15 s.
   - `Any State → Bite` (trigger `Bite`) y `Bite → Swim` con Has Exit Time y transición de 0,1 s.
3. En el componente **Animator**, desactiva **Apply Root Motion**. Culling Mode `Cull Update Transforms` es suficiente para 1–5 marlines.

### 5. Conexión con la simulación (sólo vista)

`PredatorAgent` ya expone `PredatorState { Exploring, Chasing, Attacking, Recovering }`. La capa de vista sólo tiene que leer ese estado y no debe escribir en el motor. Por ejemplo:

```csharp
// Ajustar en la vista (AgentView). No modifica la simulación.
switch (predator.State)
{
    case PredatorState.Exploring:  animator.SetFloat("SwimSpeed", 1.0f); break;
    case PredatorState.Chasing:    animator.SetFloat("SwimSpeed", 1.8f); break; // persecución: Swim más rápido
    case PredatorState.Recovering: animator.SetFloat("SwimSpeed", 0.6f); break; // recuperación: Swim más lento
    case PredatorState.Attacking:  /* al entrar en el estado */ animator.SetTrigger("Attack"); break;
}
// Al recibir un evento Capture de este depredador: animator.SetTrigger("Bite");
```

Dispara `Attack` sólo en la transición de estado, no en cada frame. La posición y la rotación del GameObject las sigue asignando la simulación. Si la escala de la simulación no usa 4 m para el marlín, escala el prefab raíz y no el FBX.

## Regenerar el modelo

Desde la raíz del repositorio:

```powershell
& "C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe" -b --factory-startup -P Tools/Blender/Marlin/build_marlin.py
```

El script borra la escena, regenera las texturas, la malla, el esqueleto, los pesos, las animaciones y el `.blend`, y vuelve a exportar el FBX con la misma configuración. Unity conserva los ajustes de importación porque el `.meta` no cambia.

Parámetros útiles en el script:

- `BODY_KEYS`: silueta del cuerpo (alto, ancho y centro por posición).
- `dorsal_profile()`: altura de la aleta dorsal.
- `SWIM_AMP` y `SWIM_PHASE`: amplitud (en grados) y desfase de la onda de natación por hueso.
- `attack_angles()` y `bite_angles()`: curvas de Attack y Bite.
- `generate_textures()`: colores, franjas (separación de 0,135 m) y brillo.

Si exportas a mano desde el `.blend`, usa los ajustes de la llamada `export_scene.fbx` del script: Forward `-Z`, Up `Y`, Apply Scale `FBX All`, sin Leaf Bones, y en Bake Animation **NLA Strips** activado y **All Actions** desactivado. Ninguna pista NLA debe estar en modo solo ni silenciada.
