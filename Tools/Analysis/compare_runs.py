"""Compare evaluation results across several experiment folders.

Used for the evaluation learning curve (the same held-out seeds evaluated after
0, 100, 500 and 1500 training episodes) and for control runs that analyze.py
does not accept (no training, or only scenarios A/B). Reads episodes.csv and
config.json from each folder; it does not validate as strictly as analyze.py,
so run analyze.py on every folder that includes training.
"""

import argparse
import csv
import json
import random
import statistics
from collections import defaultdict
from pathlib import Path

METRICS = ("survival_final", "captures", "attacks", "contacts", "mean_polarization", "mean_cluster_size",
           "mean_cluster_count", "mean_isolated_prey", "mean_nearest_neighbor_dist", "energy_spent_total")


def value(text):
    return None if text is None or text.strip().upper() in {"", "NA"} else float(text)


def load(folder):
    config = json.loads((folder / "config.json").read_text(encoding="utf-8-sig"))
    if config.get("status") != "completed":
        raise ValueError(f"{folder}: run status is {config.get('status')}")
    with (folder / "episodes.csv").open(encoding="utf-8-sig", newline="") as stream:
        rows = [row for row in csv.DictReader(stream) if row["mode"].lower() == "evaluate"]
    return config, rows


def describe(values):
    values = [v for v in values if v is not None]
    return {"n": len(values), "mean": statistics.mean(values) if values else None,
            "sd": statistics.stdev(values) if len(values) > 1 else None}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("runs", type=Path, nargs="+")
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--no-plot", action="store_true")
    args = parser.parse_args()

    table = []
    seeds_by_run = {}
    by_seed = {}
    for folder in args.runs:
        config, rows = load(folder)
        by_seed[folder.name] = {(row["scenario"], int(row["seed"])): row for row in rows}
        groups = defaultdict(list)
        for row in rows:
            groups[row["scenario"]].append(row)
        seeds_by_run[folder.name] = sorted({int(row["seed"]) for row in rows})
        for scenario, items in sorted(groups.items()):
            for metric in METRICS:
                table.append({"run": folder.name, "training_episodes": config.get("training_episodes_completed"),
                              "predators": config["simulation"]["PredatorCount"],
                              "prey": config["simulation"]["PreyCount"], "scenario": scenario, "metric": metric,
                              **describe(value(row.get(metric)) for row in items)})

    if len({tuple(s) for s in seeds_by_run.values()}) > 1:
        print("Warning: runs use different evaluation seeds:", seeds_by_run)

    args.output.mkdir(parents=True, exist_ok=False)
    with (args.output / "runs_summary.csv").open("w", encoding="utf-8", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=list(table[0]))
        writer.writeheader()
        for row in table:
            writer.writerow({k: "NA" if v is None else v for k, v in row.items()})
    print(f"Wrote {args.output / 'runs_summary.csv'}")

    # Paired by seed against the first run, scenario by scenario (e.g. trained C - untrained C).
    baseline = args.runs[0].name
    pairs = []
    for folder in args.runs[1:]:
        for scenario in sorted({s for s, _ in by_seed[folder.name]}):
            for metric in METRICS:
                diffs = []
                for (s, seed), row in sorted(by_seed[folder.name].items()):
                    base = by_seed[baseline].get((s, seed))
                    if s != scenario or base is None:
                        continue
                    a, b = value(row.get(metric)), value(base.get(metric))
                    if a is not None and b is not None:
                        diffs.append(a - b)
                if not diffs:
                    continue
                low = high = None
                if len(diffs) > 1:
                    rng = random.Random(139)
                    means = sorted(statistics.mean(rng.choices(diffs, k=len(diffs))) for _ in range(2000))
                    low, high = means[49], means[1949]
                pairs.append({"comparison": f"{folder.name} - {baseline}", "scenario": scenario, "metric": metric,
                              **describe(diffs), "bootstrap_95_low": low, "bootstrap_95_high": high})
    if pairs:
        with (args.output / "paired_vs_first.csv").open("w", encoding="utf-8", newline="") as stream:
            writer = csv.DictWriter(stream, fieldnames=list(pairs[0]))
            writer.writeheader()
            for row in pairs:
                writer.writerow({k: "NA" if v is None else v for k, v in row.items()})
        print(f"Wrote {args.output / 'paired_vs_first.csv'}")

    curve = sorted({(r["training_episodes"], r["run"]) for r in table if r["scenario"] == "C"})
    if args.no_plot or len(curve) < 2:
        return
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt

    def stat(run, scenario, metric):
        return next((r for r in table if r["run"] == run and r["scenario"] == scenario and r["metric"] == metric), None)

    panels = (("survival_final", "Supervivencia final"), ("captures", "Capturas por episodio"),
              ("energy_spent_total", "Energía consumida"), ("mean_polarization", "Polarización media"))
    fig, axes = plt.subplots(2, 2, figsize=(10, 7), constrained_layout=True)
    x = [episodes for episodes, _ in curve]
    for ax, (metric, label) in zip(axes.flat, panels):
        points = [stat(run, "C", metric) for _, run in curve]
        ax.errorbar(x, [p["mean"] for p in points], yerr=[p["sd"] or 0 for p in points], fmt="o-",
                    color="#dc2626", capsize=4, label="C (evaluación congelada)")
        for scenario, color in (("A", "#64748b"), ("B", "#2563eb")):
            reference = stat(curve[-1][1], scenario, metric)
            if reference:
                ax.axhline(reference["mean"], color=color, linestyle="--", linewidth=1, label=f"{scenario} (sin aprendizaje)")
        ax.set(title=label, xlabel="Episodios de entrenamiento de C")
        ax.set_xscale("symlog", linthresh=100)
        ax.set_xlim(-30, max(x) * 1.6)
    axes.flat[0].legend(fontsize=8)
    fig.suptitle("Evaluación en semillas reservadas según entrenamiento (media ± DE)")
    fig.savefig(args.output / "curva_evaluacion.png", dpi=180)
    plt.close(fig)
    print(f"Wrote {args.output / 'curva_evaluacion.png'}")


if __name__ == "__main__":
    main()
