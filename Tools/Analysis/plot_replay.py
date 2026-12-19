"""Visualize verified headless agent positions for the phase 4 replay."""

import argparse
import csv
import math
from collections import defaultdict
from pathlib import Path


def largest_school(rows, radius=3.5):
    prey = {int(row["agent_id"]): tuple(float(row[axis]) for axis in "xyz")
            for row in rows if row["type"] == "sardine"}
    remaining = set(prey)
    groups = []
    while remaining:
        root = min(remaining)
        remaining.remove(root)
        component = {root}
        pending = [root]
        while pending:
            current = pending.pop()
            connected = {other for other in remaining if math.dist(prey[current], prey[other]) <= radius}
            remaining -= connected
            component |= connected
            pending.extend(connected)
        groups.append(component)
    return max(groups, key=len)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("positions", type=Path)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()

    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt
    from matplotlib.lines import Line2D

    frames = defaultdict(list)
    with args.positions.open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.DictReader(stream):
            frames[int(row["tick"])].append(row)
    fig, axes = plt.subplots(2, len(frames), figsize=(12, 7), constrained_layout=True)
    for column, (tick, rows) in enumerate(sorted(frames.items())):
        biggest = largest_school(rows)
        expected = int(rows[0]["largest_group"])
        if len(biggest) != expected:
            raise ValueError(f"Position-derived group size differs at tick {tick}: {len(biggest)} != {expected}")
        for row_index, (horizontal, vertical) in enumerate((("x", "z"), ("x", "y"))):
            ax = axes[row_index, column]
            for label, color, size in (("other", "#94a3b8", 20), ("largest", "#087f8c", 22), ("marlin", "#c2410c", 75)):
                selected = [r for r in rows if ("marlin" if r["type"] == "marlin" else
                            "largest" if int(r["agent_id"]) in biggest else "other") == label]
                if not selected:
                    continue
                coords = lambda axis: [float(r[axis]) for r in selected]
                x, y = coords(horizontal), coords(vertical)
                ax.scatter(x, y, color=color, s=size, edgecolors="white", linewidths=0.4,
                           zorder=3, marker="D" if label == "marlin" else "o")
                length = 2.8 if label == "marlin" else 1.6
                ax.quiver(x, y, [length * v for v in coords("forward_" + horizontal)],
                          [length * v for v in coords("forward_" + vertical)],
                          color=color, angles="xy", scale_units="xy", scale=1, width=0.004, alpha=0.9)
            ax.set(xlim=(-25, 25), ylim=(-25, 25) if vertical == "z" else (-12, 12),
                   xlabel="X (u)", ylabel=vertical.upper() + " (u)", aspect="equal")
            ax.grid(alpha=0.15)
            if row_index == 0:
                ax.set_title(f'{float(rows[0]["sim_time_s"]):g} s · grupo mayor: {expected}')
    fig.suptitle("Dispersión y reagrupación · Escenario B, semilla 12, ataque a 42.78 s", fontsize=15)
    fig.legend(handles=[
        Line2D([], [], marker="o", color="#087f8c", linestyle="None", label="Sardinas del grupo mayor"),
        Line2D([], [], marker="o", color="#94a3b8", linestyle="None", label="Otras sardinas"),
        Line2D([], [], marker="D", color="#c2410c", linestyle="None", label="Marlín"),
    ], loc="outside lower center", ncol=3, frameon=False)
    fig.savefig(args.output, dpi=180)
    plt.close(fig)
    print(f"Wrote {args.output}; all three 3D group sizes verified")


if __name__ == "__main__":
    main()
