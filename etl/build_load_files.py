#!/usr/bin/env python3
"""Turn the raw Two-Stage Mini-Fab CSVs into clean files for PostgreSQL \\copy.

Usage: python3 -I etl/build_load_files.py <dataset_dir> <out_dir>

<dataset_dir> holds one folder per experiment (e.g. "12-24-0-1417"), each with
one CSV per component (a1.csv, ab1.csv, tr.csv, ...). Writes to <out_dir>:
  experiment.csv, simulation_observation.csv, machine_observation.csv,
  coordinator_observation.csv, transducer_measurement.csv
"""
import csv
import os
import re
import sys

# Must match db/01_seed.sql.
MACHINE_STEPS = {"a": (1, 5), "b": (1, 5), "c": (2, 4), "d": (2, 4),
                 "e": (3, 6), "f": (3, 6), "g": (3, 6)}
COORDINATOR_STEPS = {"ab": (1, 5), "cd": (2, 4), "ee": (3, 6)}
MACHINES = ["a1", "a2", "b1", "b2", "c1", "c2", "d1", "d2", "e1", "e2", "f1", "g1"]
COORDINATORS = ["ab1", "ab2", "cd1", "cd2", "ee1", "ee2"]
TRANSDUCERS = ["tr", "trd1", "trd2", "tri1", "tri2", "trl1", "trl2"]

EXPERIMENT_RE = re.compile(r"^(\d+)-(\d+)-(\d+)-(\d+)$")
SUMMARY_TARGET_RE = re.compile(r"^Thruput([A-G])$")  # per-machine final throughput column


def number(text):
    """Validate a float cell; '{ 0.0048} ' wrappers are stripped. Empty -> NULL."""
    text = text.strip().strip("{}").strip()
    if text == "":
        return ""
    float(text)  # raises on garbage; 'Infinity' and '7.8E-4' are valid
    return text


def lot(row, ports):
    """Wafer lot passing through a port at this step, e.g. '{Pa6} {Pa4}' -> 'Pa6 Pa4'."""
    for i in ports:
        wafers = re.findall(r"\{\s*([^{}]+?)\s*\}", row[i])
        if wafers:
            return " ".join(wafers)
    return ""


def integer(text):
    text = text.strip().strip("{}").strip()
    if text == "":
        return ""
    return str(int(text))


def read_component(path):
    """Return (header, rows). Skips the trailing line that holds only the end time."""
    with open(path, newline="") as f:
        rows = list(csv.reader(f))
    header = rows[0]
    data = [r for r in rows[1:] if len(r) == len(header)]
    return header, data


def first_value(header, data, column):
    """The single non-empty value of a summary column (reported once per run)."""
    i = header.index(column)
    values = [r[i] for r in data if r[i].strip()]
    return values[0] if values else ""


def main(dataset_dir, out_dir):
    os.makedirs(out_dir, exist_ok=True)
    outputs = {
        "experiment": ["experiment_id", "pa_count", "pb_count", "tw_count", "num_lines",
                       "observation_end", "makespan", "factory_throughput", "factory_turnaround",
                       "unprocessed_jobs"],
        "simulation_observation": ["experiment_id", "component_id", "seq_no", "simulation_time",
                                   "phase", "sigma", "t_last", "t_next"],
        "machine_observation": ["experiment_id", "component_id", "seq_no", "load_time",
                                "unload_time", "transport_time", "setup_time",
                                "processing_time_a", "processing_time_b",
                                "step_a_count", "step_b_count",
                                "machine_ready", "wafer_in", "wafer_out"],
        "coordinator_observation": ["experiment_id", "component_id", "seq_no",
                                    "queue_a", "queue_b"],
        "transducer_measurement": ["experiment_id", "transducer_id", "machine_id",
                                   "throughput", "turnaround"],
    }
    files = {name: open(os.path.join(out_dir, name + ".csv"), "w", newline="") for name in outputs}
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

            # Every component of an experiment is logged at the same global steps.
            comp_times = [r[0].strip() for r in data]
            if times is None:
                times = comp_times
            elif comp_times != times:
                raise ValueError(f"{exp}/{comp}: time column differs from other components")

            for seq, r in enumerate(data):
                key = [exp, comp, seq]
                write("simulation_observation", key + [
                    number(r[0]), r[col["Phase"]].strip(), number(r[col["Sigma"]]),
                    number(r[col["tL"]]), number(r[col["tN"]])])

                if comp in MACHINES:
                    a, b = MACHINE_STEPS[comp[0]]
                    # Port names differ per machine (d_in, i_in, l_6_out, ...).
                    in_ports = [i for name, i in col.items() if name.endswith("_in")]
                    out_ports = [i for name, i in col.items() if name.endswith("_out")]
                    write("machine_observation", key + [
                        number(r[col["loadTime"]]), number(r[col["unloadTime"]]),
                        number(r[col["transportTime"]]),
                        number(r[col["setup"]]) if "setup" in col else "",
                        number(r[col[f"processingTime{a}"]]), number(r[col[f"processingTime{b}"]]),
                        integer(r[col[f"step{a}"]]), integer(r[col[f"step{b}"]]),
                        "1" if r[col["machineReady"]].strip() else "0",
                        lot(r, in_ports), lot(r, out_ports)])
                elif comp in COORDINATORS:
                    a, b = COORDINATOR_STEPS[comp[:2]]
                    write("coordinator_observation", key + [
                        integer(r[col[f"q_step{a}"]]), integer(r[col[f"q_step{b}"]])])

            if comp == "tr":
                tr_header, tr_data = header, data
            elif comp in TRANSDUCERS:
                stage = comp[-1]
                for column in header:
                    target = SUMMARY_TARGET_RE.match(column)
                    if not target:
                        continue
                    letter = target.group(1)
                    write("transducer_measurement", [
                        exp, comp, letter.lower() + stage,
                        number(first_value(header, data, column)),
                        number(first_value(header, data, "TurnAround" + letter))])

        pa, pb, tw, lines = match.groups()
        solved = tr_header.index("solved")
        makespan = [r[0] for r in tr_data if r[solved].strip()][-1]  # last wafer leaves the factory
        write("experiment", [
            exp, pa, pb, tw, lines,
            number(tr_data[0][tr_header.index("Sigma")]),  # tr's initial sigma = its observation window
            number(makespan),
            number(first_value(tr_header, tr_data, "Thruput")),
            number(first_value(tr_header, tr_data, "TurnAround")),
            integer(first_value(tr_header, tr_data, "UnprocessedJobs"))])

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
