-- =====================================================================
-- Reusable views for the proposal questions (and later the agent tools).
-- =====================================================================

-- One row per machine state interval: how long the machine stayed in a phase.
-- Duration = time until the machine's next observation, capped at the run's
-- makespan (when the last wafer left), so the idle tail after production
-- ends does not count. Zero-time steps and anything after it are dropped.
CREATE OR REPLACE VIEW machine_phase_interval AS
SELECT experiment_id, machine_id, seq_no, phase, start_time, duration
FROM (
    SELECT o.experiment_id,
           o.component_id    AS machine_id,
           o.seq_no,
           o.phase,
           o.simulation_time AS start_time,
           LEAST(COALESCE(LEAD(o.simulation_time) OVER w, e.makespan), e.makespan)
               - o.simulation_time AS duration
    FROM simulation_observation o
    JOIN machine    m ON m.component_id = o.component_id
    JOIN experiment e ON e.experiment_id = o.experiment_id
    WHERE o.simulation_time IS NOT NULL
    WINDOW w AS (PARTITION BY o.experiment_id, o.component_id ORDER BY o.seq_no)
) intervals
WHERE duration > 0;

-- Idle vs. busy time for every machine in every experiment.
CREATE OR REPLACE VIEW machine_usage AS
SELECT experiment_id,
       machine_id,
       SUM(duration)                                         AS observed_time,
       COALESCE(SUM(duration) FILTER (WHERE phase = 'idle'), 0) AS idle_time,
       COALESCE(SUM(duration) FILTER (WHERE phase = 'idle'), 0) / SUM(duration) AS idle_fraction
FROM machine_phase_interval
GROUP BY experiment_id, machine_id;

-- ROUND(x, n) is only defined for numeric in PostgreSQL, so ROUND(AVG(float_col), 2) fails.
-- Accept double precision too (the simulation columns are double precision) so ad-hoc
-- queries, including the ones the LLM agent writes, do not trip over it.
CREATE OR REPLACE FUNCTION round(double precision, integer) RETURNS numeric
    LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE
    AS $$ SELECT round($1::numeric, $2) $$;
