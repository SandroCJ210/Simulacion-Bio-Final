"""Check and compare matched learning-variant experiments, including checkpoint identity."""
import argparse
import csv
import statistics
from pathlib import Path

from analyze import bootstrap_mean, validate
from audit_results import fingerprint
from inspect_policy import load


def read_run(folder):
    training, groups, _, config, frozen = validate(folder, allow_controls=True)
    if config["status"] != "completed" or ("C" in groups and not frozen):
        raise ValueError(f"Incomplete or unfrozen run: {folder}")
    if "C" in groups:
        checkpoint = folder / "checkpoint_q.bin"
        if checkpoint.is_file():
            _, states, actions, last_episode, last_seed, tables = load(checkpoint)
            if any(last_seed - last_episode <= seed <= last_seed for seed in groups["C"]):
                raise ValueError(f"Evaluation overlaps checkpoint training seeds: {folder}")
        else:
            if config["training_episodes_completed"] or config["evaluation_checkpoint"]:
                raise ValueError(f"Missing checkpoint: {folder}")
            learning = config["simulation"]["Learning"]
            states = 150 if learning.get("ClosingState") else 78
            actions = 18 if learning.get("VariableBurst") else 9
            tables = [(i, 0, (0.0,) * (states * actions)) for i in range(config["simulation"]["PreyCount"])]
        digest = fingerprint(states, actions, tables)
        if any(row["q_digest_before"] != digest for row in groups["C"].values()):
            raise ValueError(f"Checkpoint mismatch: {folder}")
    if len(training) != config["training_episodes_completed"]:
        raise ValueError(f"Training count mismatch: {folder}")
    physics = dict(config["simulation"])
    physics.pop("Learning")
    physics.pop("Scenario")
    physics.pop("FixedEvasionBurstFraction", None)
    return groups, physics


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path)
    parser.add_argument("--prefix", default="screen_")
    parser.add_argument("--reference", default="screen_original")
    parser.add_argument("--historical", default="original500_screen")
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    reference, physics = read_run(args.root / args.reference)
    policies = {"A": reference["A"], "B": reference["B"]}
    if args.historical != "none":
        historical, historical_physics = read_run(args.root / args.historical)
        if historical_physics != physics:
            raise ValueError("Historical reference uses different physics")
        policies["original500"] = historical["C"]
    for folder in sorted(args.root.glob(args.prefix + "*")):
        if not (folder / "config.json").is_file():
            continue
        groups, candidate_physics = read_run(folder)
        if candidate_physics != physics:
            raise ValueError(f"Physical settings differ: {folder}")
        label = folder.name.removeprefix(args.prefix)
        policies[label] = groups["B"] if label == "fixedmoderate" else groups["C"]
    if args.prefix == "confirm_":
        for folder_name, label, scenario in (("control_fixedmoderate", "fixedmoderate", "B"),
                                             ("control_untrainedburst", "untrainedburst", "C")):
            groups, candidate_physics = read_run(args.root / folder_name)
            if candidate_physics != physics:
                raise ValueError(f"Physical settings differ: {folder_name}")
            policies[label] = groups[scenario]
    seeds = set(reference["B"])
    if any(set(policy) != seeds for policy in policies.values()):
        raise ValueError("Unpaired evaluation seeds")
    metrics = ("survival_final", "energy_spent_total", "captures")
    rows = []
    for name, policy in policies.items():
        for metric in metrics:
            values = [policy[seed][metric] for seed in sorted(seeds)]
            for baseline in ("B", "original", "original500", "original300", "fixedmoderate", "untrainedburst"):
                if baseline not in policies:
                    continue
                differences = [policy[seed][metric] - policies[baseline][seed][metric] for seed in sorted(seeds)]
                lo, hi = bootstrap_mean(differences)
                rows.append(dict(policy=name, reference=baseline, metric=metric, n=len(values),
                                 mean=statistics.mean(values), sd=statistics.stdev(values),
                                 difference=statistics.mean(differences), low=lo, high=hi))
    with args.output.open("x", encoding="utf-8", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=list(rows[0]))
        writer.writeheader()
        writer.writerows(rows)
    print(f"Verified {len(policies)} policies on {len(seeds)} paired seeds")
    for name in policies:
        survival = next(row for row in rows if row["policy"] == name and row["reference"] == "B" and row["metric"] == "survival_final")
        energy = next(row for row in rows if row["policy"] == name and row["reference"] == "B" and row["metric"] == "energy_spent_total")
        print(f"{name:12s} survival {survival['mean']:.4f} delta {survival['difference']:+.4f} "
              f"[{survival['low']:+.4f},{survival['high']:+.4f}] energy {energy['mean']:.2f} delta {energy['difference']:+.2f}")


if __name__ == "__main__":
    main()
