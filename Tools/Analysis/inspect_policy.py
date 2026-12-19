"""Describe a QLearningCheckpoint (checkpoint_q.bin): coverage and greedy actions.

Binary layout (QLearningCheckpoint, schema 1): .NET strings are 7-bit length
prefixed UTF-8; then int32 schema, states, actions, fish count, signature
string, int32 episode, int32 seed and, per fish, int32 id, int64 updates and
states*actions float32 values.

State index = (threat * 3 + density) * 2 + energy, threat 0 = none,
1..6 = medium distance by sector, 7..12 = near by sector. Action = cohesion * 3
+ maneuver (cohesion low/medium/high, maneuver direct/lateral/vertical); with
no threat only 0, 3 and 6 are valid. A state-action value that is still exactly
0 is treated as never updated (an approximation: an update could land on 0).
"""

import argparse
import struct
import sys
from collections import Counter
from pathlib import Path

SECTORS = ("delante", "detrás", "derecha", "izquierda", "arriba", "abajo")
COHESION = ("baja", "media", "alta")
MANEUVER = ("directa", "lateral", "vertical")


def read_string(data, offset):
    length, shift = 0, 0
    while True:
        byte = data[offset]
        offset += 1
        length |= (byte & 0x7F) << shift
        if byte < 0x80:
            break
        shift += 7
    return data[offset:offset + length].decode("utf-8"), offset + length


def load(path):
    data = Path(path).read_bytes()
    magic, offset = read_string(data, 0)
    if magic != "CardumenQ":
        raise ValueError("Not a Cardumen Q checkpoint")
    schema, states, actions, fish = struct.unpack_from("<4i", data, offset)
    offset += 16
    _, offset = read_string(data, offset)
    episode, seed = struct.unpack_from("<2i", data, offset)
    offset += 8
    tables = []
    for _ in range(fish):
        fish_id, updates = struct.unpack_from("<iq", data, offset)
        offset += 12
        values = struct.unpack_from(f"<{states * actions}f", data, offset)
        offset += 4 * states * actions
        tables.append((fish_id, updates, values))
    if offset != len(data):
        raise ValueError("Trailing data in checkpoint")
    return schema, states, actions, episode, seed, tables


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("checkpoint", type=Path)
    args = parser.parse_args()
    sys.stdout.reconfigure(encoding="utf-8")
    schema, states, actions, episode, seed, tables = load(args.checkpoint)
    print(f"Checkpoint schema {schema}: {len(tables)} fish, {states} states x {actions} actions, "
          f"last training episode {episode} (seed {seed})")
    print(f"Updates per fish: min {min(t[1] for t in tables)}, max {max(t[1] for t in tables)}")

    visited_pairs = total_pairs = 0
    threat_states_visited = []
    greedy_maneuver, greedy_cohesion, greedy_free, greedy_burst = Counter(), Counter(), Counter(), Counter()
    by_sector = {sector: Counter() for sector in SECTORS}
    for _, _, values in tables:
        visited_threat = 0
        for state in range(states):
            threat = state // 6
            valid = range(actions) if threat else (0, 3, 6)
            row = [values[state * actions + a] for a in valid]
            total_pairs += len(row)
            visited = sum(v != 0 for v in row)
            visited_pairs += visited
            if visited == 0:
                continue
            maximum = max(row)
            best = [action for action in valid if values[state * actions + action] == maximum]
            weight = 1 / len(best)
            if threat:
                visited_threat += 1
                for action in best:
                    greedy_maneuver[MANEUVER[action % 3]] += weight
                    greedy_cohesion[COHESION[(action % 9) // 3]] += weight
                    greedy_burst["moderada" if action >= 9 else "máxima"] += weight
                    by_sector[SECTORS[(threat - 1) % 6]][MANEUVER[action % 3]] += weight
            else:
                for action in best:
                    greedy_free[COHESION[action // 3]] += weight
        threat_states_visited.append(visited_threat)

    print(f"Valid state-action pairs with nonzero Q (approximate coverage): {visited_pairs}/{total_pairs} "
          f"({100 * visited_pairs / total_pairs:.1f} %)")
    print(f"Threat states with nonzero Q per fish (of {states - 6}): mean {sum(threat_states_visited) / len(tables):.1f}, "
          f"min {min(threat_states_visited)}, max {max(threat_states_visited)}")

    def share(counter):
        total = sum(counter.values()) or 1
        return ", ".join(f"{k} {100 * v / total:.0f} %" for k, v in counter.most_common())

    print("Greedy preferences across nonzero states (equally weighted states and tied actions):")
    print("Greedy cohesion without threat:", share(greedy_free))
    print("Greedy maneuver under threat:", share(greedy_maneuver))
    print("Greedy cohesion under threat:", share(greedy_cohesion))
    if actions > 9:
        print("Greedy burst under threat:", share(greedy_burst))
    for sector, counter in by_sector.items():
        print(f"  threat {sector:9s}: {share(counter)}")


if __name__ == "__main__":
    main()
