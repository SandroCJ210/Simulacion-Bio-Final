# Borrador: metodología del entorno, los depredadores y los experimentos

Borrador técnico para las secciones 4 y 6 del artículo (tarea P2.6). Todos los valores proceden de `SimulationConfig` en el commit de los experimentos y se repiten en cada `config.json`. Son parámetros cualitativos en unidades de escena; no son medidas biológicas calibradas. La metodología del aprendizaje (estado, acciones y recompensa) la redacta Persona 1; aquí solo se resume lo necesario para el diseño experimental.

## 4.x Entorno tridimensional y actualización

El océano abierto se representa como un volumen finito de 50 × 24 × 50 u (semiejes 25, 12 y 25), con Y como eje vertical. Ningún eje está restringido: posición, velocidad, rumbo y giro son vectores 3D. Los agentes se mantienen dentro del volumen con una **contención suave**: a menos de 5 u de una cara reciben un empuje hacia el interior, que crece con la proximidad (peso 3) y se suma a su dirección deseada. Una restricción dura solo evita que salgan por errores numéricos. No hay obstáculos, refugios, corrientes ni alimento.

El mundo avanza con un **paso fijo** de Δt = 0.02 s, independiente del render (`SimulationWorld.Step`). Cada tick sigue este orden:

1. Todos los agentes construyen su observación local a partir de la **misma instantánea** del tick anterior (doble búfer), de modo que nadie lee posiciones ya actualizadas por otro.
2. Cada agente devuelve una intención de movimiento (dirección deseada y rapidez). El motor aplica una sola vez el límite de giro, la aceleración, la velocidad máxima, la energía y la contención.
3. Se intercambian los búferes y se resuelven las capturas.
4. Se reconstruye el índice espacial y se detectan los contactos nuevos.
5. Al final de cada intervalo de decisión (0.5 s = 25 ticks) se emiten los cambios de energía, y se comprueba el fin del episodio.

El índice espacial es una rejilla hash 3D uniforme cuyo lado es el mayor radio de consulta de la sardina. Devuelve candidatos filtrados por distancia exacta y ordenados por identificador. En las pruebas, la rejilla coincide con una búsqueda exhaustiva sobre 400 puntos con coordenadas negativas, fronteras de celda y radios mayores que una celda.

Dos flujos de números aleatorios separados, derivados de la semilla del episodio, controlan la aparición y el comportamiento. Así, el ruido de exploración no altera las posiciones iniciales y los tres escenarios empiezan desde la misma configuración para cada semilla.

### Locomoción y energía

| Parámetro | Sardina | Marlín |
|---|---:|---:|
| Velocidad de crucero (u/s) | 3.8 | 3.2 |
| Velocidad de ráfaga (u/s) | 7.0 | 10.0 |
| Aceleración (u/s²) | 8 | 6 |
| Giro máximo (rad/s) | 2.7 | 1.4 |
| Gasto a ráfaga máxima (energía/s) | 0.25 | 0.20 |
| Recuperación a crucero o menos (energía/s) | 0.08 | 0.10 |
| Radio corporal (u) | 0.25 | 0.60 |

La energía está normalizada en [0, 1]. Nadar por encima de la velocidad de crucero consume energía en proporción lineal al exceso. Nadar a crucero o más lento la recupera. Sin energía, la rapidez se limita a la de crucero. El marlín es más rápido en ráfaga pero gira peor. Esta relación cualitativa entre maniobrabilidad y velocidad motiva las maniobras de evasión lateral y vertical. No se atribuyen cifras exactas a las especies.

### Percepción

- **Sardina:** vecinas dentro de 7 u, en todas las direcciones. Para simplificar se supone visión casi omnidireccional. Detecta al marlín más cercano dentro de 10 u y recuerda su última posición durante 1.25 s.
- **Marlín:** sardinas dentro de 14 u y de un cono de visión de semiángulo 110° (sin ver detrás de sí). Detecta otros marlines dentro de 14 u para evitarlos.

