# Análisis de experimentos A/B/C

## Entrega acordada con Persona 2

Cada ejecución se guarda en una carpeta nueva con `config.json`, `episodes.csv` y `timeseries.csv`. Se pueden incluir `events.csv` y el checkpoint usado. El formato sigue la sección 7.4 del documento maestro. La configuración debe registrar versión del código, parámetros completos, semillas, horizonte, paso, intervalo de decisión, intervalo de muestreo, radio de agrupamiento y checkpoint de evaluación.

| Archivo | Columnas |
|---|---|
| Ambos CSV | `run_id,scenario,mode,seed,episode` |
| `episodes.csv` | `duration_sim_s,ticks,initial_prey,alive_prey_final,captures,survival_final,mean_polarization,mean_cluster_size,mean_nearest_neighbor_dist,energy_spent_total,episode_reward,wall_time_s,termination_reason` |
| `timeseries.csv` | `tick,sim_time_s,initial_prey,alive_prey,captured_prey,predator_count,survival_fraction,polarization,cluster_count,isolated_prey,mean_cluster_size,max_cluster_size,mean_nearest_neighbor_dist,mean_energy,energy_spent_cumulative,reward_cumulative` |
| Recomendadas en `episodes.csv` para C Evaluate | `q_digest_before,q_digest_after` |

- UTF-8, coma como separador y punto decimal. Usar `NA` o campo vacío para valores indefinidos. A y B registran `NA` en recompensa Q.
- `Scenario.Independent` / A, `Social` / B, `Adaptive` / C; `Train` o `Evaluate`. `run_id` identifica el lote, y la combinación de escenario, modo, semilla y episodio distingue cada ejecución dentro del lote.
- Registrar el estado inicial en el tick 0, muestras cada 1 s de simulación y una muestra final incluso si el episodio termina entre intervalos.
- La supervivencia usa la población inicial como denominador. La polarización y la energía media de vivos se registran como NA cuando no hay peces, y la distancia al vecino más cercano se registra como NA con menos de dos peces. Para los cardúmenes, acordar el radio fijo y excluir componentes de tamaño 1 del número y del tamaño medio de grupos; reportar esos peces en `isolated_prey`.
- El gasto acumulado procede de `SimulationWorld.PreyEnergySpent`. La recompensa se suma sobre todas las sardinas originales, incluidas las capturadas, con `QLearningDiagnostics.EpisodeReward(world)`. La recompensa acumulada refleja transiciones ya cerradas y la muestra final incluye todos los intervalos.
- En C Evaluate, tomar `QLearningDiagnostics.Fingerprint(world)` antes de iniciar y al finalizar cada episodio; exportar ambos valores. La huella incluye los valores Q y contadores de actualización por ID. Debe coincidir antes y después y entre todas las semillas de evaluación. Guardar el checkpoint de entrenamiento.
- Ejecutar primero un lote pequeño para verificar el esquema. Luego entrenar C con semillas exclusivas y evaluar A, B y C con las mismas 10–20 semillas reservadas y configuración física idéntica. Mantener los parámetros basales de B acordados y el mismo checkpoint congelado para C.

## Uso

Validación y estadísticas requieren únicamente Python 3. Las gráficas usan Matplotlib.

```powershell
python -m pip install -r Tools/Analysis/requirements.txt
python Tools/Analysis/analyze.py 'ruta/al/experimento' --validate-only
python Tools/Analysis/analyze.py 'ruta/al/experimento'
```

Para obtener solamente estadísticas tabulares, usar `--stats-only`. Para repetir el análisis sin sobrescribir una ejecución anterior, indicar `--output <nueva_carpeta>`.

El programa verifica columnas, duplicados, coherencia de conteos y supervivencia, límites de métricas, muestras iniciales y finales, semillas emparejadas, separación de entrenamiento y evaluación, y huellas Q si se exportan. Si falta una huella, el informe lo indica. La configuración completa debe revisarse antes de interpretar diferencias.

## Salidas

- `summary.csv`, media, desviación estándar muestral y número de valores disponibles por escenario.
- `paired_by_seed.csv` y `paired_differences.csv`, diferencias B−A, C−B y C−A por semilla, promedios e incertidumbre descriptiva (bootstrap emparejado de 2000 remuestreos con semilla fija). C−B es la comparación principal para la aportación del aprendizaje.
- `temporal_summary.csv`, media, desviación estándar y número de semillas disponibles por instante. Si un episodio termina antes o una métrica queda indefinida, se omite de esa agregación y se informa el tamaño muestral.
- `series_evaluacion.png`, series temporales con bandas de una desviación estándar; `comparacion_emparejada.png`, resultados finales y líneas por semilla; `entrenamiento.png`, recompensa por sardina inicial y supervivencia a lo largo de los episodios de entrenamiento.
- `analysis_metadata.json`, configuración fuente, semillas de evaluación y resultado de la verificación de congelación.

Los intervalos bootstrap son descriptivos, especialmente con pocas semillas. Las curvas de entrenamiento no constituyen evidencia de generalización. La comparación experimental debe interpretarse con los resultados de las semillas reservadas.

## Pruebas

```powershell
python -B -m unittest discover -s Tools/Analysis -v
```

Las pruebas usan registros sintéticos exclusivamente para comprobar el validador y las fórmulas. Los resultados y gráficas del proyecto deberán derivarse de los archivos exportados por el motor.

## Ejecuciones complementarias

`analyze.py` exige el entrenamiento de C y los tres escenarios. Para las ejecuciones de control y la curva de evaluación:

```powershell
# Misma evaluación (semillas 1–20) tras 0, 100, 500 y 1500 episodios de entrenamiento
python Tools/Analysis/compare_runs.py Results/curva_t0 Results/curva_t100 Results/principal_1m_t500 Results/curva_t1500 --output Results/curva_evaluacion
# Series temporales de cualquier ejecución, incluido el control sin depredadores (solo A/B)
python Tools/Analysis/plot_series.py Results/control_sin_depredador --output Results/control_sin_depredador/analysis/series_sin_depredador.png
```

`compare_runs.py` escribe `runs_summary.csv` (media, DE y n por ejecución, escenario y métrica) y `curva_evaluacion.png`. No sustituye la validación de `analyze.py`.

Los lotes se generan con `Tools/ExperimentCli/Run.ps1`; ver `Tools/ExperimentCli/README.md`.

Para auditar los seis lotes de la fase 4 (incluidos controles sin entrenamiento), comprobar eventos, recalcular las huellas Q de los checkpoints y verificar los basales A/B de la curva:

```powershell
python -B Tools/Analysis/audit_results.py Results
```

La auditoría también informa ejemplos exploratorios de fragmentación y recuperación alrededor de ataques aislados en B. Las preferencias de `inspect_policy.py` reparten uniformemente los empates entre acciones máximas y ponderan los estados válidos con valores Q distintos de cero por igual.
