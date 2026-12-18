# Esquema de la presentación (≈ 12–15 min)

Borrador de la estructura; las figuras indicadas ya existen en `Results/`. El énfasis está en los resultados, no en el arte.

1. **Pregunta.** ¿Puede el aprendizaje individual mejorar la supervivencia de un cardumen sin un controlador central? Sardina del Pacífico frente a marlín rayado; referencia: Bartashevich et al. (2024), cuyo modelo es 2D y que aquí se extiende a 3D.
2. **Modelo.** Volumen 3D de 50 × 24 × 50 u con paso fijo de 0.02 s y percepción local. Autómatas de la sardina (Explorar/Agruparse/Evadir/Recuperarse) y del marlín (Explorar/Perseguir/Atacar/Recuperarse). Diagrama del tick (instantánea → intenciones → integración → capturas → eventos).
3. **Demo** (escena `Demo_OceanoAbierto` o `Fase2_DepredadorPresa`). Mostrar la formación del cardumen y un ataque. Hay que grabarla antes, porque la verificación en Play Mode está pendiente.
4. **Aprendizaje.** 78 estados × 9 acciones (cohesión × maniobra) y la recompensa por intervalo. Train con ε = 0.2 y evaluación congelada con la huella SHA-256 verificada.
5. **Diseño experimental.** Escenarios A/B/C, 20 semillas reservadas, emparejamiento por semilla, entrenamiento con semillas exclusivas.
6. **Resultado 1: emergencia.** `control_sin_depredador/analysis/series_sin_depredador.png`: de 6 grupos a los 2 s a un cardumen de unos 29 peces con polarización 0.97.
7. **Resultado 2: agruparse no protege en este modelo.** `principal_1m_t500/analysis/comparacion_emparejada.png` y la tabla B−A con 1 y 3 marlines. Explicar la tasa de encuentro, el éxito de ataque y la ausencia del efecto de confusión.
8. **Resultado 3: depredación y cohesión.** `series_evaluacion.png` y `analysis_eventos/respuesta_ataques.png`.
9. **Resultado 4: aprendizaje.** `Results/curva_evaluacion/curva_evaluacion.png`. Con 500 episodios, C gasta menos energía y choca menos que C aleatorio, pero la mejora no se mantiene a 1500 episodios. C no sobrevive más que B. Mostrar los números honestos: la hipótesis 3 no se confirma.
10. **Limitaciones y trabajo futuro.** Efecto de confusión en el marlín, recompensa con más señal (por ejemplo, la distancia al marlín) o ε decreciente, más semillas y más sardinas, muestreo fino para analizar la fragmentación.
11. **Conclusiones.**
