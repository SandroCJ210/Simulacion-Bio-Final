# Ejecutor de experimentos A/B/C (P2.4)

Ejecuta lotes completos sin editor ni render. El motor es `SimulationWorld` y avanza con su paso fijo (0.02 s). Ni `timeScale` ni `Update` intervienen. El código está en `Assets/Cardumen/Experiments` (`ExperimentRunner`, `SchoolMetrics`, `ConfigReflection`) y también compila dentro de Unity.

```powershell
& 'Tools/ExperimentCli/Run.ps1' --help
& 'Tools/ExperimentCli/Run.ps1' --run-id principal_1m_t500 --train 500 --eval-seeds 20
```

`Run.ps1` compila con el Roslyn incluido en el editor de Unity. Usa la versión de `ProjectSettings/ProjectVersion.txt` o, si no está instalada, el editor 6000.x más reciente. Para usar otro editor, definir `$env:UNITY_EDITOR_DATA` (`.../Editor/Data`).

## Protocolo de un lote

1. **Entrenamiento C** (`--train N`): episodios `0..N-1` con semillas `100000+e` en modo Train. Las tablas Q persisten entre episodios. Al terminar se guarda `checkpoint_q.bin`.
2. **Evaluación**: para cada escenario (A, B, C por defecto) se crea un mundo nuevo y se ejecutan las semillas reservadas `1..K` en modo Evaluate. C carga el checkpoint desde el disco, de modo que la evaluación también comprueba la persistencia. Se toma la huella SHA-256 de Q antes y después de cada episodio.
3. Con `--train 0`, C se evalúa con tablas en cero. Como Evaluate desempata de forma aleatoria y reproducible, equivale a una **política de acciones aleatorias uniformes**. Sirve como control.

Las semillas de evaluación no se solapan con las de entrenamiento: el ejecutor lo verifica. La física, la población, los marlines y la depredación son idénticos en A, B y C; solo cambia `Scenario`. La carpeta de salida debe ser nueva o estar vacía. Si ya contiene datos, el ejecutor no los sobrescribe.

## Archivos

| Archivo | Contenido |
|---|---|
| `config.json` | Estado (`running`/`completed`/`aborted`), commit y si había cambios locales en `Assets/Cardumen`, hardware, línea de comandos, semillas, intervalos, radio de agrupamiento, definiciones de métricas y la `SimulationConfig` completa |
| `episodes.csv` | Una fila por episodio con las columnas acordadas en `Tools/Analysis/README.md`, más `predator_count`, `attacks`, `contacts`, `mean_cluster_count`, `mean_isolated_prey`, `mean_max_cluster_size`, `q_digest_before` y `q_digest_after` |
| `timeseries.csv` | Muestra en el tick 0, cada 1 s simulado y en el tick final (aunque no caiga en múltiplo) |
| `events.csv` | `capture` (agente = sardina, otro = marlín), `attack_started` y `attack_failed` (agente = marlín, otro = objetivo o NA) |
| `checkpoint_q.bin` | Tablas Q tras el entrenamiento: la política evaluada |

## Definiciones de métricas

Calculadas solo para el análisis sobre las sardinas vivas; ningún agente recibe estos valores.

- **Polarización:** ‖media de los rumbos unitarios‖. NA si no quedan peces con velocidad > 1e-4.
- **Cardúmenes:** componentes conexas del grafo de proximidad 3D con distancia ≤ `cluster_radius` (3.5 u = la mitad del radio de percepción de la sardina, fijado antes de los experimentos). `cluster_count` y `mean_cluster_size` cuentan solo componentes de tamaño ≥ 2. Los peces sueltos van en `isolated_prey`. `max_cluster_size` es la componente más grande, incluidos los peces sueltos (vale 1 si todos están aislados).
- **Distancia al vecino más próximo:** media 3D; NA con menos de dos peces.
- **Energía media:** de las sardinas vivas (0–1); NA sin peces.
- **Energía consumida:** `SimulationWorld.PreyEnergySpent`, gasto bruto sin restar la recuperación.
- **Recompensa:** suma de la recompensa individual de todas las sardinas iniciales (`QLearningDiagnostics.EpisodeReward`). NA en A y B.
- **Promedios por episodio** (`mean_*`): media de las muestras de `timeseries.csv` **excluyendo el tick 0**, porque la colocación aleatoria inicial no es comportamiento.
- `wall_time_s`: tiempo de pared del episodio, incluida la escritura de CSV.

## Verificación

`Tools/SimulationChecks` incluye 13 comprobaciones de métricas (casos vacíos, un pez, polarización 0 y 1, componentes 3D, vecino más próximo exacto) y del ejecutor (filas por episodio, muestreo, huella constante en C Evaluate, NA en A/B, checkpoint, negativa a sobrescribir). `Tools/Analysis/analyze.py` valida los lotes completos.

## Reproducir la evidencia de la semilla 12

El comando siguiente usa el mismo motor y runtime del lote principal, escenario B. Exporta las posiciones y rumbos en 41, 43 y 46 s, tras comprobar que el número de sardinas vivas y el tamaño del grupo mayor coinciden con las muestras originales. La salida debe ser un archivo nuevo.

```powershell
& 'Tools/ExperimentCli/Run.ps1' --replay-evidence 'ruta/positions.csv'
python Tools/Analysis/plot_replay.py 'ruta/positions.csv' --output 'ruta/replay.png'
```

Las posiciones se representan en dos proyecciones del espacio 3D, conservando los ejes y las escalas en cada fila. El tamaño del grupo mayor se vuelve a calcular a partir de las posiciones y el radio 3.5 u al generar la figura. No se utiliza la escena visual para reconstruir los estados experimentales.
