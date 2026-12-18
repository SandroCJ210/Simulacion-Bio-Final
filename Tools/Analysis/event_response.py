"""Event-triggered average of school metrics around marlin attacks.

For each `attack_started` event in the evaluation episodes, the 1 s timeseries
samples from -PRE to +POST seconds (relative to the sample at or before the
attack) are collected and averaged per scenario. Attacks are not independent
(a later attack can fall inside the window of an earlier one) and the 1 s
sampling limits time resolution, so this is a descriptive view of dispersion
and regrouping, not a causal estimate. Windows cut by the episode end are
dropped.
"""

import argparse
import csv
import statistics
from collections import defaultdict
from pathlib import Path

PANELS = (("max_cluster_size", "Cardumen más grande"), ("cluster_count", "Número de cardúmenes (≥2)"),
          ("isolated_prey", "Sardinas aisladas"), ("polarization", "Polarización"),
          ("mean_nearest_neighbor_dist", "Distancia al vecino más próximo"), ("mean_energy", "Energía media"))
COLORS = {"A": "#64748b", "B": "#2563eb", "C": "#dc2626"}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("run", type=Path)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--pre", type=int, default=5)
    parser.add_argument("--post", type=int, default=20)
    args = parser.parse_args()

    series = defaultdict(dict)
    with (args.run / "timeseries.csv").open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.DictReader(stream):
            if row["mode"].lower() == "evaluate":
                series[(row["scenario"], row["seed"])][round(float(row["sim_time_s"]))] = row

    windows = defaultdict(lambda: defaultdict(list))
    attacks = defaultdict(int)
    with (args.run / "events.csv").open(encoding="utf-8-sig", newline="") as stream:
        for event in csv.DictReader(stream):
            if event["mode"].lower() != "evaluate" or event["event_type"] != "attack_started":
                continue
            samples = series[(event["scenario"], event["seed"])]
            anchor = int(float(event["sim_time_s"]))
            offsets = range(-args.pre, args.post + 1)
            if any(anchor + k not in samples for k in offsets):
                continue
            attacks[event["scenario"]] += 1
            for metric, _ in PANELS:
                for k in offsets:
                    text = samples[anchor + k][metric]
                    if text not in ("", "NA"):
                        windows[(event["scenario"], metric)][k].append(float(text))

    args.output.mkdir(parents=True, exist_ok=True)
    rows = []
    for (scenario, metric), by_offset in sorted(windows.items()):
        for k, values in sorted(by_offset.items()):
            rows.append({"scenario": scenario, "metric": metric, "offset_s": k, "n": len(values),
                         "mean": statistics.mean(values),
                         "sd": statistics.stdev(values) if len(values) > 1 else "NA"})
    with (args.output / "respuesta_ataques.csv").open("w", encoding="utf-8", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=["scenario", "metric", "offset_s", "n", "mean", "sd"])
        writer.writeheader()
        writer.writerows(rows)
    print("Attacks with a complete window:", dict(attacks))

    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt

    fig, axes = plt.subplots(2, 3, figsize=(13, 7), constrained_layout=True)
    for ax, (metric, label) in zip(axes.flat, PANELS):
        for scenario in sorted(attacks):
            data = [(r["offset_s"], r["mean"]) for r in rows if r["scenario"] == scenario and r["metric"] == metric]
            if data:
                x, y = zip(*data)
                ax.plot(x, y, marker=".", color=COLORS.get(scenario), label=f"{scenario} (n={attacks[scenario]})")
        ax.axvline(0, color="#111827", linewidth=0.8, linestyle=":")
        ax.set(title=label, xlabel="Segundos desde el inicio del ataque")
    axes.flat[0].legend(fontsize=8)
    fig.suptitle("Respuesta del cardumen alrededor de los ataques (promedio por ataque, evaluación)")
    fig.savefig(args.output / "respuesta_ataques.png", dpi=180)
    print(f"Wrote {args.output / 'respuesta_ataques.png'}")


if __name__ == "__main__":
    main()
