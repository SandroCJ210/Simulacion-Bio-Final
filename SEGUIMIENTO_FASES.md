# Seguimiento de la simulación de cardúmenes

Antes de modificar una fase, revisar este archivo y comprobar el estado del repositorio. Al terminar, actualizar los pendientes y registrar qué se verificó. Las decisiones de integración se ajustan al contrato que acuerden Persona 1 y Persona 2.

Registrar cada incremento verificable en commits pequeños con Conventional Commits (por ejemplo, `feat(prey)`, `fix(prey)` o `docs`). Sandro revisará los commits locales y realizará el push.

## Fase 1 · Simulación base 3D

- [x] Reglas locales de sardina y autómata Explorar/Agruparse.
- [x] Escena `Assets/Scenes/Fase1_Cardumen.unity` con dos poblaciones de la misma semilla, paso fijo y primitivas de Unity. Usa instantáneas y consulta directa para la comparación.
- [x] Compilación C# con las referencias de Unity 6000.3.14f1 y diez comprobaciones de dirección, percepción, separación y transiciones. El editor también recompiló `Assembly-CSharp.dll` durante la fase 2.
- [ ] Verificar en Play Mode que ambas poblaciones se mueven en XYZ y observar si emergen grupos en la variante social. Se confirmó que el editor está abierto, pero el intento de activar la ventana agotó el tiempo de espera. La CLI no tiene conexión al editor.
- [x] Conectar el comportamiento al paso de simulación, las instantáneas y las consultas locales del motor y del grid de Persona 2. Verificar reinicio y reproducibilidad con ese motor.

## Fase 2 · Depredador–presa

- [x] Implementar y comprobar evasión 3D (directa, lateral y vertical), memoria de amenaza y estados Evadir/Recuperarse en las sardinas. Ambos tratamientos comparten estas reglas.
- [x] Compilar el código y ejecutar 21 comprobaciones aisladas de dirección tridimensional, reglas locales, evasión, vencimiento de memoria, recuperación, redetección y reset.
- [x] Persona 2: motor `SimulationWorld` (paso fijo, instantánea doble, RNG de aparición separado del de comportamiento), `SpatialGrid` 3D, `PredatorAgent` (Explorar/Perseguir/Atacar/Recuperarse, campo de visión, memoria de objetivo, cooldown, evitación entre marlines), energía, contención suave, captura con barrido por tick y reinicio de episodio. Código en `Assets/Cardumen/Simulation`.
- [x] Integrar observación local del marlín, límites de movimiento, energía, captura y reinicio: el motor llama a `PreyAgent.Decide` con el marlín visible más cercano (radio `PreyThreatRadius`) y la energía normalizada, deja de llamar a sardinas capturadas y llama a `Reset` al reiniciar.
- [x] Verificar una captura por sardina, su retiro de las consultas y el orden de entrega del evento terminal: `Captured` se emite mientras la sardina sigue viva; después se retira. Comprobado en `Tools/SimulationChecks` (grid contra búsqueda directa, FSM del marlín, determinismo por semilla, límites, NaN, energía en [0, 1], captura única, reinicio). Ejecutar en PowerShell con `& 'Tools/SimulationChecks/Run.ps1'`.
- [x] Adaptar el motor al contrato acordado: `LocalObservation` → `MovementIntent`, eventos con tipo propio (captura, contacto, cambio de energía, inicio y fin de episodio), intervalo de decisión de 0.5 s, escenario A/B/C separado del modo Train/Evaluate. 61 comprobaciones en `Tools/SimulationChecks`.
- [x] Persona 1: implementar `IPreyController` con Q-Learning para el escenario C (elegir la acción cuando `IsDecisionStep`) y validar el contrato en pruebas de integración. A y B usan `RuleBasedPreyController` con `DefaultManeuver`.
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

El motor, el marlín, los eventos y el controlador adaptativo están integrados. Queda pendiente la verificación visual en Play Mode.

