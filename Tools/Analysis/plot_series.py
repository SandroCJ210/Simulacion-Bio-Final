"""Plot evaluation time series (mean ± SD over seeds) for any run folder.

Complements analyze.py for runs it does not accept, such as the no-predator
control (scenarios A/B only, no training).
"""

import argparse
import csv
import statistics
from collections import defaultdict
from pathlib import Path

PANELS = (("polarization", "Polarización"), ("mean_nearest_neighbor_dist", "Distancia al vecino más próximo"),
          ("isolated_prey", "Sardinas aisladas"), ("max_cluster_size", "Cardumen más grande"),
          ("cluster_count", "Número de cardúmenes (≥2)"), ("survival_fraction", "Supervivencia"))
COLORS = {"A": "#64748b", "B": "#2563eb", "C": "#dc2626"}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run", type=Path)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--title", default="")
    args = parser.parse_args()

    bins = defaultdict(list)
    with (args.run / "timeseries.csv").open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.DictReader(stream):
            if row["mode"].lower() == "evaluate":
                bins[(row["scenario"], float(row["sim_time_s"]))].append(row)

    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt

    fig, axes = plt.subplots(2, 3, figsize=(13, 7), constrained_layout=True)
    for ax, (metric, label) in zip(axes.flat, PANELS):
        for scenario in sorted({s for s, _ in bins}):
            points = []
            for (s, t), rows in sorted(bins.items()):
                values = [float(r[metric]) for r in rows if s == scenario and r[metric] not in ("", "NA")]
                if s == scenario and values:
                    sd = statistics.stdev(values) if len(values) > 1 else 0.0
                    points.append((t, statistics.mean(values), sd))
            if not points:
                continue
            t, m, sd = zip(*points)
            ax.plot(t, m, color=COLORS.get(scenario), label=scenario)
            ax.fill_between(t, [a - b for a, b in zip(m, sd)], [a + b for a, b in zip(m, sd)],
                            color=COLORS.get(scenario), alpha=0.15)
        ax.set(title=label, xlabel="Tiempo simulado (s)")
    axes.flat[0].legend()
    if args.title:
        fig.suptitle(args.title)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    fig.savefig(args.output, dpi=180)
    print(f"Wrote {args.output}")


if __name__ == "__main__":
    main()
