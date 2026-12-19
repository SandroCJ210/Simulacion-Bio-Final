"""Validate and compare phase 4 CSV exports from the simulation."""

import argparse
import csv
import json
import math
import random
import statistics
from collections import defaultdict
from pathlib import Path


SCENARIOS = {"a": "A", "independent": "A", "b": "B", "social": "B", "c": "C", "adaptive": "C"}
IDENTITY = ("run_id", "scenario", "mode", "seed", "episode")
EPISODE_METRICS = (
    "survival_final", "captures", "mean_polarization", "mean_cluster_size",
    "mean_nearest_neighbor_dist", "energy_spent_total", "episode_reward",
)
SERIES_METRICS = (
    "survival_fraction", "polarization", "cluster_count", "isolated_prey",
    "mean_cluster_size", "max_cluster_size", "mean_nearest_neighbor_dist",
    "mean_energy", "energy_spent_cumulative", "reward_cumulative",
)
EPISODE_FIELDS = (*IDENTITY, "duration_sim_s", "ticks", "initial_prey", "alive_prey_final",
                  "wall_time_s", "termination_reason", *EPISODE_METRICS)
SERIES_FIELDS = (*IDENTITY, "tick", "sim_time_s", "initial_prey", "alive_prey", "captured_prey",
                 "predator_count", *SERIES_METRICS)


def read_rows(path, required):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        reader = csv.DictReader(stream)
        missing = set(required) - set(reader.fieldnames or [])
        if missing:
            raise ValueError(f"{path.name}: missing columns {', '.join(sorted(missing))}")
        rows = list(reader)
    if not rows:
        raise ValueError(f"{path.name}: no data rows")
    if any(None in row or any(row[field] is None for field in required) for row in rows):
        raise ValueError(f"{path.name}: malformed CSV row")
    return rows


def number(value, optional=False):
    if value is None or value.strip().lower() in {"", "na"}:
        if optional:
            return None
        raise ValueError("Required numerical value is missing")
    result = float(value)
    if not math.isfinite(result):
        raise ValueError(f"Non-finite value: {value}")
    return result


def integer(value):
    result = number(value)
    if result != int(result):
        raise ValueError(f"Expected integer, got {value}")
    return int(result)


def normalize(row, metrics, counts, times, required_metrics):
    scenario = SCENARIOS.get(row["scenario"].strip().lower())
    mode = row["mode"].strip().lower()
    if scenario is None or mode not in {"train", "evaluate"}:
        raise ValueError(f"Unknown scenario/mode: {row['scenario']}/{row['mode']}")
    row["scenario"] = scenario
    row["mode"] = mode
    for field in ("seed", "episode", *counts):
        row[field] = integer(row[field])
    for field in times:
        row[field] = number(row[field])
        if row[field] < 0:
            raise ValueError(f"{field} must be nonnegative")
    for field in metrics:
        if field not in counts:
            row[field] = number(row[field], optional=field not in required_metrics)
        value = row[field]
        if value is not None and "reward" not in field and value < 0:
            raise ValueError(f"{field} must be nonnegative")
    if any(row[field] < 0 for field in counts) or row["initial_prey"] <= 0:
        raise ValueError("Invalid population or tick count")
    if not row["run_id"].strip() or row["episode"] < 0:
        raise ValueError("Missing run_id or negative episode")
    if scenario != "C":
        for field in ("episode_reward", "reward_cumulative"):
            if field in row and row[field] is not None:
                raise ValueError(f"{scenario} must mark {field} as NA")
    return row


def key(row):
    return tuple(row[field] for field in IDENTITY)


def require_close(a, b, label):
    if not math.isclose(a, b, rel_tol=1e-5, abs_tol=1e-5):
        raise ValueError(f"{label}: {a} != {b}")


