-- Q4. Which machines have the lowest throughput across experiments?
-- Throughput (wafers per minute) as reported by each machine's transducer.
SELECT t.machine_id,
       c.segment_name,
       c.stage_no,
       COUNT(*)                             AS experiments,
       ROUND(AVG(t.throughput)::numeric, 5) AS avg_throughput,
       ROUND(MIN(t.throughput)::numeric, 5) AS min_throughput,
       ROUND(AVG(t.turnaround)::numeric, 1) AS avg_turnaround
FROM transducer_measurement t
JOIN component c ON c.component_id = t.machine_id
GROUP BY t.machine_id, c.segment_name, c.stage_no
ORDER BY avg_throughput ASC
LIMIT 5;
