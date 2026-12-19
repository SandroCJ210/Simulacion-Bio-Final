# Revisión experimental del Q-Learning

## Motivación y modificaciones

La fase 4 mostró aprendizaje individual real y una mejora energética puntual, pero la supervivencia de C frente a B fue incierta y ampliar el entrenamiento a 1500 episodios no consolidó la mejora. Se ensayaron cuatro modificaciones aisladas y una combinación, conservando intactas las políticas históricas, sus checkpoints y los tratamientos originales.

| Variante | Modificación | Justificación |
|---|---|---|
| original | 78 estados × 9 acciones, α = ε = 0.2 | Referencia con presupuesto igual |
| closing | 150 estados × 9 acciones | Separa amenazas visibles que cierran distancia de las demás, con el signo de (velocidad propia − velocidad del marlín) · posición relativa. Las amenazas recordadas tienen movimiento desconocido y comparten la categoría sin aproximación detectada. |
| danger | Penalización adicional por exposición | Por segundo bajo amenaza visible, −(1 − d/R)², donde R es el radio perceptivo y d la distancia local. Conserva supervivencia, captura, energía y contacto. |
| burst | 78 estados × 18 acciones | Duplica las nueve estrategias bajo amenaza con una ráfaga moderada, a mitad del intervalo entre crucero y ráfaga máxima (3.8 y 7 u/s, objetivo moderado 5.4 u/s). Sin amenaza siguen siendo válidas solo las acciones 0, 3 y 6. |
| decay | α y ε lineales por episodio, de 0.2 a 0.05 y 0.02 | Reducir la actualización y exploración tardías en un entrenamiento de duración definida. |
| combined | Las cuatro modificaciones conjuntamente | Explorar interacciones entre cambios. |