def validate(folder, *, allow_controls=False):
    episodes = [normalize(row, EPISODE_METRICS,
                          ("ticks", "initial_prey", "alive_prey_final", "captures"),
                          ("duration_sim_s", "wall_time_s"),
                          {"survival_final", "captures", "energy_spent_total"})
                for row in read_rows(folder / "episodes.csv", EPISODE_FIELDS)]
    series = [normalize(row, SERIES_METRICS,
                        ("tick", "initial_prey", "alive_prey", "captured_prey", "predator_count"),
                        ("sim_time_s",), {"survival_fraction", "energy_spent_cumulative"})
              for row in read_rows(folder / "timeseries.csv", SERIES_FIELDS)]
    with (folder / "config.json").open(encoding="utf-8-sig") as stream:
        config = json.load(stream)
    if not isinstance(config, dict) or not config:
        raise ValueError("config.json must contain experiment metadata")

    by_episode = {}
    samples = defaultdict(list)
    for row in episodes:
        k = key(row)
        if k in by_episode:
            raise ValueError(f"Duplicate episode {k}")
        by_episode[k] = row
        if row["alive_prey_final"] + row["captures"] != row["initial_prey"]:
            raise ValueError(f"Episode population mismatch {k}")
        require_close(row["survival_final"], row["alive_prey_final"] / row["initial_prey"], k)
        if row["scenario"] == "C" and row["episode_reward"] is None:
            raise ValueError(f"Missing adaptive reward {k}")
        if row["captures"] < 0 or not row["termination_reason"]:
            raise ValueError(f"Invalid completion {k}")
        polarization = row["mean_polarization"]
        if polarization is not None and not 0 <= polarization <= 1.00001:
            raise ValueError(f"Invalid mean polarization {k}")
    for row in series:
        k = key(row)
        if k not in by_episode:
            raise ValueError(f"Sample without episode {k}")
        samples[k].append(row)
        if row["alive_prey"] + row["captured_prey"] != row["initial_prey"]:
            raise ValueError(f"Sample population mismatch {k}")
        require_close(row["survival_fraction"], row["alive_prey"] / row["initial_prey"], k)
        for field in ("polarization", "mean_energy"):
            value = row[field]
            if value is not None and not 0 <= value <= 1.00001:
                raise ValueError(f"{field} outside [0,1] in {k}")
        if row["alive_prey"] < 2 and row["mean_nearest_neighbor_dist"] is not None:
            raise ValueError(f"Nearest-neighbor distance is undefined for fewer than two fish in {k}")
        if row["alive_prey"] == 0 and any(row[field] is not None for field in ("polarization", "mean_energy")):
            raise ValueError(f"Polarization and mean energy are undefined with no fish in {k}")
        if row["scenario"] == "C" and row["reward_cumulative"] is None:
            raise ValueError(f"Missing adaptive reward sample {k}")
        for field in ("cluster_count", "isolated_prey", "max_cluster_size"):
            value = row[field]
            if value is not None and (value != int(value) or value > row["alive_prey"]):
                raise ValueError(f"{field} is not a valid count in {k}")
    if set(samples) != set(by_episode):
        raise ValueError("Episodes and timeseries do not contain the same episode IDs")

    for k, rows in samples.items():
        final = by_episode[k]
        previous = None
        for row in rows:
            if row["initial_prey"] != final["initial_prey"] or row["tick"] > final["ticks"]:
                raise ValueError(f"Sample outside episode {k}")
            if previous and (row["tick"] <= previous["tick"] or row["sim_time_s"] <= previous["sim_time_s"] or
                             row["captured_prey"] < previous["captured_prey"] or
                             row["energy_spent_cumulative"] + 1e-5 < previous["energy_spent_cumulative"]):
                raise ValueError(f"Nonmonotonic/duplicate sample in {k}")
            previous = row
        first, last = rows[0], rows[-1]
        if first["tick"] != 0 or first["alive_prey"] != first["initial_prey"]:
            raise ValueError(f"Missing initial sample {k}")
        require_close(first["sim_time_s"], 0, k)
        if last["tick"] != final["ticks"] or last["alive_prey"] != final["alive_prey_final"]:
            raise ValueError(f"Missing or inconsistent final sample {k}")
        require_close(last["sim_time_s"], final["duration_sim_s"], k)
        require_close(last["energy_spent_cumulative"], final["energy_spent_total"], k)
        if final["scenario"] == "C":
            require_close(last["reward_cumulative"], final["episode_reward"], k)

    training = [row for row in episodes if row["mode"] == "train" and row["scenario"] == "C"]
    evaluation = [row for row in episodes if row["mode"] == "evaluate"]
    if not training and not allow_controls:
        raise ValueError("Missing scenario C training episodes")
    scenarios = config.get("evaluation_scenarios", ["A", "B", "C"]) if allow_controls else ["A", "B", "C"]
    if not scenarios or any(scenario not in ("A", "B", "C") for scenario in scenarios):
        raise ValueError("Invalid configured evaluation scenarios")
    groups = {scenario: {} for scenario in scenarios}
    for row in evaluation:
        if row["scenario"] not in groups:
            raise ValueError(f"Unexpected evaluation scenario {row['scenario']}")
        group = groups[row["scenario"]]
        if row["seed"] in group:
            raise ValueError(f"Duplicate evaluation seed for scenario {row['scenario']}")
        group[row["seed"]] = row
    seeds = set(next(iter(groups.values())))
    if not seeds or any(set(group) != seeds for group in groups.values()):
        raise ValueError("Evaluation must use the same nonempty seed set in all configured scenarios")
    if seeds & {row["seed"] for row in training}:
        raise ValueError("Evaluation seeds overlap training seeds")
    population = {row["initial_prey"] for row in episodes}
    predators = {row["predator_count"] for row in series}
    if len(population) != 1 or len(predators) != 1:
        raise ValueError("Population/predator count differs across the experiment")
    adaptive_eval = list(groups.get("C", {}).values())
    freeze_columns = ("q_digest_before", "q_digest_after")
    freeze_present = any(field in row for field in freeze_columns for row in adaptive_eval)
    if freeze_present:
        fingerprints = set()
        for row in adaptive_eval:
            before, after = (row.get(field, "").strip() for field in freeze_columns)
            if not before or before.lower() == "na" or before != after:
                raise ValueError("Scenario C evaluation changed Q or lacks a Q digest")
            fingerprints.add(before)
        if len(fingerprints) != 1:
            raise ValueError("Evaluation seeds used different Q tables")
    return training, groups, series, config, freeze_present


