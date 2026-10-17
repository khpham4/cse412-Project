## Setup log

Track of how each machine was set up for the demo. Add a row when you set up yours.

## Steps (Ubuntu)

```bash
sudo apt install postgresql                 # installs server + psql, creates cluster 16/main
sudo -u postgres createuser -s $USER        # lets your login user create databases
createdb minifab
psql minifab                                # should open: minifab=#
```

Then from the repo root:

```bash
DATA_DIR="../Two-Stage Dataset" scripts/setup_db.sh
```

Expected end of the output: row counts 3, 18, 25, 12, 6, 7, 316378, 152844, 75915, 214;
missing components `12-18-6-1541/trd1` and `6-6-0-508/ee2`; 0 rows for the step-count check.

## Verify

```bash
systemctl is-active postgresql              # active
psql minifab -c "SELECT COUNT(*) FROM simulation_observation;"   # 316378
```

