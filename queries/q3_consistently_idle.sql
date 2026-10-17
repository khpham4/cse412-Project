-- Q3. Are there any machines that are consistently idle across more than 5 experiments?
-- "Consistently idle" = idle for more than 90% of the observation window.
SELECT u.machine_id,
       c.segment_name,
       c.stage_no,
       COUNT(*) FILTER (WHERE u.idle_fraction > 0.90) AS mostly_idle_runs,
       COUNT(*)                                       AS total_runs
FROM machine_usage u
JOIN component c ON c.component_id = u.machine_id
GROUP BY u.machine_id, c.segment_name, c.stage_no
HAVING COUNT(*) FILTER (WHERE u.idle_fraction > 0.90) > 5
ORDER BY mostly_idle_runs DESC, u.machine_id;