## Fase 3 · Q-Learning

- [x] `QLearningPreyController` implementa `IPreyController`. El motor selecciona automáticamente un controlador adaptativo por sardina en C. Las decisiones ocurren en `IsDecisionStep`, con dirección y rapidez calculadas cada tick.
- [x] Tabla individual de 78 estados × 9 acciones. El estado codifica ausencia de amenaza o dos distancias × seis sectores egocéntricos, tres densidades locales y dos niveles de energía. Se utiliza la última amenaza observada mientras la memoria de `PreyAgent` siga vigente.
- [x] Acciones 0–2, 3–5 y 6–8 corresponden a cohesión baja, media y alta (multiplicadores 0.25, 1 y 2), combinadas con evasión directa, lateral y vertical. Sin amenaza válida solo se eligen 0, 3 y 6.
- [x] Política epsilon-greedy en Train (α = 0.2, γ = 0.95, ε = 0.2 constante). Evaluate usa ε = 0, desempata de forma reproducible con RNG por episodio e ID y conserva tabla y contador de actualizaciones.
- [x] Recompensa individual por intervalo: +0.1 por segundo vivo, −10 por captura, −1 por unidad normalizada de pérdida neta de energía y −0.15 por contacto nuevo. El motor entrega diferencias netas de energía, por lo que no equivalen necesariamente al gasto bruto. Captura y fin por horizonte cierran la transición terminal sin bootstrap. Son coeficientes iniciales, pendientes de ajuste con evidencia de entrenamiento.
- [x] Persistencia binaria de versión 1, dimensiones, configuración, episodio y semilla, valores y contador por ID (incluidos los capturados). `QLearningCheckpoint.Save/Load/Clear` opera entre episodios. La carga valida dimensiones, configuración, IDs y finitud de los datos antes de modificar las tablas.
- [x] Compilación con Unity 6000.3.14f1 y 80 comprobaciones de regresión e integración en `Tools/SimulationChecks`, incluido entrenamiento con capturas reales y evaluación congelada. Ejecutar `& 'Tools/SimulationChecks/Run.ps1'` desde la raíz del proyecto (Windows, Unity Hub).
- [ ] Verificar visualmente el escenario C en Play Mode. La CLI de Unity no tenía una conexión activa al editor durante la implementación.

Para probar C en Unity, abrir `Assets/Scenes/Fase2_DepredadorPresa.unity`, seleccionar el objeto con `PredatorPreyPreview` y elegir `Config > Scenario > Adaptive`. Elegir `Run Mode > Train` y asignar un nombre de checkpoint, por ejemplo `cardumen-q.bin`. Se guarda al concluir cada episodio en `Application.persistentDataPath`. Si el archivo existe, Train continúa desde el último episodio guardado. Para Evaluate, seleccionar un checkpoint existente y una semilla de evaluación distinta de las de entrenamiento. El Inspector muestra los hiperparámetros en `Config > Learning`. El código de experimentación puede usar `SimulationWorld` y `QLearningCheckpoint` directamente.

La fase 3 demuestra aprendizaje funcional y persistencia. La comparación controlada de rendimiento, estadísticas, CSV y gráficas corresponde a la fase 4.

## Fase 4 · Experimentación y análisis

