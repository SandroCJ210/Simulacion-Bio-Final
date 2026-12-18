# Seguimiento de la simulación de cardúmenes

Antes de modificar una fase, revisar este archivo y comprobar el estado del repositorio. Al terminar, actualizar los pendientes y registrar qué se verificó. Las decisiones de integración se ajustan al contrato que acuerden Persona 1 y Persona 2.

Registrar cada incremento verificable en commits pequeños con Conventional Commits (por ejemplo, `feat(prey)`, `fix(prey)` o `docs`). Sandro revisará los commits locales y realizará el push.

## Fase 1 · Simulación base 3D

- [x] Reglas locales de sardina y autómata Explorar/Agruparse.
- [x] Escena `Assets/Scenes/Fase1_Cardumen.unity` con dos poblaciones de la misma semilla, paso fijo y primitivas de Unity. Usa instantáneas y consulta directa para la comparación.
- [x] Compilación C# con las referencias de Unity 6000.3.14f1 y diez comprobaciones de dirección, percepción, separación y transiciones. El editor también recompiló `Assembly-CSharp.dll` durante la fase 2.
- [ ] Verificar en Play Mode que ambas poblaciones se mueven en XYZ y observar si emergen grupos en la variante social. Se confirmó que el editor está abierto, pero el intento de activar la ventana agotó el tiempo de espera. La CLI no tiene conexión al editor.
- [ ] Conectar el comportamiento al paso de simulación, las instantáneas y las consultas locales del motor y del grid de Persona 2. Verificar reinicio y reproducibilidad con ese motor.

## Fase 2 · Depredador–presa

- [x] Implementar y comprobar evasión 3D (directa, lateral y vertical), memoria de amenaza y estados Evadir/Recuperarse en las sardinas. Ambos tratamientos comparten estas reglas.
- [x] Compilar el código y ejecutar 21 comprobaciones aisladas de dirección tridimensional, reglas locales, evasión, vencimiento de memoria, recuperación, redetección y reset.
- [x] Persona 2: motor `SimulationWorld` (paso fijo, instantánea doble, RNG de aparición separado del de comportamiento), `SpatialGrid` 3D, `PredatorAgent` (Explorar/Perseguir/Atacar/Recuperarse, campo de visión, memoria de objetivo, cooldown, evitación entre marlines), energía, contención suave, captura con barrido por tick y reinicio de episodio. Código en `Assets/Cardumen/Simulation`.
- [x] Integrar observación local del marlín, límites de movimiento, energía, captura y reinicio: el motor llama a `PreyAgent.Decide` con el marlín visible más cercano (radio `PreyThreatRadius`) y la energía normalizada, deja de llamar a sardinas capturadas y llama a `Reset` al reiniciar.
- [x] Verificar una captura por sardina, su retiro de las consultas y el orden de entrega del evento terminal: `Capture` se emite (por `EventRaised` y `TickEvents`) mientras la sardina sigue viva; después se retira. Comprobado en `Tools/SimulationChecks` (48 comprobaciones: grid contra búsqueda directa, FSM del marlín, determinismo por semilla, límites, NaN, energía en [0, 1], captura única, reinicio). Ejecutar con `dotnet run --project Tools/SimulationChecks`.
- [x] Adaptar el motor al contrato acordado: `LocalObservation` → `MovementIntent`, eventos con tipo propio (captura, contacto, cambio de energía, inicio y fin de episodio), intervalo de decisión de 0.5 s, escenario A/B/C separado del modo Train/Evaluate. 61 comprobaciones en `Tools/SimulationChecks`.
- [ ] Persona 1: implementar `IPreyController` con Q-Learning para el escenario C (elegir la acción cuando `IsDecisionStep`) y validar el contrato en pruebas de integración. Hasta entonces, A y B usan `RuleBasedPreyController` con `DefaultManeuver`.
- [ ] Ejecutar la escena `Assets/Scenes/Fase2_DepredadorPresa.unity` en Play Mode y observar dispersión y reagrupación. Registrar qué comportamiento apareció. Compila contra los módulos de Unity 6000.3, pero aún no se abrió en el editor.

Contrato acordado (tiempos y nombres sujetos a las pruebas de integración):

