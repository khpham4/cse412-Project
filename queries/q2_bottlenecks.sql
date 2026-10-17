-- Q2. Which machines are overloaded and become bottlenecks?
-- A bottleneck machine is busy most of the time AND has work piling up in
-- front of it: the coordinator queue for its steps (same segment and stage).
WITH busy AS (
    SELECT machine_id,
           AVG(1 - idle_fraction) AS avg_busy_fraction
    FROM machine_usage
    GROUP BY machine_id
),
queue AS (
    SELECT c.segment_name,
           c.stage_no,
           AVG(q.queue_a + q.queue_b) AS avg_waiting_wafers,
           MAX(q.queue_a + q.queue_b) AS max_waiting_wafers
    FROM coordinator_observation q
    JOIN component c ON c.component_id = q.component_id
    GROUP BY c.segment_name, c.stage_no
)
SELECT b.machine_id,
       c.segment_name,
       c.stage_no,
       ROUND(b.avg_busy_fraction::numeric * 100, 1) AS avg_busy_pct,
       ROUND(q.avg_waiting_wafers::numeric, 2)      AS avg_waiting_wafers,
       q.max_waiting_wafers
FROM busy b
JOIN component c ON c.component_id = b.machine_id
JOIN queue q     ON q.segment_name = c.segment_name AND q.stage_no = c.stage_no
ORDER BY avg_busy_pct DESC, avg_waiting_wafers DESC
LIMIT 5;
