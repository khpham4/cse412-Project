-- Q5. At which processing stage are the largest number of machines idle?
-- avg_idle_machines = expected number of that segment's machines sitting idle
-- at any moment during production = total idle time / makespan.
WITH per_run AS (
    SELECT u.experiment_id,
           c.segment_name,
           COUNT(*)                     AS machines,
           SUM(u.idle_time) / e.makespan AS idle_machines
    FROM machine_usage u
    JOIN component  c ON c.component_id = u.machine_id
    JOIN experiment e ON e.experiment_id = u.experiment_id
    GROUP BY u.experiment_id, c.segment_name, e.makespan
)
SELECT segment_name,
       MAX(machines)                          AS machines,
       ROUND(AVG(idle_machines)::numeric, 2)  AS avg_idle_machines,
       ROUND(AVG(idle_machines / machines)::numeric * 100, 1) AS avg_idle_pct
FROM per_run
GROUP BY segment_name
ORDER BY avg_idle_machines DESC;
