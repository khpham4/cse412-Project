-- Q1. Which machines have been idle the most?
-- Total idle time across all experiments, plus the average idle share per run.
SELECT u.machine_id,
       c.segment_name,
       c.stage_no,
       COUNT(*)                            AS experiments,
       ROUND(SUM(u.idle_time)::numeric, 1) AS total_idle_time,
       ROUND(AVG(u.idle_fraction)::numeric * 100, 1) AS avg_idle_pct
FROM machine_usage u
JOIN component c ON c.component_id = u.machine_id
GROUP BY u.machine_id, c.segment_name, c.stage_no
ORDER BY total_idle_time DESC;