Ningún agente accede a posiciones globales, al centro del cardumen ni a las métricas.

## 4.y Autómata del marlín (reglas fijas, sin aprendizaje)

El marlín tiene cuatro estados: **Explorar → Perseguir → Atacar → Recuperarse → Explorar**.

- **Explorar:** nada a velocidad de crucero con un rumbo que cambia por ruido acotado (peso 0.65).
- **Perseguir:** elige la sardina visible más cercana (si hay empate, el menor identificador) y nada hacia su última posición observada a 6 u/s. Si deja de verla, la recuerda durante 1.5 s; pasado ese tiempo, abandona el objetivo y vuelve a explorar. Puede cambiar de objetivo si pierde el actual.
- **Atacar:** comienza solo si el objetivo está visible en ese tick, a ≤ 3.5 u y con energía ≥ 0.25. Es una ráfaga de 0.8 s a velocidad máxima, comprometida con el último objetivo.
- **Recuperarse:** tras una captura, un ataque fallido o el agotamiento, nada a 2 u/s durante al menos 2.5 s y hasta recuperar una energía ≥ 0.5.

Cuando hay varios marlines, cada uno aplica las mismas reglas con sus propios sensores. Además se repelen mutuamente dentro de 4 u (peso 2). No existe un líder ni una coordinación global. Las reglas y parámetros del marlín son idénticos en todos los escenarios y en el entrenamiento.

## 4.z Captura y contactos

Solo un marlín en estado Atacar puede capturar. La captura ocurre si la **distancia mínima entre los segmentos** recorridos por el marlín y la sardina durante el tick es ≤ 0.6 u. Este barrido evita que una ráfaga atraviese a la presa entre dos ticks sin detectarla. Si hay varios candidatos, se resuelven por distancia y luego por identificador. Cada sardina se captura una sola vez y cada marlín captura como máximo una por tick.

En el orden de eventos, el motor emite primero el último cambio de energía de la sardina y después el evento de captura mientras la sardina sigue viva. Así, el aprendizaje puede cerrar la transición terminal antes de que el motor la retire. La sardina capturada deja de recibir decisiones y desaparece de todas las consultas. Un contacto se registra cuando dos cuerpos empiezan a solaparse, no en cada tick que permanecen en contacto.

## 4.w Reglas de la sardina (resumen; detalle de Persona 1)

La sardina combina en 3D separación (radio 1.3 u), alineación y cohesión con los vecinos locales, exploración y, en estado Evadir, una evasión prioritaria de peso 4. Tiene un autómata Explorar/Agruparse/Evadir/Recuperarse y nada a ráfaga mientras evade. Las tres maniobras de evasión son directa (alejarse), lateral (alejarse con desvío horizontal) y vertical (alejarse con cambio de profundidad).

## 6. Diseño experimental

### 6.1 Escenarios

| Escenario | Interacción social | Evasión | Aprendizaje |
|---|---|---|---|
| A · independientes | Solo separación (evitación de choques) | Directa, fija | No |
| B · colectivos | Separación, alineación y cohesión | Directa, fija | No |
| C · adaptativos | Separación, alineación y cohesión | La elige la tabla Q | Q-Learning individual |

Volumen, física, energía, percepción, depredadores y captura son idénticos en los tres escenarios. Las únicas variables controladas son la interacción social (A frente a B) y la política aprendida (B frente a C). En C, cada sardina elige cada 0.5 s una de 9 combinaciones (3 intensidades de cohesión × 3 maniobras de evasión), según una tabla Q propia de 78 estados.

### 6.2 Protocolo

