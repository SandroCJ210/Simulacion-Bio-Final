# Borrador: resultados

La revisión posterior del aprendizaje, con variantes independientes, controles adicionales y nuevas semillas reservadas, se documenta en [05_revision_aprendizaje.md](05_revision_aprendizaje.md). Los resultados históricos de esta sección se conservan para la comparación.

Todas las cifras proceden de los lotes de `Results/`, generados con el commit indicado en cada `config.json`. Se usaron 30 sardinas, episodios de 60 s y las semillas de evaluación 1–20 en todas las condiciones. Se informa media ± DE sobre las 20 semillas. Las diferencias son emparejadas por semilla, con un intervalo bootstrap del 95 % (descriptivo, 2000 remuestreos). Para reproducir cada tabla, ver el final del documento.

## R1. Emergencia de cardúmenes sin depredador (`control_sin_depredador`)

Sin marlines, las sardinas de B forman cardúmenes a partir de posiciones aleatorias, sin líder ni forma programada. Las de A, que solo tienen separación, permanecen dispersas.

| Métrica (promedio del episodio, sin t = 0) | A · independientes | B · colectivos |
|---|---:|---:|
| Polarización | 0.17 ± 0.02 | 0.74 ± 0.09 |
| Distancia al vecino más próximo (u) | 6.34 ± 0.07 | 1.45 ± 0.20 |
| Sardinas aisladas (de 30) | 25.8 ± 0.4 | 1.1 ± 0.4 |
| Tamaño medio de cardumen (≥ 2) | 2.1 ± 0.04 | 16.0 ± 4.5 |

La dinámica temporal (`Results/control_sin_depredador/analysis/series_sin_depredador.png`) muestra una agregación jerárquica. A los 2 s, B tiene unos 6.4 grupos pequeños (el mayor, de 6.5 peces). Estos grupos se fusionan progresivamente hasta formar, a los 60 s, 1.25 cardúmenes con un grupo mayor de 28.8 de 30 peces y una polarización de 0.97. La polarización alta, es decir, el nado alineado, aparece sin que ninguna regla la imponga globalmente: cada pez solo se alinea con sus vecinos dentro de 7 u. A no muestra esa tendencia (polarización 0.19 a los 60 s).

## R2. Efecto de la interacción social con depredador (B frente a A)

Lote `principal_1m_t500`, con 1 marlín:

| Métrica | A | B | B − A [IC95] |
|---|---:|---:|---:|
| Supervivencia final | 0.970 ± 0.028 | 0.943 ± 0.041 | −0.027 [−0.047, −0.007] |
| Capturas por episodio | 0.90 ± 0.85 | 1.70 ± 1.22 | +0.80 [+0.20, +1.40] |
| Ataques por episodio | 2.40 | 3.25 | |
| Éxito de los ataques (capturas / ataques) | 0.38 | 0.52 | |
| Polarización | 0.21 ± 0.03 | 0.65 ± 0.11 | +0.44 [+0.40, +0.49] |
| Vecino más próximo (u) | 6.28 ± 0.14 | 1.88 ± 0.27 | −4.40 [−4.53, −4.26] |
| Energía consumida | 30.6 ± 4.7 | 45.9 ± 13.0 | +15.3 [+9.7, +21.2] |

Lote `presion_3m_t500`, con 3 marlines:

| Métrica | A | B | B − A [IC95] |
|---|---:|---:|---:|
| Supervivencia final | 0.838 ± 0.050 | 0.775 ± 0.089 | −0.063 [−0.098, −0.030] |
| Capturas por episodio | 4.85 ± 1.50 | 6.75 ± 2.67 | +1.90 [+0.90, +2.95] |
| Éxito de los ataques | 0.55 | 0.60 | |
| Energía consumida | 61.0 ± 5.9 | 68.2 ± 8.6 | +7.2 [+2.7, +11.6] |

En las condiciones experimentales probadas, agruparse se asocia con menor supervivencia. Con 1 y con 3 marlines, B pierde más sardinas que A y gasta más energía. El marlín ataca más veces y con más éxito a un cardumen compacto. Una explicación plausible es la siguiente:

