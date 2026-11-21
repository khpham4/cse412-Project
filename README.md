# MiniFab Agent — CSE 412 Group 18

An LLM agent that answers semiconductor service engineers' questions about a simulated chip
factory, by querying a PostgreSQL database built from the Two-Stage Cascade Mini-Fab dataset
(18 simulation runs × 25 factory components, ~316k state observations).

```
React chat UI  →  ASP.NET Core 8 (agent loop + 5 tools)  →  PostgreSQL (minifab)
                          ↕
            ASU Voyager LLM (deepseek-v4-1-flash, OpenAI-compatible API)
```

> This data is provided by the Arizona Center for Integrative Modeling & Simulation for research
> and teaching purposes. The raw dataset is **not** in this repo and must never be committed
> (ACIMS Data Policy §6b). Each of us keeps our own local copy.

---

## Setup (about 15 minutes, once per machine)

You need four things: **PostgreSQL**, **Python 3**, **.NET 8 SDK** and **Node.js 18+**, plus the
raw dataset and the team's ASU Voyager API key (shared privately — ask Bach).

### 1. Install the tools

<details open>
<summary><b>Ubuntu / Debian</b></summary>

```bash
sudo apt install -y postgresql python3 dotnet-sdk-8.0 nodejs npm
sudo -u postgres createuser -s $USER      # lets your login user create databases
```
</details>

<details>
<summary><b>macOS</b> (Homebrew)</summary>

```bash
brew install postgresql@16 python dotnet@8 node
brew services start postgresql@16
```
</details>

<details>
<summary><b>Windows</b></summary>

1. PostgreSQL 16: <https://www.postgresql.org/download/windows/> — remember the password you
   set for the `postgres` user. Add `C:\Program Files\PostgreSQL\16\bin` to your `PATH`.
2. Python 3: <https://www.python.org/downloads/> (tick "Add to PATH").
3. .NET 8 SDK: <https://dotnet.microsoft.com/download/dotnet/8.0>
4. Node.js 20 LTS: <https://nodejs.org/>
5. Use **Git Bash** (comes with Git for Windows) for the commands below.
</details>

Check everything is there:

```bash
psql --version && python3 --version && dotnet --version && node --version
```

(On Windows, `python` instead of `python3`.)

### 2. Get the code and the dataset

```bash
git clone git@github.com:khpham4/cse412-Project.git
cd cse412-Project
```

Put the raw dataset folder **next to** the repo (not inside it), named `Two-Stage Dataset`:

```
some-folder/
├── cse412-Project/          ← this repo
└── Two-Stage Dataset/       ← 0-6-0-235/, 12-24-0-1417/, … (18 folders)
```

It can live elsewhere; then pass `DATA_DIR="/path/to/Two-Stage Dataset"` in step 3.

### 3. Build the database

From the repo root:

```bash
scripts/setup_db.sh
```

This cleans the raw CSVs (`etl/build_load_files.py` → `data/clean/`), creates the `minifab`
database, creates the tables, loads the data and runs checks (~15 s). The end of the output
should show:

- row counts `3, 18, 25, 12, 6, 7, 316378, 152844, 75915, 214`
- missing components `12-18-6-1541 / trd1` and `6-6-0-508 / ee2` (expected, the dataset lacks them)
- `(0 rows)` for the step-count check

<details>
<summary><b>Windows:</b> if the script cannot connect</summary>

Tell psql who you are first, then run the script in Git Bash:

```bash
export PGUSER=postgres PGPASSWORD=your_postgres_password PGHOST=localhost
scripts/setup_db.sh
```

Or run the steps by hand from the repo root:

```bash
python etl/build_load_files.py "../Two-Stage Dataset" data/clean
createdb -U postgres minifab
psql -U postgres -d minifab -v ON_ERROR_STOP=1 -f db/00_schema.sql -f db/01_seed.sql \
     -f db/02_load.sql -f db/03_views.sql -f db/04_validate.sql
```
</details>

### 4. Add the Voyager API key