1. **Entrenamiento de C:** se ejecutan N episodios consecutivos de 60 s en modo Train, cada uno con una semilla distinta (100000 + e). Las tablas Q se conservan entre episodios, incluidas las de las sardinas capturadas. En cada episodio se reinician posiciones, velocidades, energía, memoria corta y estados. Al final se guarda el checkpoint.
2. **Evaluación:** A, B y C se ejecutan con las mismas **20 semillas reservadas (1–20)**, nunca usadas en el entrenamiento. C carga el checkpoint desde el disco y se evalúa con ε = 0, sin actualizar Q. La huella SHA-256 de las tablas y los contadores de actualización se registra antes y después de cada episodio; debe ser idéntica en todos.
3. **Comparaciones emparejadas por semilla:** B−A (efecto de la interacción social) y C−B (efecto del aprendizaje).

Ejecuciones realizadas (todas con 30 sardinas, episodios de 60 s y semillas de evaluación 1–20):

| Ejecución | Marlines | Entrenamiento de C | Propósito |
|---|---:|---:|---|
| `principal_1m_t500` | 1 | 500 episodios | Comparación principal A/B/C |
| `curva_t0`, `curva_t100`, `curva_t1500` | 1 | 0, 100, 1500 | Evaluación según la cantidad de entrenamiento (t0 = acciones aleatorias) |
| `presion_3m_t500` | 3 | 500 episodios | Mayor presión de depredación |
| `control_sin_depredador` | 0 | — | Formación de cardúmenes sin amenaza (A frente a B) |

### 6.3 Métricas

Se registran cada 1 s simulado, además del instante inicial y el final, sobre las sardinas vivas (ver `Tools/ExperimentCli/README.md`):

- Supervivencia: vivas / iniciales; el denominador es fijo.
- Capturas y ataques.
- Polarización ‖⟨v̂ᵢ⟩‖.
- Número de cardúmenes y su tamaño: componentes conexas del grafo de proximidad 3D con umbral de 3.5 u, excluidos los peces aislados, que se informan aparte.
- Distancia media al vecino más próximo.
- Energía media y gasto energético acumulado.
- Recompensa Q (solo en C).

Los promedios por episodio excluyen el instante 0, que corresponde a posiciones aleatorias. Las métricas globales se calculan solo para el análisis y nunca se entregan a los agentes.

### 6.4 Estadística

Para cada escenario se informan la media y la desviación estándar muestral sobre las 20 semillas. Las diferencias se calculan emparejadas por semilla, con un intervalo bootstrap del 95 % (2000 remuestreos, semilla fija). Son intervalos descriptivos, no pruebas de hipótesis formales. Con 20 semillas, una diferencia de una captura por episodio queda cerca del límite de resolución.

### 6.5 Reproducibilidad

Cada carpeta de `Results/` contiene `config.json`, con el commit del código, el hardware, la línea de comandos y la configuración completa, además de los CSV y el checkpoint evaluado. Un lote se reproduce con:

```powershell
& 'Tools/ExperimentCli/Run.ps1' --run-id <id> --train 500 --eval-seeds 20 [--predators 3]
python Tools/Analysis/analyze.py Results/<id>
```

Con el mismo binario y la misma semilla, las trayectorias son deterministas en la misma máquina: los resultados de A y B coinciden exactamente entre ejecuciones independientes (ver resultados). No se promete determinismo bit a bit entre plataformas.

## Validación del simulador (resumen para el artículo)

La suite `Tools/SimulationChecks` contiene 97 comprobaciones automáticas. Cubre:

- Giro limitado y movimiento vertical.
- Rejilla espacial frente a búsqueda exhaustiva.
- Transiciones del autómata del marlín, como perder el objetivo, atacar solo a corta distancia y respetar el cooldown.
- Captura única con barrido.
- Retiro de la sardina capturada de las consultas.
- Orden de los eventos terminales.
- Energía acotada y ausencia de NaN.
- Determinismo por semilla y reinicio de episodio.
- Cambios de Q en Train y congelación en Evaluate.
- Persistencia del checkpoint.
- Métricas de cardumen y exportación.