- [x] Persona 1: diagnóstico de recompensa individual acumulada y huella SHA-256 de tablas Q y contadores de actualización por ID, incluidos los capturados (`QLearningDiagnostics`). Comprobado que cambia en Train, permanece igual en Evaluate y se conserva al cargar un checkpoint. La suite del motor pasa 84 comprobaciones.
- [x] Persona 1: script de análisis reproducible `Tools/Analysis/analyze.py` y contrato de exportación en `Tools/Analysis/README.md`. Valida CSV, separación de semillas, emparejamiento A/B/C, integridad temporal, población y congelación de Q cuando se incluyen ambas huellas. Calcula resúmenes, diferencias emparejadas, bootstrap descriptivo y gráficos (Matplotlib requerido).
- [x] Seis pruebas automatizadas de validación y estadística con registros sintéticos de prueba. Ejecutar `python -B -m unittest discover -s Tools/Analysis -v`.
- [x] **Persona 2, P2.4:** ejecutor headless `ExperimentRunner` y métricas `SchoolMetrics` (`Assets/Cardumen/Experiments`), con la consola `Tools/ExperimentCli/Run.ps1`. El ejecutor entrena C, guarda el checkpoint, lo recarga y evalúa A/B/C con las mismas semillas reservadas. Exporta `episodes.csv`, `timeseries.csv`, `events.csv`, `config.json` y `checkpoint_q.bin`, incluidos `q_digest_before/after`. Las métricas y el protocolo están documentados en `Tools/ExperimentCli/README.md`. Hay 13 comprobaciones nuevas (97 en total).
- [x] Lotes reales en `Results/` (30 sardinas, 60 s, semillas de evaluación 1–20): `principal_1m_t500`, `curva_t0`, `curva_t100`, `curva_t1500`, `presion_3m_t500` y `control_sin_depredador`. `analyze.py` valida los cuatro lotes con entrenamiento y confirma Q congelada. A y B dan resultados idénticos en lotes independientes, lo que comprueba el determinismo. Resultados y limitaciones en `Docs/Articulo/03_resultados.md`.
- [x] Análisis complementario: `compare_runs.py` (curva de evaluación y diferencias emparejadas entre lotes), `plot_series.py` (series del control) e `inspect_policy.py` (cobertura de Q y acciones preferidas). Python 3.12 + Matplotlib 3.11 se ejecutaron desde una copia portátil, sin instalación en el sistema.
- [x] Rendimiento (P2.5) en i5-10300H, 1 hilo, sin render: 0.15 ms por tick con 30 sardinas, 1 ms con 100 y 10 ms con 300 (crecimiento casi cuadrático en cardúmenes densos). Detalle en `Docs/Articulo/03_resultados.md`.
- [x] Revisión de Persona 1: interpretación del aprendizaje y de sus límites. C no mejora de forma detectable la supervivencia de B; tras 500 episodios con un marlín reduce el gasto energético en 7.2 u (15.7 % frente a B), con un intervalo bootstrap descriptivo de −12.2 a −1.4 u. La mejora no es estable con 1500 episodios ni con tres marlines. Se conserva la recompensa inicial, para evitar ajustar la política sobre las semillas ya evaluadas. La cobertura se reporta como proporción aproximada de pares con Q distinto de cero y se ponderan uniformemente los empates.
- [x] Auditoría independiente de los seis lotes: 2600 episodios Train, 340 Evaluate y 179340 muestras, conteos reconciliados con eventos y huellas recalculadas desde los cuatro checkpoints y desde la política C(0). Las líneas base A/B coinciden por semilla en la curva. Ejecutar `python -B Tools/Analysis/audit_results.py Results`. Suite de regresión: 97 comprobaciones del motor y 7 pruebas de análisis.
- [x] Evidencia visual científica en `Results/principal_1m_t500/analysis_eventos/replay_seed12/replay.png`: ataque en B, semilla 12, a 42.78 s; el grupo mayor pasa de 16 a 12 y luego a 27 peces. Las posiciones de 41, 43 y 46 s se reprodujeron y verificaron contra los CSV con el ejecutor headless; se representan en XZ y XY. En el editor Unity el mismo replay diverge, por lo que se usa el runtime original para las figuras experimentales. El ensayo interactivo de la demo queda para la fase 5.

**Fase 4 cerrada.** Los resultados sustentan la formación emergente de cardúmenes y el efecto de la presión de depredación en la agrupación; el Q-Learning tiene resultados parciales en eficiencia, sin evidencia de una mejora estable de supervivencia. La discusión y las amenazas a la validez se encuentran en `Docs/Articulo/03_resultados.md`.

