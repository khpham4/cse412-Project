-- =====================================================================
-- INSERT / UPDATE / DELETE demo on a made-up experiment '3-3-3-999'.
-- Leaves the database exactly as it found it.
-- =====================================================================

-- ---------- INSERT: register a new run and its first observations ----------
INSERT INTO experiment (experiment_id, pa_count, pb_count, tw_count, num_lines, observation_end)
VALUES ('3-3-3-999', 3, 3, 3, 999, 22799.0);

INSERT INTO simulation_observation
    (experiment_id, component_id, seq_no, simulation_time, phase, sigma, t_last, t_next)
VALUES ('3-3-3-999', 'a1', 0, NULL, 'idle',    'Infinity', 0.0,  'Infinity'),
       ('3-3-3-999', 'a1', 1, 0.0,  'loading', 20.5,       0.0,  20.5),
       ('3-3-3-999', 'a1', 2, 20.5, 'busy_1',  225.0,      20.5, 245.5);

INSERT INTO machine_observation
    (experiment_id, component_id, seq_no, load_time, unload_time, transport_time,
     processing_time_a, processing_time_b, step_a_count, step_b_count,
     machine_ready, wafer_in, wafer_out)
VALUES ('3-3-3-999', 'a1', 0, 0.0,  0.0, 0.0, 0.0,   0.0, 0, 0, 0, NULL,          NULL),
       ('3-3-3-999', 'a1', 1, 20.5, 0.0, 0.0, 0.0,   0.0, 0, 0, 0, 'Pa2 Pa1 Pa0', NULL),
       ('3-3-3-999', 'a1', 2, 20.5, 0.0, 0.0, 225.0, 0.0, 0, 0, 1, NULL,          NULL);

SELECT * FROM experiment WHERE experiment_id = '3-3-3-999';
SELECT * FROM simulation_observation WHERE experiment_id = '3-3-3-999' ORDER BY seq_no;

-- The CHECK constraint rejects impossible data (negative wafer count):
INSERT INTO experiment (experiment_id, pa_count, pb_count, tw_count, num_lines)
VALUES ('bad-run', -1, 3, 3, 10);

-- ---------- UPDATE: the run's results come in ----------
UPDATE experiment
SET makespan           = 3400.0,
    factory_throughput = 0.0031,
    factory_turnaround = 2400.5,
    unprocessed_jobs   = 0
WHERE experiment_id = '3-3-3-999';

SELECT experiment_id, makespan, factory_throughput, factory_turnaround, unprocessed_jobs
FROM experiment WHERE experiment_id = '3-3-3-999';

-- ---------- DELETE: drop the run; its observations go with it (CASCADE) ----------
SELECT COUNT(*) AS observations_before FROM simulation_observation WHERE experiment_id = '3-3-3-999';

DELETE FROM experiment WHERE experiment_id = '3-3-3-999';

SELECT (SELECT COUNT(*) FROM simulation_observation WHERE experiment_id = '3-3-3-999') AS observations_after,
       (SELECT COUNT(*) FROM machine_observation    WHERE experiment_id = '3-3-3-999') AS machine_rows_after;