- Las sardinas dispersas de A son más difíciles de *encontrar* dentro del cono de visión de 14 u.
- En B, una vez encontrado el cardumen, siempre hay una presa cerca.
- Muchos peces de B detectan al marlín a la vez. Todos aceleran para evadir, lo que eleva el gasto energético colectivo.

Las ventajas antidepredatorias de los cardúmenes descritas en la literatura, como el efecto de confusión, la dilución y la transferencia de información, no se reproducen porque el modelo **no incluye efecto de confusión**: el marlín siempre elige la sardina visible más cercana, sin penalización por la cantidad de presas. Es una hipótesis contrastable en trabajo futuro, no un hecho demostrado aquí.

La depredación también reduce la cohesión global. A los 60 s, el cardumen más grande de B tiene 20.3 peces con 1 marlín frente a 28.8 sin depredador, y la polarización baja de 0.97 a 0.75. Con 3 marlines, el tamaño medio de cardumen cae a 7.0 ± 2.3.

## R3. Respuesta alrededor de los ataques

`Tools/Analysis/event_response.py` promedia las métricas desde 5 s antes hasta 20 s después del inicio de cada ataque (`analysis_eventos/respuesta_ataques.png`). Con 1 marlín (42 ataques en B), la energía media cae antes del ataque, por la evasión a ráfaga durante la persecución, y se recupera en 5–8 s. La agregación se interrumpe durante unos 3 s: el grupo mayor pasa de 14.8 peces a −1 s a 14.5 a +2 s, y la polarización baja de 0.58 a 0.56. Después la agregación se reanuda, con un grupo mayor de 18 peces a +10 s y 21 a +20 s. Con 3 marlines (158 ataques en B), el patrón es similar y menos marcado.

El muestreo de 1 s, la superposición de ataques sucesivos y la tendencia general de agregación impiden atribuir causalmente la dinámica de fragmentación y reagrupación a un ataque. Un criterio exploratorio sobre los CSV (ventana completa, sin otro ataque entre −1 y +10 s, pérdida de al menos tres peces del grupo mayor entre 0 y +3 s y recuperación del tamaño inicial antes de +10 s) identificó 3 de 39 ventanas elegibles en B con un marlín y 2 de 24 con tres marlines. Como ejemplo, en B, semilla 12 (un marlín), un ataque comenzó a 42.78 s. El grupo máximo disminuyó de 16 a 12 peces entre 41 y 43 s, y después aumentó a 27 a los 46 s. Había 29 sardinas vivas en las tres muestras. La polarización correspondiente fue 0.691, 0.166 y 0.565. El criterio y el ejemplo fueron seleccionados tras examinar los datos. Su frecuencia depende de los umbrales y no permite establecer causalidad.

![Reproducción del ataque de la semilla 12](../../Results/principal_1m_t500/analysis_eventos/replay_seed12/replay.png)

**Figura.** Proyecciones XZ (arriba) y XY (abajo) de las posiciones y rumbos reproducidos con el ejecutor .NET 6 del experimento. Las sardinas del grupo más grande de cada instante se resaltan en turquesa y el marlín en naranja. El color identifica el grupo mayor de ese instante y su membresía puede cambiar. Las tres muestras coinciden con los conteos del CSV original. Se recalculó el tamaño del grupo a partir de distancias 3D de 3.5 u. Una reproducción directa en el runtime del editor Unity dio un resultado diferente, por lo que se usó la reproducción headless para mantener la correspondencia experimental.

## R4. Aprendizaje (C)

### Entrenamiento

Con ε = 0.2 constante, ni la recompensa por sardina ni la supervivencia durante el entrenamiento muestran una tendencia clara (`analysis/entrenamiento.png`). En el lote de 1500 episodios, la supervivencia media por bloque de 100 episodios oscila entre 0.934 y 0.944. La proporción de pares estado-acción válidos con un valor Q distinto de cero fue 33.5 % tras 100 episodios, 55.5 % tras 500 y 72.5 % tras 1500 (`inspect_policy.py`). Es una aproximación a la cobertura, porque un valor actualizado también puede acabar en cero. Con 500 episodios, cada pez tiene en promedio 69 de los 72 estados con amenaza con algún valor Q distinto de cero.

### Evaluación congelada en semillas reservadas

La huella SHA-256 de las tablas Q fue idéntica antes y después de cada episodio y en las 20 semillas de cada lote. `analyze.py` lo verifica.

