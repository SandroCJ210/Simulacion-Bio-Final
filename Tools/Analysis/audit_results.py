"""Audit real experiment exports, including controls and saved policy identity."""

import argparse
import csv
import hashlib
import math
import struct
from collections import Counter, defaultdict
from pathlib import Path

from analyze import EPISODE_METRICS, key, validate
from inspect_policy import load


def fingerprint(states, actions, tables):
    digest = hashlib.sha256(struct.pack("<3i", states, actions, len(tables)))
    for fish_id, updates, values in tables:
        digest.update(struct.pack("<iq", fish_id, updates))
        digest.update(struct.pack(f"<{len(values)}f", *values))
    return digest.hexdigest()


def isolated_attack_examples(series, attack_times):
    # Exploratory criterion: complete +/- window, no second attack, largest
    # component loses >=3 fish within the first three seconds and recovers by +10 s.
    samples = defaultdict(dict)
    for row in series:
        if row["scenario"] == "B" and row["mode"] == "evaluate":
            samples[key(row)][round(row["sim_time_s"])] = row["max_cluster_size"]
    eligible, examples = 0, []
    for k, times in attack_times.items():
        if k not in samples:
            continue
        observed = samples[k]
        for i, time in enumerate(times):
            anchor = int(time)
            if any(observed.get(t) is None for t in range(anchor - 1, anchor + 11)):
                continue
            if any(j != i and anchor - 1 <= other <= anchor + 10 for j, other in enumerate(times)):
                continue
            eligible += 1
            baseline = observed[anchor - 1]
            minimum_time = min(range(anchor, anchor + 4), key=observed.get)
            minimum = observed[minimum_time]
            recovered = next((t for t in range(minimum_time + 1, anchor + 11)
                              if observed[t] >= baseline), None)
            if baseline - minimum >= 3 and recovered is not None:
                examples.append((k[3], time, (anchor - 1, baseline), (minimum_time, minimum),
                                 (recovered, observed[recovered])))
    return eligible, examples


