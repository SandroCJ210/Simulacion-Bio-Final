"""Plot paired differences from each staged learning-variant evaluation."""
import argparse
import csv
from pathlib import Path

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt


LABELS = {
    "original": "Q original · 100", "original300": "Q original · 300",
    "original500": "Q original · 500", "closing": "Estado de aproximación",
    "danger": "Penalización de peligro", "decay": "Decaimiento α/ε",
    "combined": "Todas las mejoras", "burst": "Ráfaga adaptable · 100",
    "burst300": "Ráfaga adaptable · 300", "fixedmoderate": "Ráfaga moderada fija",
    "untrainedburst": "Ráfaga adaptable sin entrenar",
}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    stages = (("screen", "Selección · 1 marlín"),
              ("confirm", "Confirmación · 1 marlín"),
              ("pressure", "Transferencia del diseño · 3 marlines"))
    metrics = (("survival_final", 100, "Supervivencia (puntos porcentuales)"),
               ("energy_spent_total", 1, "Energía consumida (u)"))
    fig, axes = plt.subplots(3, 2, figsize=(13, 12), constrained_layout=True)
    for row_index, (stage, title) in enumerate(stages):
        with (args.root / f"{stage}_comparison.csv").open(encoding="utf-8", newline="") as stream:
            values = list(csv.DictReader(stream))
        for ax, (metric, scale, xlabel) in zip(axes[row_index], metrics):
            rows = {row["policy"]: row for row in values if row["reference"] == "B" and row["metric"] == metric}
            policies = [policy for policy in LABELS if policy in rows]
            for i, policy in enumerate(policies):
                data = rows[policy]
                mean, low, high = [float(data[field]) * scale for field in ("difference", "low", "high")]
                color = "#087f8c" if policy in ("burst", "burst300") else "#64748b"
                ax.errorbar(mean, i, xerr=[[mean - low], [high - mean]], color=color,
                            fmt="o", capsize=3, markersize=5)
            ax.axvline(0, color="#475569", linestyle="--", linewidth=1)
            ax.set(yticks=range(len(policies)), yticklabels=[LABELS[p] for p in policies],
                   xlabel=xlabel, title=title)
            ax.invert_yaxis()
            ax.grid(axis="x", alpha=0.2)
    fig.suptitle("Diferencias frente al comportamiento social fijo (B)\n20 semillas emparejadas por etapa · intervalos bootstrap descriptivos del 95 %", fontsize=15)
    fig.savefig(args.output, dpi=180)
    plt.close(fig)


if __name__ == "__main__":
    main()
