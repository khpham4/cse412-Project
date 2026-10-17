-- =====================================================================
-- Bulk load of the simulation data with \copy.
-- Run from the repository root after:
--   python3 -I etl/build_load_files.py "../Two-Stage Dataset" data/clean
-- In CSV format an empty unquoted field loads as NULL.
-- Order matters: owners before the weak entity, the weak entity before its subtypes.
-- =====================================================================

\copy experiment              FROM 'data/clean/experiment.csv'              WITH (FORMAT csv, HEADER true)
\copy simulation_observation  FROM 'data/clean/simulation_observation.csv'  WITH (FORMAT csv, HEADER true)
\copy machine_observation     FROM 'data/clean/machine_observation.csv'     WITH (FORMAT csv, HEADER true)
\copy coordinator_observation FROM 'data/clean/coordinator_observation.csv' WITH (FORMAT csv, HEADER true)
\copy transducer_measurement  FROM 'data/clean/transducer_measurement.csv'  WITH (FORMAT csv, HEADER true)

ANALYZE;