def audit(folder):
    training, groups, series, config, frozen = validate(folder, allow_controls=True)
    if config.get("status") != "completed" or config.get("code_dirty") not in (False, "false"):
        raise ValueError(f"{folder}: incomplete run or uncommitted simulation code")
    if len(training) != config["training_episodes_completed"] or len(training) != config["training_episodes_planned"]:
        raise ValueError(f"{folder}: training count differs from configuration")
    seed_start = config["training_seed_start"]
    if sorted(row["seed"] for row in training) != list(range(seed_start, seed_start + len(training))):
        raise ValueError(f"{folder}: training seeds differ from configuration")
    seeds = config["evaluation_seeds"]
    if any(sorted(group) != seeds for group in groups.values()):
        raise ValueError(f"{folder}: evaluation seeds differ from configuration")

    evaluation = [row for group in groups.values() for row in group.values()]
    episodes = {key(row): row for row in training + evaluation}
    sample_counts = Counter(key(row) for row in series)
    for row in series:
        if row["predator_count"] != config["simulation"]["PredatorCount"] or row["initial_prey"] != config["simulation"]["PreyCount"]:
            raise ValueError(f"{folder}: sample population differs from configuration")
    for k, row in episodes.items():
        t = row["duration_sim_s"]
        samples_expected = math.ceil(t / config["sample_interval_s"] - 1e-6) + 1
        if sample_counts[k] != samples_expected:
            raise ValueError(f"{folder}: missed samples in {k}")
        if not math.isclose(t, row["ticks"] * config["simulation"]["TimeStep"], abs_tol=1e-4):
            raise ValueError(f"{folder}: invalid tick/time in {k}")

    events = defaultdict(Counter)
    captured = defaultdict(set)
    attack_times = defaultdict(list)
    with (folder / "events.csv").open(encoding="utf-8-sig", newline="") as stream:
        for event in csv.DictReader(stream):
            event["mode"] = event["mode"].lower()
            for field in ("seed", "episode"):
                event[field] = int(event[field])
            k = key(event)
            if k not in episodes or not 0 <= int(event["tick"]) <= episodes[k]["ticks"]:
                raise ValueError(f"{folder}: event outside episode {k}")
            if event["event_type"] == "capture":
                fish_id = int(event["agent_id"])
                if fish_id in captured[k] or not 0 <= fish_id < episodes[k]["initial_prey"]:
                    raise ValueError(f"{folder}: invalid or duplicate capture in {k}")
                captured[k].add(fish_id)
            elif event["event_type"] == "attack_started":
                attack_times[k].append(float(event["sim_time_s"]))
            events[k][event["event_type"]] += 1
    for k, row in episodes.items():
        if events[k]["capture"] != row["captures"] or events[k]["attack_started"] != int(row["attacks"]):
            raise ValueError(f"{folder}: recorded events disagree with episode totals in {k}")

    if "C" in groups:
        if not frozen:
            raise ValueError(f"{folder}: adaptive evaluation lacks frozen-policy evidence")
        recorded = next(iter(groups["C"].values()))["q_digest_before"]
        if training:
            schema, states, actions, episode, seed, tables = load(folder / "checkpoint_q.bin")
            if (schema, states, actions, episode, seed) != (1, 78, 9, len(training) - 1, seed_start + len(training) - 1):
                raise ValueError(f"{folder}: checkpoint header differs from training")
            if [fish_id for fish_id, _, _ in tables] != list(range(config["simulation"]["PreyCount"])):
                raise ValueError(f"{folder}: checkpoint fish IDs are invalid")
            if any(updates <= 0 or any(not math.isfinite(v) for v in values) for _, updates, values in tables):
                raise ValueError(f"{folder}: invalid checkpoint values or update count")
            last = max(training, key=lambda row: row["episode"])
            if last.get("q_digest_after", "NA") not in ("", "NA", recorded):
                raise ValueError(f"{folder}: last training policy differs from evaluation")
        else:
            states, actions = 78, 9
            tables = [(i, 0, (0.0,) * (states * actions)) for i in range(config["simulation"]["PreyCount"])]
        if fingerprint(states, actions, tables) != recorded:
            raise ValueError(f"{folder}: checkpoint bytes differ from evaluated Q policy")

    print(f"{folder.name}: {len(training)} Train + {len(evaluation)} Evaluate; "
          f"{len(series)} samples; {sum(c['capture'] for c in events.values())} captures; Q={'verified' if frozen else 'NA'}")
    if folder.name in ("principal_1m_t500", "presion_3m_t500"):
        eligible, examples = isolated_attack_examples(series, attack_times)
        print(f"  B exploratory fragmentation/recovery: {len(examples)}/{eligible} isolated attack windows")
        for example in examples:
            print(f"  seed, attack time, (time, largest group) x3: {example}")
    return config, groups


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path)
    args = parser.parse_args()
    runs = {folder.name: audit(folder) for folder in sorted(args.root.iterdir())
            if (folder / "config.json").is_file() and (folder / "episodes.csv").is_file()}
    curve = ("curva_t0", "curva_t100", "principal_1m_t500", "curva_t1500")
    baseline_config, baseline = runs[curve[0]]
    for name in curve[1:]:
        config, groups = runs[name]
        if config["simulation"] != baseline_config["simulation"] or config["code_commit"] != baseline_config["code_commit"]:
            raise ValueError(f"{name}: incompatible learning curve configuration")
        for scenario in ("A", "B"):
            for seed, row in groups[scenario].items():
                reference = baseline[scenario][seed]
                if any(row[metric] != reference[metric] for metric in EPISODE_METRICS + ("attacks", "contacts")):
                    raise ValueError(f"{name}: fixed baseline changed for {scenario}, seed {seed}")
    print(f"All {len(runs)} runs audited; fixed A/B baselines match across the learning curve.")


if __name__ == "__main__":
    main()
