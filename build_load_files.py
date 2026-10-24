#!/usr/bin/env python3
"""Turn the raw Two-Stage Mini-Fab CSVs into clean files for PostgreSQL \\copy

matching your original schema order with seq_no and component_id added.

Usage: python3 -I etl/build_load_files.py <dataset_dir> <out_dir>
"""

import csv
import os
import re
import sys

MACHINE_STEPS = {"a": (1, 5), "b": (1, 5), "c": (2, 4), "d": (2, 4),
                 "e": (3, 6), "f": (3, 6), "g": (3, 6)}
COORDINATOR_STEPS = {"ab": (1, 5), "cd": (2, 4), "ee": (3, 6)}
MACHINES = ["a1", "a2", "b1", "b2", "c1", "c2", "d1", "d2", "e1", "e2", "f1", "g1"]
COORDINATORS = ["ab1", "ab2", "cd1", "cd2", "ee1", "ee2"]
TRANSDUCERS = ["tr", "trd1", "trd2", "tri1", "tri2", "trl1", "trl2"]

EXPERIMENT_RE = re.compile(r"^(\d+)-(\d+)-(\d+)-(\d+)$")
SUMMARY_TARGET_RE = re.compile(r"^Thruput([A-G])$")


def number(text):
    """Safely validate a float cell. Returns empty string if invalid or non-numeric."""
    if not text:
        return ""
    text = str(text).strip().strip("{}").strip()
    if text == "" or text.lower() in ("inf", "-inf", "nan"):
        return text if text else ""
    try:
        float(text)
        return text
    except ValueError:
        return ""


def integer(text):
    """Safely validate an integer cell. Returns empty string if invalid or non-numeric."""
    if not text:
        return ""
    text = str(text).strip().strip("{}").strip()
    if text == "":
        return ""
    try:
        return str(int(float(text)))
    except ValueError:
        return ""


def read_component(path):
    """Return (header, rows). Skips the trailing line that holds only the end time."""
    with open(path, newline="") as f:
        rows = list(csv.reader(f))
    header = rows[0]
    data = [r for r in rows[1:] if len(r) == len(header)]
    return header, data


def first_value(header, data, column):
    """The single non-empty value of a summary column (reported once per run)."""
    if column not in header:
        return ""
    i = header.index(column)
    values = [r[i] for r in data if r[i].strip()]
    return values[0] if values else ""

def clean_string(text):
    """Clean a string for CSV output."""
    a_waffer = "Pa"
    b_waffer = "Pb"
    tw_waffer = "Tw"
    if not text:
        return ""
    if a_waffer in text:
        cleaned = a_waffer
    elif b_waffer in text:
        cleaned = b_waffer
    elif tw_waffer in text:
        cleaned = tw_waffer
    return cleaned if cleaned.lower() not in ("inf", "-inf", "nan", "") else ""

def machine_ready(text):
    """find out if the machine is ready or not"""
    machine = "Machine"
    if machine in text:
        return 1
    else:
        return ""


def main(dataset_dir, out_dir):
    os.makedirs(out_dir, exist_ok=True)
    
    outputs = {
        "experiment": [
            "experiment_id", "pa_count", "pb_count", "tw_count", "num_lines"
        ],
        "simulation_observation": [
            "simulation_time", "experiment_id", "component_id", "seq_no", 
            "phase", "sigma", "loadTime", "unloadTime", "processingTime1", "transportTime", "processingTime5"
        ],
        "machine_observation": [
            "simulation_time", "experiment_id", "component_id", "seq_no", 
            "machine_ready", "d_in", "l_6_out", "i_2_out"
        ],
        "coordinator_observation": [
            "simulation_time", "experiment_id", "component_id", "seq_no", 
            "phase", "sigma"
        ],
        "transducer_measurement": [
            "experiment_id", "transducer_id", "machine_id", 
            "throughput", "turnaround"
        ],
    }
    
    files = {name: open(os.path.join(out_dir, name + ".csv"), "w", newline="", encoding="utf-8") for name in outputs}
    writers = {name: csv.writer(f) for name, f in files.items()}
    for name, columns in outputs.items():
        writers[name].writerow(columns)
    counts = {name: 0 for name in outputs}

    def write(name, row):
        writers[name].writerow(row)
        counts[name] += 1

    for exp in sorted(os.listdir(dataset_dir)):
        match = EXPERIMENT_RE.match(exp)
        if not match:
            continue
        exp_dir = os.path.join(dataset_dir, exp)
        times = None
        missing = []

        for comp in MACHINES + COORDINATORS + TRANSDUCERS:
            path = os.path.join(exp_dir, comp + ".csv")
            if not os.path.exists(path):
                missing.append(comp)
                continue
            header, data = read_component(path)
            col = {name: i for i, name in enumerate(header)}

            comp_times = [r[0].strip() for r in data]
            if times is None:
                times = comp_times
            elif comp_times != times:
                raise ValueError(f"{exp}/{comp}: time column differs from other components")

            for seq, r in enumerate(data):
                sim_time = number(r[0])
                if not sim_time:
                    continue

                phase = r[col["Phase"]].strip() if "Phase" in col else ""
                sigma = number(r[col["Sigma"]]) if "Sigma" in col else ""
                
                # Matches order: simulation_time, experiment_id, component_id, seq_no, ...
                base_key = [sim_time, exp, comp, seq]

                # 1. simulation_observation
                write("simulation_observation", base_key + [
                    phase, sigma,
                    number(r[col["loadTime"]]) if "loadTime" in col else "",
                    number(r[col["unloadTime"]]) if "unloadTime" in col else "",
                    number(r[col["processingTime1"]]) if "processingTime1" in col else "",
                    number(r[col["transportTime"]]) if "transportTime" in col else "",
                    number(r[col["processingTime5"]]) if "processingTime5" in col else ""
                ])

                if comp in MACHINES:
                    # 2. machine_observation 
                    write("machine_observation", base_key + [
                        machine_ready(r[col["machine_ready"]]) if "machine_ready" in col else "",
                        clean_string(r[col["d_in"]]) if "d_in" in col else "",
                        clean_string(r[col["l_6_out"]]) if "l_6_out" in col else "",
                        clean_string(r[col["i_2_out"]]) if "i_2_out" in col else ""
                    ])
                elif comp in COORDINATORS:
                    # 3. coordinator_observation
                    write("coordinator_observation", base_key + [
                        phase, sigma
                    ])

            if comp == "tr":
                tr_header, tr_data = header, data
            elif comp in TRANSDUCERS:
                stage = comp[-1]
                for column in header:
                    target = SUMMARY_TARGET_RE.match(column)
                    if not target:
                        continue
                    letter = target.group(1)
                    # 4. transducer_measurement
                    write("transducer_measurement", [
                        exp, comp, letter.lower() + stage,
                        number(first_value(header, data, column)),
                        number(first_value(header, data, "TurnAround" + letter))
                    ])

        pa, pb, tw, lines = match.groups()
        # 5. experiment table
        write("experiment", [exp, pa, pb, tw, lines])

        note = f"  (missing: {', '.join(missing)})" if missing else ""
        print(f"{exp:>14}: {len(times):5d} steps{note}")

    for f in files.values():
        f.close()
    print("\nRows written:")
    for name, n in counts.items():
        print(f"  {name:25s} {n:8d}")


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    main(sys.argv[1], sys.argv[2])