## Revisión posterior del aprendizaje

- [x] Estado de aproximación, señal de peligro, elección de intensidad de ráfaga y decaimiento de α/ε implementados como opciones independientes y compatibles con las políticas históricas.
- [x] 18 lotes adicionales con 1400 episodios de entrenamiento y 480 de evaluación, incluyendo selección de variantes, confirmación reservada, prueba con tres marlines y controles de ráfaga moderada fija y acciones nuevas sin entrenar.
- [x] Ráfaga adaptable seleccionada como mejora experimental: tras 100 episodios, con un marlín, 96.83 % de supervivencia y 28.34 u de energía frente a 95.00 % y 44.70 u en B. La mejora energética persiste con 300 episodios y tres marlines, aunque la política fija moderada alcanza mayor supervivencia bajo presión. Las demás modificaciones no se adoptan por defecto.
- [x] Resultados reproducibles y checkpoints en `Results/learning_revision`, con 102 comprobaciones del motor y siete pruebas de análisis. Metodología, limitaciones y decisiones en `Docs/Articulo/05_revision_aprendizaje.md`.
- [ ] Incorporar los resultados de la revisión al artículo y la presentación en la fase 5.
- [x] Integrar en la demostración el checkpoint de ráfaga adaptable con `VariableBurst` y evaluación congelada.

## Fase 5 · Entregables

- [ ] Fase 5: artículo, presentación y demostración.
- [x] Borradores en `Docs/Articulo/`: metodología del entorno, el marlín y los experimentos (P2.6); resultados con cifras reales; esquema de la presentación. Falta integrar la introducción, el estado del arte y la metodología del aprendizaje (Persona 1), y verificar las referencias.
- [ ] Preparar el artículo final y las diapositivas, incorporando la figura de dispersión y reagrupación, la comparación A/B/C y la curva de aprendizaje.
- [x] Configuración de las tres escenas finales A/B/C (`Demo_Final_*.unity`), 30 sardinas, un marlín, semilla 500001 y 60 s. La escena C contiene el checkpoint compatible como TextAsset. Unity importó las escenas y recompiló; 103 comprobaciones del motor pasaron y el episodio de referencia reproducido en headless conservó exactamente la huella Q.
- [ ] Ensayar la escena oceánica interactiva en Play Mode (cámara, pausa, selección, natación/ataque/mordida y escenarios A/B/C) y grabar evidencia de demostración. El intento de activar la ventana de Unity agotó el tiempo de espera.

## Arte y capa visual

Opcional: no bloquea los experimentos ni altera métricas. La capa visual solo lee `SimulationWorld` y sus eventos; no escribe en el motor, Q-Learning, capturas, sensores ni métricas.

- [x] Marlín rayado propio (~4 u, 13 huesos, PBR, clips Swim/Attack/Bite, sin root motion, +Z adelante). Generado por `Tools/Blender/Marlin/build_marlin.py`.
- [x] Sardina del Pacífico propia (1.35 u, LOD0/LOD1, material compartido, Swim_Glide/Swim/Swim_Burst, desfase por instancia). Generada por `Tools/Blender/Sardine/build_sardine.py`.
- [x] Entorno submarino (`Assets/Art/Ocean`): superficie Shader Graph con niebla, niebla azul, gradiente ambiental, rayos de sol, plancton y Global Volume.
- [x] Capa visual (`Assets/Art/View`): animación según velocidad, estado y eventos `Attack`/`Captured`; cámara libre/órbita con Input System; pausa y velocidad de reproducción.
- [x] Escena `Assets/Scenes/Demo_OceanoAbierto.unity` (150 sardinas, 2 marlines), reconstruible con *Cardumen › Construir demo del océano*. Orientación de cabeza (+Z) y capturas comprobadas en Unity en modo batch. Ver `Tools/Ocean/README.md`.
- [ ] Probar en Play Mode interactivo la cámara, la selección de agentes y las animaciones de ataque y mordida.