The agent calls the free ASU Voyager server (`https://openai.rc.asu.edu/v1`, model `deepseek-v4-1-flash`).
Get the team key from Bach **privately** (never in a group chat, issue or commit), then add it to
your shell profile:

```bash
echo 'export VOYAGER_API_KEY=your-key-here' >> ~/.bashrc     # zsh/macOS: ~/.zshrc
source ~/.bashrc
echo ${#VOYAGER_API_KEY}                                     # prints the key length, not 0
```

No spaces around `=` — `export VOYAGER_API_KEY = key` silently leaves it empty.
The backend reads `VOYAGER_API_KEY` from the environment, so always start `dotnet run` from a
terminal that has it (any terminal opened after this step, or run `source ~/.bashrc` first).

<details>
<summary><b>Windows</b> (no <code>~/.bashrc</code>)</summary>

In Git Bash, `~/.bashrc` works the same way as above. Or set it once for your user in PowerShell,
then open a new terminal:

```powershell
setx VOYAGER_API_KEY "your-key-here"
setx MINIFAB_DB "Host=localhost;Database=minifab;Username=postgres;Password=your_postgres_password"
```

`MINIFAB_DB` is needed on Windows because PostgreSQL there logs in with a password. (On Linux and
macOS the app connects through the local socket as your login user.)

Alternative for any OS: `cp app/backend/.env.example app/backend/.env` and put the same
`KEY=value` lines in it. `.env` is gitignored; environment variables win if both are set.
</details>

<details>
<summary>Optional: other models or providers (OpenRouter)</summary>

The toolbar above the chat switches **provider** (ASU Voyager / OpenRouter), **model** (DeepSeek V4.1 Flash,
Qwen 3.8 27B, or any custom model id) and **reasoning effort**. Your choice is remembered in
the browser, and each answer shows which model produced it.

OpenRouter is much faster (~2 s per model call vs 5–20 s on Voyager) but needs your **own** key:
`export OPENROUTER_API_KEY=sk-or-v1-...` in `~/.bashrc`. Providers without a key show "(no key)".

Server-side defaults live in `app/backend/appsettings.json` under `Llm`; these environment variables
override them: `LLM_PROVIDER`, `LLM_MODEL`, `LLM_REASONING_EFFORT` (`low`/`medium`/`high`/`none`).
List every Voyager model with
`curl -s -H "Authorization: Bearer $VOYAGER_API_KEY" https://openai.rc.asu.edu/v1/models`.
</details>

### 5. Build the UI and start the app

```bash
cd app/frontend
npm install
npm run build          # puts the built UI into app/backend/wwwroot

cd ../backend
dotnet run             # first run downloads packages (~1 min)
```

When you see `Now listening on: http://localhost:5080`, open **<http://localhost:5080>**.

The top-right badge should read **DB connected**, and the toolbar should show **ASU Voyager · DeepSeek V4.1 Flash**.
Click one of the Q1–Q5 buttons; the answer should end with **✓ Verified against source records**.

---

## Daily use

| Task | Command |
|---|---|
| Start the app | `cd app/backend && dotnet run` → <http://localhost:5080> |
| Work on the UI with live reload | keep `dotnet run` running, then `cd app/frontend && npm run dev` → <http://localhost:5173> |
| Rebuild the UI for `dotnet run` | `cd app/frontend && npm run build` |
| Rebuild the database | `scripts/setup_db.sh` (drops and recreates all tables) |
| Open the SQL console | `psql minifab` |
| Run the midterm console demo | `psql minifab -f demo/demo.sql` |
| Check the backend without the UI | `curl localhost:5080/api/health` |

## Troubleshooting