| C tras N episodios de entrenamiento | 0 (acciones aleatorias) | 100 | 500 | 1500 | B (referencia) |
|---|---:|---:|---:|---:|---:|
| Supervivencia final | 0.933 ± 0.029 | 0.947 ± 0.023 | 0.943 ± 0.031 | 0.945 ± 0.035 | 0.943 ± 0.041 |
| Capturas | 2.00 ± 0.86 | 1.60 ± 0.68 | 1.70 ± 0.92 | 1.65 ± 1.04 | 1.70 ± 1.22 |
| Contactos | 26.7 | 21.9 | 18.9 | 24.5 | 19.8 |
| Energía consumida | 46.8 ± 11.0 | 41.2 ± 13.1 | 38.7 ± 12.6 | 44.3 ± 14.8 | 45.9 ± 13.0 |

Diferencias emparejadas frente a C sin entrenar (`compare_runs.py`, `paired_vs_first.csv`):

| Comparación | Energía consumida | Contactos | Capturas | Supervivencia |
|---|---:|---:|---:|---:|
| C(100) − C(0) | −5.6 [−14.0, +2.5] | −4.9 [−12.5, +2.7] | −0.40 [−0.90, +0.15] | +0.013 [−0.005, +0.030] |
| C(500) − C(0) | **−8.1 [−15.0, −1.6]** | **−7.8 [−13.6, −2.6]** | −0.30 [−0.80, +0.10] | +0.010 [−0.003, +0.025] |
| C(1500) − C(0) | −2.5 [−10.2, +5.2] | −2.3 [−8.7, +4.0] | −0.35 [−0.95, +0.20] | +0.012 [−0.007, +0.030] |

Comparación principal (C(500) − B, `principal_1m_t500`): las diferencias de las medias de supervivencia (0.000 [−0.020, +0.018]) y de capturas (0.0 [−0.6, +0.6]) son cercanas a cero, con incertidumbre en ambos sentidos. La energía consumida es menor en C (−7.2 [−12.2, −1.4]) y la distancia al vecino más próximo, algo mayor (+0.30 [+0.14, +0.47]). Con 1500 episodios, C − B da supervivencia +0.002 [−0.022, +0.025] y energía −1.5 [−9.0, +6.7]. Con 3 marlines y 500 episodios, C − B da supervivencia 0.000 [−0.057, +0.060] y energía +0.2 [−4.4, +4.7].

**Interpretación:**

- El efecto del aprendizaje es débil e **inestable**. Con 500 episodios, las sardinas entrenadas consumen menos energía y chocan menos que una política de acciones aleatorias en las mismas semillas; esos son los dos términos densos de la recompensa. Con 1500 episodios la mejora se reduce y deja de distinguirse del azar. La curva no es monótona. Las causas posibles son la tasa de aprendizaje constante (α = 0.2), la exploración constante (ε = 0.2) y la no estacionariedad de 30 aprendices simultáneos. Por eso, el resultado de 500 episodios no debe presentarse como una mejora consolidada.
- No mejoran de forma detectable la supervivencia frente a la línea base social fija (B). La señal de captura es escasa: unas 1.7 capturas por episodio entre 30 peces, es decir, cerca del 6 % de los peces recibe la penalización terminal en cada episodio.
- La inspección de la política greedy de C(500), dando el mismo peso a cada estado con valores Q distintos de cero y repartiendo uniformemente los empates, encuentra proporciones cercanas entre la evasión directa (36 %), vertical (35 %) y lateral (28 %). La cohesión baja, media y alta representa aproximadamente 32 %, 33 % y 34 %, respectivamente. Estas proporciones describen las preferencias de la tabla y pueden diferir de las frecuencias de acción durante la evaluación.
- La hipótesis 3 recibe respaldo parcial en eficiencia energética tras 500 episodios con un marlín, pero la evidencia de mejora de supervivencia y de eficiencia estable entre condiciones es insuficiente. Las mismas semillas de evaluación se reutilizaron para explorar distintas duraciones de entrenamiento. Seleccionar el mejor checkpoint o ajustar la recompensa tras observar estas cifras requeriría otra evaluación con semillas nuevas. Se conserva la configuración inicial para esta comparación.

## R5. Reproducibilidad y rendimiento