- **Paso y decisión:** `TimeStep` = 0.02 s; `DecisionInterval` = 0.5 s (25 ticks). `LocalObservation.IsDecisionStep` indica cuándo elegir la acción Q.
- **`LocalObservation`** (construida desde la instantánea común del tick): `AgentId`, `Type`, `Position`, `Velocity`, `Forward`, `Energy` (0–1), `SimulationTime`, `IsDecisionStep`, `Neighbors` (vecinos perceptibles como `PerceivedAgent`) y `NearestThreat` (marlín visible más cercano, o `null`). `Neighbors` es un búfer reutilizado y solo es válido durante la llamada.
- **`MovementIntent`:** `DesiredDirection` y `DesiredSpeed`. El motor aplica giro, aceleración, velocidad máxima, energía y contención.
- **Sardinas:** `IPreyController` (`State`, `Decide(in LocalObservation, Vector3 exploration)`, `ResetEpisode()`). `new SimulationWorld(config, controllers)` conserva los controladores, y sus tablas Q, entre episodios.
- **Episodios:** `ResetEpisode(episode, seed, RunMode.Train | RunMode.Evaluate)`; el escenario va en `SimulationConfig.Scenario` (`Independent` = A, `Social` = B, `Adaptive` = C). El modo no cambia la física.
- **Eventos (C# `event`, uno por tipo):** `EpisodeStarted` (episodio, semilla, modo, escenario); `EpisodeEnded` (episodio, semilla, modo, tick, tiempo, motivo); `Captured` (episodio, tick, tiempo, marlín, sardina), una sola vez y con la sardina aún viva; `Contact` (episodio, tick, tiempo, A < B, velocidad relativa), solo cuando empieza el contacto; `EnergyChanged` (episodio, tick, tiempo, agente, cambio con signo en la escala 0–1), al final de cada intervalo de 0.5 s para cada agente activo, justo antes de `Captured` para la sardina capturada y antes de `EpisodeEnded`. La suma de los cambios equivale a la energía final menos la inicial. `Attack` (inicio o fallo) queda solo para las métricas.
- **IDs:** sardinas `0..PreyCount-1`, marlines desde `PreyCount`.

Añadidos respecto al texto acordado, para confirmar con Persona 1: `IsDecisionStep` en la observación, `Tick` en los eventos, el escenario en `EpisodeStarted` y el evento `Attack`. Con la configuración por defecto (30 sardinas, 1 marlín, 60 s, semillas 1–5) hubo 1–2 capturas y 2–4 ataques por episodio; son parámetros cualitativos, sin calibrar.

La API provisional de `PreyAgent.Decide` recibe la instantánea local, el rumbo exploratorio, el tiempo de simulación, la posición del marlín visible más cercano (o ausencia de detección), la energía normalizada si está disponible y la maniobra. Devuelve un rumbo deseado. El motor es responsable de aplicar velocidad, aceleración, giro, límites y consumo/recuperación de energía. Debe dejar de llamar a una sardina capturada y llamar a `Reset` al reiniciar un episodio.

Parámetros iniciales ajustables en `PreySteeringSettings`: peso de evasión 4, memoria de 1.25 s, recuperación mínima de 0.75 s y umbral de recuperación de energía de 0.30. Si falta la observación de energía, la recuperación se rige por el tiempo. La posición recordada corresponde a la última detección y caduca sin consultar al depredador oculto.

(Actualizado: el motor, el marlín y los eventos ya existen; falta conectarlos al Q-Learning y verificar en Play Mode.) La falta del motor, el marlín y los eventos de Persona 2 bloqueaba la validación de la fase 2. Resolver esa integración antes de avanzar a la fase 3. En particular, hacen falta el flujo de observaciones locales, la integración de movimiento, la energía y el evento terminal de captura para que el aprendizaje pueda recibir retroalimentación real.

## Fases 3–5

- [ ] Fase 3: Q-Learning tabular individual, recompensas, persistencia y modos de entrenamiento/evaluación.
- [ ] Fase 4: experimentación reproducible, métricas CSV y análisis.
- [ ] Fase 5: artículo, presentación y demostración.

## Modelado aplazado

Los modelos propios de sardina y marlín y la animación de nado quedan para más adelante. Por ahora las escenas de prueba usan primitivas de Unity.