def describe(values):
    values = [value for value in values if value is not None]
    return {"n": len(values), "mean": statistics.mean(values) if values else None,
            "sd": statistics.stdev(values) if len(values) > 1 else None}


def bootstrap_mean(values):
    if len(values) < 2:
        return None, None
    rng = random.Random(139)
    means = sorted(statistics.mean(rng.choices(values, k=len(values))) for _ in range(2000))
    return means[49], means[1949]


def write_csv(path, rows, columns):
    with path.open("w", encoding="utf-8", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=columns)
        writer.writeheader()
        for row in rows:
            writer.writerow({field: "NA" if row.get(field) is None else row[field] for field in columns})


def summarize(groups, series):
    summaries = [{"scenario": scenario, "metric": metric,
                  **describe(row[metric] for row in episodes.values())}
                 for scenario, episodes in groups.items() for metric in EPISODE_METRICS
                 if metric != "episode_reward"]
    pairs = []
    seed_differences = []
    for treatment, baseline in (("B", "A"), ("C", "B"), ("C", "A")):
        for metric in EPISODE_METRICS[:-1]:
            values = []
            for seed, row in sorted(groups[treatment].items()):
                a, b = row[metric], groups[baseline][seed][metric]
                if a is not None and b is not None:
                    values.append(a - b)
                seed_differences.append({"comparison": f"{treatment}-{baseline}", "seed": seed,
                                         "metric": metric, "difference": a - b if a is not None and b is not None else None})
            low, high = bootstrap_mean(values)
            pairs.append({"comparison": f"{treatment}-{baseline}", "metric": metric,
                          **describe(values), "bootstrap_95_low": low, "bootstrap_95_high": high})
    bins = defaultdict(list)
    for row in series:
        if row["mode"] == "evaluate":
            bins[(row["scenario"], row["tick"], row["sim_time_s"])].append(row)
    temporal = [{"scenario": scenario, "tick": tick, "sim_time_s": time, "metric": metric,
                 **describe(row[metric] for row in rows)}
                for (scenario, tick, time), rows in sorted(bins.items())
                for metric in SERIES_METRICS if metric != "reward_cumulative"]
    return summaries, pairs, temporal, seed_differences


