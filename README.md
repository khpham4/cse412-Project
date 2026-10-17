# CSE 412 — LLM-Agent-Powered Database for a Semiconductor Mini-Fab (Group 18)

PostgreSQL database built from the Two-Stage Cascade Mini-Fab simulation dataset:
18 simulation runs × 25 factory components, ~316k state observations.

> This data is provided by the Arizona Center for Integrative Modeling & Simulation
> for research and teaching purposes. The raw dataset is **not** in this repo
> (ACIMS Data Policy forbids redistribution) — keep your own copy locally.

## Quick start

```bash
# 1. PostgreSQL (once per machine) — see docs/SETUP.md
sudo apt install postgresql
sudo -u postgres createuser -s $USER

# 2. Build the database (cleans CSVs, creates tables, loads, validates; ~15 s)
DATA_DIR="../Two-Stage Dataset" scripts/setup_db.sh

# 3. Run the midterm demo
psql minifab -f demo/demo.sql
```

`DATA_DIR` is the folder that contains the experiment folders (`0-6-0-235/`, `12-24-0-1417/`, …).
It defaults to `../Two-Stage Dataset`.

## Layout

| Path | What it is |
|---|---|
| `db/00_schema.sql` | DDL: 10 tables (ER-to-relational) |
| `db/01_seed.sql` | `INSERT`s for the factory layout: segments, components, machines, coordinators, transducers |
| `db/02_load.sql` | `\copy` bulk load of the cleaned simulation data |
| `db/03_views.sql` | `machine_phase_interval`, `machine_usage` (idle/busy time per run) |
| `db/04_validate.sql` | Row counts and integrity checks after loading |
| `etl/build_load_files.py` | Raw CSVs → cleaned CSVs in `data/clean/` (gitignored) |
| `queries/q1…q5_*.sql` | The five proposal questions |
| `queries/insert_update_delete.sql` | INSERT / UPDATE / DELETE demo (leaves the data unchanged) |
| `demo/demo.sql` | Full console walkthrough; pauses between sections |
| `scripts/setup_db.sh` | One-command rebuild |

## Schema at a glance

| Table | Primary key | Rows |
|---|---|---|
| `segment` | `segment_name` | 3 |
| `experiment` | `experiment_id` (folder name, e.g. `12-24-0-1417`) | 18 |
| `component` | `component_id` (CSV file name, e.g. `a1` = machine A, stage 1) | 25 |
| `machine` / `coordinator` / `transducer` | `component_id` (ISA subclasses) | 12 / 6 / 7 |
| `simulation_observation` | `(experiment_id, component_id, seq_no)` — weak entity | 316,378 |
| `machine_observation` | same as above | 152,844 |
| `coordinator_observation` | same as above | 75,915 |
| `transducer_measurement` | `(experiment_id, transducer_id, machine_id)` | 214 |

## Proposal questions

| # | Question | File |
|---|---|---|
| Q1 | Which machines have been idle the most? | `queries/q1_idle_most.sql` |
| Q2 | Which machines are overloaded and become bottlenecks? | `queries/q2_bottlenecks.sql` |
| Q3 | Are any machines consistently idle across more than 5 experiments? | `queries/q3_consistently_idle.sql` |
| Q4 | Which machines have the lowest throughput across experiments? | `queries/q4_lowest_throughput.sql` |
| Q5 | At which processing stage are the most machines idle? | `queries/q5_idle_by_segment.sql` |

Idle and busy time are measured over each run's **makespan** (start until the last wafer leaves
the factory), not the full 22,799-minute transducer window, so the idle tail after production
does not dominate the numbers.