El estado ampliado mantiene una tabla individual compacta. La señal de peligro es una variante experimental que modifica el objetivo de recompensa y puede inducir conductas diferentes. Ng, Harada y Russell (1999) explican las condiciones bajo las cuales el modelado de recompensa preserva políticas óptimas; nuestra penalización por exposición no presupone esa propiedad. [Artículo](https://people.eecs.berkeley.edu/~pabbeel/cs287-fa09/readings/NgHaradaRussell-shaping-ICML1999.pdf). La discretización, el muestreo y la estabilidad importan para la convergencia teórica de Q-Learning, como describen Watkins y Dayan (1992). El entorno con varios aprendices simultáneos no garantiza esas condiciones. [Artículo](https://www.gatsby.ucl.ac.uk/~dayan/papers/wd92.html).

## Protocolo

Todos los lotes mantienen 30 sardinas, episodios de 60 s, paso 0.02 s e intervalo de decisión 0.5 s. Se conserva la física de captura, giro, aceleración, energía y percepción. Cada etapa usa 20 semillas de evaluación emparejadas, excluidas del entrenamiento.

1. Selección con un marlín. Seis variantes entrenadas 100 episodios con semillas 200000–200099, evaluadas en 400001–400020. Se selecciona la mayor supervivencia, usando el gasto energético como desempate. También se evalúa el checkpoint original de 500 episodios.
2. Confirmación independiente con un marlín. Se congelan los checkpoints de original y burst de 100 episodios y se evalúan en 500001–500020. Se comparan también 300 episodios (misma secuencia de entrenamiento ampliada), el original histórico de 500 episodios, una política B de ráfaga moderada fija y C con 18 acciones y Q en cero.
3. Prueba de presión. Se reentrena original y burst con tres marlines durante 100 episodios (semillas 300000–300099) y se evalúa en 600001–600020 junto con las líneas base y ambos controles. Es una prueba de generalización del diseño, con entrenamiento propio para esa condición.

La tabla de selección se usa únicamente para elegir la variante. Las comparaciones de confirmación y presión son independientes de esa selección. La estimación de incertidumbre es bootstrap emparejado descriptivo con 2000 remuestreos, sin corrección por comparaciones múltiples. Las huellas de los checkpoints se recalcularon y coinciden con las huellas de evaluación, incluidas las tablas en cero del control sin entrenar. En total se completaron 18 lotes, 1400 episodios Train y 480 episodios Evaluate. Los resultados originales siguen en sus carpetas y el nuevo conjunto se guarda en `Results/learning_revision/`.

## Resultados

### Selección, un marlín

| Política | Supervivencia | Energía |
|---|---:|---:|
| A independiente | 97.00 % | 29.93 |
| B social fija | 94.83 % | 40.31 |
| Q original, 100 | 93.83 % | 37.20 |
| Q original, 500 | 92.17 % | 35.34 |
| closing | 94.50 % | 35.12 |
| danger | 93.50 % | 45.38 |
| burst | 96.50 % | 26.89 |
| decay | 94.50 % | 38.32 |
| combined | 95.00 % | 36.59 |

La variante burst fue elegida. Frente a Q original de 100 episodios, mejora la supervivencia en 2.67 puntos porcentuales [1.00, 4.50] y reduce la energía en 10.31 u [−18.36, −2.50]. Frente a B, el ahorro energético es 13.42 u [−21.62, −6.00], y el intervalo de supervivencia incluye cero. Las variantes closing, danger, decay y combined no respaldan su adopción en esta prueba. Danger incrementa el gasto observado, compatible con el coste de intentar mantener mayor distancia. El decaimiento conjunto de α y ε no permite atribuir efectos separados a cada parámetro.

### Confirmación independiente, un marlín

| Política | Supervivencia | Energía |
|---|---:|---:|
| A independiente | 96.67 % | 29.18 |
| B social fija | 95.00 % | 44.70 |
| B con ráfaga moderada fija | 97.00 % | 34.10 |
| Q original, 100 | 93.17 % | 41.75 |
| Q original, 300 | 94.67 % | 36.40 |
| Q original, 500 | 93.50 % | 37.67 |
| Ráfaga adaptable sin entrenar | 94.50 % | 40.14 |
| Ráfaga adaptable, 100 | 96.83 % | 28.34 |
| Ráfaga adaptable, 300 | 96.67 % | 32.07 |

Burst(100) frente a B mejora la supervivencia 1.83 puntos [0.17, 3.50] y consume 16.36 u menos [−23.28, −10.06], un 36.6 % de ahorro. Frente a Q original(100), mejora 3.67 puntos [2.17, 5.00] y ahorra 13.41 u [−20.59, −5.37]. Frente a la misma ampliación de acciones sin entrenar, mejora 2.33 puntos [0.67, 4.17] y ahorra 11.81 u [−20.09, −2.45]. Esto aporta evidencia de beneficio del entrenamiento condicionado a ese espacio de acciones.

Frente a la alternativa fija moderada, burst(100) presenta supervivencia comparable en esta muestra, diferencia −0.17 puntos [−1.67, 1.33], y ahorro medio de 5.76 u [−11.59, 0.05]. La incertidumbre incluye cero. Por tanto, la nueva acción explica parte de la ventaja frente a B original y la superioridad de aprender sobre la mejor referencia fija es todavía incierta. Burst(300) conserva el ahorro frente a B (12.63 u [−19.25, −6.01]), aunque el efecto se reduce. Su supervivencia media es similar a burst(100). Las preferencias de tabla para la ráfaga moderada son 58 % y 57 % tras 100 y 300 episodios respectivamente (estados con valores Q distintos de cero ponderados uniformemente, empates repartidos). No son frecuencias observadas de decisiones.

### Tres marlines

| Política | Supervivencia | Energía |
|---|---:|---:|
| A independiente | 82.33 % | 60.94 |
| B social fija | 78.33 % | 65.68 |
| B moderada fija | 83.17 % | 57.54 |
| Q original, 100 | 74.17 % | 68.01 |
| Ráfaga adaptable sin entrenar | 75.67 % | 61.95 |
| Ráfaga adaptable, 100 | 78.33 % | 58.81 |

La ráfaga adaptable frente a Q original mejora 4.17 puntos [0.33, 7.83] y ahorra 9.20 u [−14.40, −4.02]. Frente a B original, el ahorro es 6.86 u [−12.06, −1.65], con supervivencia media igual y un intervalo de diferencia [−4.67, 4.67] puntos. Sin embargo, frente a la estrategia moderada fija pierde 4.83 puntos de supervivencia [−9.50, −0.33], con mayor gasto medio de 1.28 u [−3.93, 6.47]. La ventaja frente al control sin entrenar es incierta.

![Diferencias por variante y etapa](../../Results/learning_revision/comparison.png)

## Decisión

La regulación individual de la rapidez de evasión es la modificación con resultados más sólidos frente al Q-Learning anterior y una ventaja energética reproducida frente al B original. El entrenamiento contribuye al resultado con un marlín, según el control de acciones sin aprendizaje. Frente a la política fija moderada, la evidencia de superioridad sigue siendo insuficiente y bajo tres marlines la supervivencia de la política aprendida es menor. Se recomienda usar burst como variante experimental de referencia para C con un marlín, conservando el Q-Learning y los checkpoints originales para reproducibilidad. No se adopta como política universal ni se modifica la recompensa, el estado ni el decaimiento por defecto. Los resultados son cualitativos, dependen de 20 semillas por etapa y una única secuencia de entrenamiento por condición. Una mejora posterior debería probar diferentes semillas de entrenamiento y nuevos controles fijos, y medir retrospectivamente la exposición y los estados de amenaza, antes de ajustar otra vez la recompensa.

Para usar el checkpoint de 100 episodios en Unity, elegir Adaptive y activar `Config > Learning > Variable Burst`, con el resto de hiperparámetros originales y la configuración física de un marlín/30 sardinas. Copiar el checkpoint de `Results/learning_revision/screen_burst/checkpoint_q.bin` a la ruta compatible con `checkpointFileName` en el modo Evaluate. La firma de configuración impide cargarlo con una población o parámetros incompatibles. Los archivos de revisión de 300 episodios y tres marlines se mantienen por separado.

## Reproducción y comprobación

Los comandos exactos están registrados en cada `config.json`. Para volver a calcular los resúmenes en archivos nuevos:

```powershell
python -B Tools/Analysis/compare_learning_revision.py Results/learning_revision --output Temp/revision_screen.csv
python -B Tools/Analysis/compare_learning_revision.py Results/learning_revision --prefix confirm_ --reference confirm_original --historical original500_confirm --output Temp/revision_confirm.csv
python -B Tools/Analysis/compare_learning_revision.py Results/learning_revision --prefix pressure_ --reference pressure_original --historical none --output Temp/revision_pressure.csv
```

El script `plot_learning_revision.py` genera la figura a partir de los tres resúmenes guardados. Las 102 comprobaciones del motor y las siete pruebas del analizador pasan. El análisis verifica semillas, configuración física, conteos, muestras y huellas de los checkpoints, sin regenerar datos anteriores.