def plot(output, training, groups, temporal):
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt

    colors = {"A": "#64748b", "B": "#0d9488", "C": "#b45309"}
    labels = {
        "survival_fraction": "Supervivencia (fracción)", "polarization": "Polarización",
        "cluster_count": "Número de cardúmenes", "mean_cluster_size": "Tamaño medio de cardumen",
        "mean_nearest_neighbor_dist": "Distancia media al vecino", "mean_energy": "Energía media",
        "energy_spent_cumulative": "Energía consumida acumulada", "isolated_prey": "Peces aislados",
        "max_cluster_size": "Tamaño máximo de cardumen",
    }
    fig, axes = plt.subplots(3, 3, figsize=(13, 10), constrained_layout=True)
    for ax, (metric, label) in zip(axes.flat, labels.items()):
        for scenario in colors:
            data = [row for row in temporal if row["scenario"] == scenario and row["metric"] == metric and row["n"]]
            if not data:
                continue
            x = [row["sim_time_s"] for row in data]
            y = [row["mean"] for row in data]
            sd = [row["sd"] or 0 for row in data]
            ax.plot(x, y, color=colors[scenario], label=scenario)
            ax.fill_between(x, [a - b for a, b in zip(y, sd)], [a + b for a, b in zip(y, sd)],
                            color=colors[scenario], alpha=0.13)
        ax.set(title=label, xlabel="Tiempo simulado (s)")
    axes.flat[0].legend()
    fig.savefig(output / "series_evaluacion.png", dpi=180)
    plt.close(fig)

    fig, axes = plt.subplots(1, 3, figsize=(11, 4), constrained_layout=True)
    for ax, (metric, label) in zip(axes, (("survival_final", "Supervivencia final"),
                                        ("captures", "Capturas"), ("energy_spent_total", "Energía consumida"))):
        for seed in sorted(groups["A"]):
            ax.plot(range(3), [groups[s][seed][metric] for s in colors], color="#94a3b8", alpha=0.45, linewidth=0.8)
        for i, scenario in enumerate(colors):
            values = [row[metric] for row in groups[scenario].values()]
            ax.scatter([i] * len(values), values, color=colors[scenario], s=15, alpha=0.65)
            ax.errorbar(i, statistics.mean(values), yerr=statistics.stdev(values) if len(values) > 1 else 0,
                        fmt="D", color="#172554", capsize=4)
        ax.set(xticks=range(3), xticklabels=list(colors), title=label)
    fig.savefig(output / "comparacion_emparejada.png", dpi=180)
    plt.close(fig)

    fig, axes = plt.subplots(2, 1, figsize=(9, 6), constrained_layout=True)
    runs = defaultdict(list)
    for row in training:
        runs[row["run_id"]].append(row)
    for run_id, rows in runs.items():
        rows.sort(key=lambda row: row["episode"])
        x = [row["episode"] for row in rows]
        axes[0].plot(x, [row["episode_reward"] / row["initial_prey"] for row in rows], label=run_id)
        axes[1].plot(x, [row["survival_final"] for row in rows], label=run_id)
    axes[0].set(ylabel="Recompensa por sardina inicial", title="Entrenamiento C")
    axes[1].set(xlabel="Episodio", ylabel="Supervivencia final")
    if len(runs) > 1:
        axes[0].legend()
    fig.savefig(output / "entrenamiento.png", dpi=180)
    plt.close(fig)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("experiment", type=Path)
    parser.add_argument("--output", type=Path)
    parser.add_argument("--validate-only", action="store_true")
    parser.add_argument("--stats-only", action="store_true")
    args = parser.parse_args()
    try:
        training, groups, series, config, freeze_verified = validate(args.experiment)
        print(f"Validated: {len(training)} training episodes, {len(groups['A'])} paired evaluation seeds")
        if not freeze_verified:
            print("Q freeze not verifiable from CSV: q_digest_before and q_digest_after are absent.")
        if args.validate_only:
            return
        output = args.output or args.experiment / "analysis"
        if not args.stats_only:
            import matplotlib  # Check dependency before creating output.
        output.mkdir(parents=True, exist_ok=False)
        summaries, pairs, temporal, seed_differences = summarize(groups, series)
        write_csv(output / "summary.csv", summaries, ("scenario", "metric", "n", "mean", "sd"))
        write_csv(output / "paired_differences.csv", pairs,
                  ("comparison", "metric", "n", "mean", "sd", "bootstrap_95_low", "bootstrap_95_high"))
        write_csv(output / "paired_by_seed.csv", seed_differences, ("comparison", "seed", "metric", "difference"))
        write_csv(output / "temporal_summary.csv", temporal,
                  ("scenario", "tick", "sim_time_s", "metric", "n", "mean", "sd"))
        (output / "analysis_metadata.json").write_text(json.dumps({
            "training_episodes": len(training), "evaluation_seeds": sorted(groups["A"]),
            "q_freeze_verified": freeze_verified, "source_config": config,
            "bootstrap_replicates": 2000, "temporal_missing": "excluded; n reports available seeds",
        }, indent=2), encoding="utf-8")
        if not args.stats_only:
            plot(output, training, groups, temporal)
        print(f"Results written to {output}")
    except (OSError, ValueError, ImportError, KeyError) as error:
        parser.exit(1, f"Analysis failed: {error}\n")


if __name__ == "__main__":
    main()