| Symptom | Fix |
|---|---|
| Badge says **No VOYAGER_API_KEY** | This terminal does not have the key: `echo ${#VOYAGER_API_KEY}` prints `0`. Check the `~/.bashrc` line has no spaces around `=`, run `source ~/.bashrc`, then restart `dotnet run`. |
| Badge says **DB error** | Database not built (step 3), or on Windows `MINIFAB_DB` is not set (step 4). |
| `role "<you>" does not exist` | Ubuntu: `sudo -u postgres createuser -s $USER`. Windows: set `PGUSER=postgres` (step 3). |
| `dotnet: command not found` | Install the .NET 8 SDK (step 1) and open a new terminal. |
| Page is blank / 404 at localhost:5080 | Run `npm run build` in `app/frontend` (step 5). |
| `voyager returned 401` | Key is wrong or expired; ask Bach for the current one. |
| Answers are slow (30–60 s) | Voyager is a shared university server (~25 tokens/s). Switch to OpenRouter in the toolbar if you have a key, or try another Voyager model. |
| Port 5080 already in use | Another `dotnet run` is still open; close it (Ctrl+C). |

---

## How it works

### The agent

`POST /api/chat` runs the loop from our proposal:
**request → LLM → tool selection → tool execution (PostgreSQL) → result verification → LLM → answer.**
The backend refuses to return a numeric answer until the model has re-checked it with
`verify_result`. Every query runs in a **read-only transaction that is always rolled back**, with a
10-second timeout, so the agent cannot change data.

| Tool | What it does |
|---|---|
| `get_database_schema` | Tables, columns, keys and what each table means (PostgreSQL catalog) |
| `search_experiments` | Finds runs by wafer mix (Pa / Pb / Tw counts, wafer types present or absent) |
| `analyze_machine_performance` | Ranks machines by idle time, utilization, processing time, throughput or turnaround; filters by run, machine, segment, stage, time window |
| `detect_bottlenecks` | Utilization × wafers queued at the coordinator feeding each machine |
| `verify_result` | Runs an independent read-only SELECT to confirm a result |

Under each answer, **"How I got this"** shows every tool call with its inputs, the SQL and the rows.

### The database

| Table | Primary key | Rows |
|---|---|---|
| `segment` | `segment_name` | 3 |
| `experiment` | `experiment_id` (folder name `Pa-Pb-Tw-lines`, e.g. `12-24-0-1417`) | 18 |
| `component` | `component_id` (CSV file name, e.g. `a1` = machine A, stage 1) | 25 |
| `machine` / `coordinator` / `transducer` | `component_id` (ISA subclasses) | 12 / 6 / 7 |
| `simulation_observation` | `(experiment_id, component_id, seq_no)` — weak entity | 316,378 |
| `machine_observation` | same — load/unload/transport/setup/processing times, `machine_ready`, `wafer_in`/`wafer_out` | 152,844 |
| `coordinator_observation` | same — queue lengths `queue_a`, `queue_b` | 75,915 |
| `transducer_measurement` | `(experiment_id, transducer_id, machine_id)` — final throughput/turnaround | 214 |

Views: `part_of` (component → segment), `machine_phase_interval` (how long each machine stayed in
each phase), `machine_usage` (idle time and idle fraction per machine per run).

Idle and busy time are measured over each run's **makespan** (start until the last wafer leaves),
not the full 22,799-minute transducer window, so the idle tail after production does not dominate.

### Repository layout

| Path | What it is |
|---|---|
| `app/backend/` | ASP.NET Core 8 API: `Program.cs`, `Agent/` (OpenAI-compatible LLM client, agent loop, prompt), `Tools/` (the 5 tools), `Data/Db.cs` (read-only query runner) |
| `app/frontend/` | React + Vite + TypeScript chat UI (`src/App.tsx`, `src/Steps.tsx`) |
| `db/` | `00_schema.sql` DDL · `01_seed.sql` factory layout · `02_load.sql` bulk `\copy` · `03_views.sql` · `04_validate.sql` |
| `etl/build_load_files.py` | Raw CSVs → cleaned CSVs in `data/clean/` (gitignored) |
| `queries/` | The five proposal questions in SQL, plus the INSERT/UPDATE/DELETE demo |
| `demo/demo.sql` | Midterm console walkthrough |
| `scripts/setup_db.sh` | One-command database rebuild |

### Rules for the repo

- Never commit the raw dataset, `data/clean/` or any API key. Keys live in `~/.bashrc` (or the gitignored `app/backend/.env`), never in code.
- Work on a branch and open a pull request into `final`.
