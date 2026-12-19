"""Synthetic fixtures test validation and arithmetic only; never experiment evidence."""

import csv
import json
import tempfile
import unittest
from pathlib import Path

from analyze import EPISODE_FIELDS, SERIES_FIELDS, summarize, validate


class AnalysisTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.folder = Path(self.directory.name)
        self.episodes = []
        self.series = []
        self.add_episode("C", "train", 1, 0, 3)
        for seed in (100, 101):
            for scenario, alive in (("A", 1), ("B", 2), ("C", 3)):
                self.add_episode(scenario, "evaluate", seed, seed - 100, alive)
        (self.folder / "config.json").write_text(json.dumps({"fixture": True}), encoding="utf-8")

    def tearDown(self):
        self.directory.cleanup()

    def add_episode(self, scenario, mode, seed, episode, alive):
        identity = {"run_id": "fixture", "scenario": scenario, "mode": mode, "seed": seed, "episode": episode}
        reward = 0.5 if scenario == "C" else "NA"
        self.episodes.append({
            **identity, "duration_sim_s": 1, "ticks": 50, "initial_prey": 4, "alive_prey_final": alive,
            "captures": 4 - alive, "survival_final": alive / 4, "mean_polarization": 0.5,
            "mean_cluster_size": 2, "mean_nearest_neighbor_dist": 1, "energy_spent_total": 0.2,
            "episode_reward": reward, "wall_time_s": 1, "termination_reason": "TimeLimit",
            "q_digest_before": "fixture-digest" if mode == "evaluate" and scenario == "C" else "",
            "q_digest_after": "fixture-digest" if mode == "evaluate" and scenario == "C" else "",
        })
        for tick, count in ((0, 4), (50, alive)):
            self.series.append({
                **identity, "tick": tick, "sim_time_s": tick / 50, "initial_prey": 4,
                "alive_prey": count, "captured_prey": 4 - count, "predator_count": 1,
                "survival_fraction": count / 4, "polarization": 0.5, "cluster_count": 1 if count >= 2 else 0,
                "isolated_prey": int(count == 1), "mean_cluster_size": count if count >= 2 else "NA",
                "max_cluster_size": count if count >= 2 else "NA",
                "mean_nearest_neighbor_dist": 1 if count >= 2 else "NA", "mean_energy": 0.8,
                "energy_spent_cumulative": 0.2 if tick else 0,
                "reward_cumulative": reward if tick else 0 if scenario == "C" else "NA",
            })

    def export(self):
        for filename, rows, fields in (
            ("episodes.csv", self.episodes, (*EPISODE_FIELDS, "q_digest_before", "q_digest_after")),
            ("timeseries.csv", self.series, SERIES_FIELDS),
        ):
            with (self.folder / filename).open("w", encoding="utf-8", newline="") as stream:
                writer = csv.DictWriter(stream, fieldnames=fields)
                writer.writeheader()
                writer.writerows(rows)

    def test_paired_summary(self):
        self.export()
        training, groups, series, _, frozen = validate(self.folder)
        self.assertEqual(len(training), 1)
        self.assertTrue(frozen)
        summaries, pairs, temporal, seed_differences = summarize(groups, series)
        effect = next(row for row in pairs if row["comparison"] == "C-B" and row["metric"] == "survival_final")
        self.assertEqual((effect["n"], effect["mean"], effect["sd"]), (2, 0.25, 0))
        self.assertEqual(effect["bootstrap_95_low"], 0.25)
        self.assertTrue(any(row["metric"] == "mean_nearest_neighbor_dist" and row["n"] == 0 for row in temporal))
        self.assertEqual(len(seed_differences), 3 * 2 * 6)

    def test_mismatched_capture_count_rejected(self):
        self.series[-1]["captured_prey"] += 1
        self.export()
        with self.assertRaisesRegex(ValueError, "population mismatch"):
            validate(self.folder)

    def test_duplicate_sample_rejected(self):
        self.series.append(self.series[-1].copy())
        self.export()
        with self.assertRaisesRegex(ValueError, "Nonmonotonic/duplicate"):
            validate(self.folder)

    def test_leaked_training_seed_rejected(self):
        self.episodes[0]["seed"] = 100
        for row in self.series[:2]:
            row["seed"] = 100
        self.export()
        with self.assertRaisesRegex(ValueError, "overlap training seeds"):
            validate(self.folder)

    def test_changed_q_rejected(self):
        self.episodes[-1]["q_digest_after"] = "changed"
        self.export()
        with self.assertRaisesRegex(ValueError, "changed Q"):
            validate(self.folder)

    def test_nan_rejected(self):
        self.series[-1]["mean_energy"] = "NaN"
        self.export()
        with self.assertRaisesRegex(ValueError, "Non-finite"):
            validate(self.folder)

    def test_control_without_training(self):
        self.episodes = [row for row in self.episodes if row["scenario"] in ("A", "B")]
        self.series = [row for row in self.series if row["scenario"] in ("A", "B")]
        (self.folder / "config.json").write_text(json.dumps({"evaluation_scenarios": ["A", "B"]}), encoding="utf-8")
        self.export()
        training, groups, _, _, frozen = validate(self.folder, allow_controls=True)
        self.assertEqual(training, [])
        self.assertEqual(set(groups), {"A", "B"})
        self.assertFalse(frozen)


if __name__ == "__main__":
    unittest.main()
