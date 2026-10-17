-- =====================================================================
-- Post-load checks. Expected values come from the loader's own summary.
-- =====================================================================

\echo '--- Row counts (expected: 3, 18, 25, 12, 6, 7, 316378, 152844, 75915, 214)'
SELECT table_name, row_count FROM (
              SELECT 1 AS ord, 'segment' AS table_name, COUNT(*) AS row_count FROM segment
    UNION ALL SELECT 2, 'experiment', COUNT(*) FROM experiment
    UNION ALL SELECT 3, 'component', COUNT(*) FROM component
    UNION ALL SELECT 4, 'machine', COUNT(*) FROM machine
    UNION ALL SELECT 5, 'coordinator', COUNT(*) FROM coordinator
    UNION ALL SELECT 6, 'transducer', COUNT(*) FROM transducer
    UNION ALL SELECT 7, 'simulation_observation', COUNT(*) FROM simulation_observation
    UNION ALL SELECT 8, 'machine_observation', COUNT(*) FROM machine_observation
    UNION ALL SELECT 9, 'coordinator_observation', COUNT(*) FROM coordinator_observation
    UNION ALL SELECT 10, 'transducer_measurement', COUNT(*) FROM transducer_measurement
) counts ORDER BY ord;

\echo '--- Components with no data in an experiment (expected: 12-18-6-1541/trd1, 6-6-0-508/ee2)'
SELECT e.experiment_id, c.component_id
FROM experiment e CROSS JOIN component c
WHERE NOT EXISTS (SELECT 1 FROM simulation_observation o
                  WHERE o.experiment_id = e.experiment_id AND o.component_id = c.component_id)
ORDER BY 1, 2;

\echo '--- Every component of an experiment has the same number of steps (expected: 0 rows)'
SELECT experiment_id, MIN(n) AS min_steps, MAX(n) AS max_steps
FROM (SELECT experiment_id, component_id, COUNT(*) AS n
      FROM simulation_observation GROUP BY 1, 2) per_component
GROUP BY experiment_id
HAVING MIN(n) <> MAX(n);