- Auditoría independiente con `Tools/Analysis/audit_results.py`: 6 lotes terminados, 2600 episodios Train y 340 Evaluate (2940 en total), 179340 muestras temporales. Los conteos de captura y ataque concuerdan con los eventos de cada episodio. Las semillas coinciden con la configuración, y las huellas SHA-256 se recalcularon a partir del contenido de los cuatro checkpoints y de la tabla inicial en cero de C(0), coincidiendo con las huellas registradas durante evaluación. Las líneas base A/B son idénticas por semilla a través de los cuatro lotes de la curva.
- Determinismo: los resultados de A y B coinciden exactamente en los lotes independientes `curva_t0`, `curva_t100` y `principal_1m_t500` (diferencia emparejada 0 en todas las semillas). C con 100 episodios también coincide con un lote piloto previo.
- Rendimiento: medido en un Intel Core i5-10300H (Windows 11, 1 hilo, sin render, incluida la escritura de CSV), con 1 marlín, 3 semillas y los escenarios B y C:

  | Sardinas | ms por tick | Episodio de 60 s | Respecto al tiempo real |
  |---:|---:|---:|---:|
  | 30 | 0.11–0.15 | 0.3–0.4 s | ×140–180 |
  | 100 | 1.0–1.1 | 3.0–3.4 s | ×18–20 |
  | 300 | 9.8–9.9 | 29.4–29.7 s | ×2 |

  El coste crece aproximadamente de forma cuadrática. En un cardumen compacto, cada pez procesa a todos los vecinos dentro de su radio de percepción de 7 u, y la rejilla no reduce ese número. Las 30 sardinas de los experimentos permiten lotes de cientos de episodios en minutos. La demo de 150 sardinas sigue funcionando por encima del tiempo real en la simulación lógica, sin contar el render. Una interacción topológica (k vecinos más cercanos) reduciría el coste, pero cambiaría el modelo de comportamiento.

## Amenazas a la validez

- Parámetros cualitativos, no calibrados con datos de *Sardinops sagax* ni *Kajikia audax*.
- 20 semillas por condición; los IC bootstrap son descriptivos.
- Población pequeña (30 sardinas) y volumen fijo; la densidad influye en la tasa de encuentro.
- El marlín no tiene efecto de confusión ni caza cooperativa; esto probablemente explica que la agrupación no proteja.
- Ambiente no estacionario para el Q-Learning (30 aprendices simultáneos), ε constante y recompensa con señal terminal escasa.
- Las métricas de cardumen dependen del umbral de 3.5 u, fijado antes de los experimentos.
- Se comprobó visualmente un ejemplo reproducido de dispersión y recuperación mediante proyecciones de las coordenadas headless. Las capturas artísticas de la demo (150 sardinas y 2 marlines) ilustran otro escenario. El ensayo interactivo de la cámara, selección y animaciones se reserva para la presentación.

## Reproducción

```powershell
& 'Tools/ExperimentCli/Run.ps1' --run-id principal_1m_t500 --train 500 --eval-seeds 20
& 'Tools/ExperimentCli/Run.ps1' --run-id presion_3m_t500 --predators 3 --train 500 --eval-seeds 20
& 'Tools/ExperimentCli/Run.ps1' --run-id curva_t0 --train 0 --eval-seeds 20
& 'Tools/ExperimentCli/Run.ps1' --run-id control_sin_depredador --predators 0 --train 0 --eval-seeds 20 --scenarios AB
python Tools/Analysis/analyze.py Results/principal_1m_t500
python Tools/Analysis/compare_runs.py Results/curva_t0 Results/curva_t100 Results/principal_1m_t500 Results/curva_t1500 --output Results/curva_evaluacion
python Tools/Analysis/event_response.py Results/principal_1m_t500 --output Results/principal_1m_t500/analysis_eventos
python Tools/Analysis/inspect_policy.py Results/principal_1m_t500/checkpoint_q.bin
python Tools/Analysis/audit_results.py Results
# Usar una ruta nueva en cada reproducción.
& 'Tools/ExperimentCli/Run.ps1' --replay-evidence 'Temp/replay_seed12/positions.csv'
python Tools/Analysis/plot_replay.py 'Temp/replay_seed12/positions.csv' --output 'Temp/replay_seed12/replay.png'
```
