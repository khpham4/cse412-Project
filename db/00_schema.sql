-- =====================================================================
-- Two-Stage Cascade Mini-Fab — relational schema (ER-to-relational)
-- Translation rules follow CSE 412 Lecture 5:
--   strong entity        -> its own table
--   N:1 relationship     -> foreign key on the "many" side
--   weak entity          -> one table with owner keys + partial key,
--                           ON DELETE CASCADE from every owner
--   ISA hierarchy        -> superclass table + one table per subclass
--   ternary relationship -> table holding the keys of all participants
-- =====================================================================

SET client_min_messages = warning;

DROP VIEW IF EXISTS part_of CASCADE;
DROP TABLE IF EXISTS transducer_measurement, coordinator_observation, machine_observation,
                     simulation_observation, transducer, coordinator, machine,
                     component, experiment, segment CASCADE;

-- ---------------------------------------------------------------------
-- Strong entities
-- ---------------------------------------------------------------------

-- Segment: one manufacturing area of the factory floor.
CREATE TABLE segment (
    segment_name VARCHAR(20) PRIMARY KEY
        CHECK (segment_name IN ('Diffusion', 'Implantation', 'Lithography'))
);

-- Experiment: one simulation run. The folder name encodes Pa-Pb-Tw-lines,
-- e.g. '0-6-0-235' = 0 Pa, 6 Pb, 0 Tw wafers and 235 lines per CSV file.
CREATE TABLE experiment (
    experiment_id      VARCHAR(20)      PRIMARY KEY,
    pa_count           INTEGER          NOT NULL CHECK (pa_count >= 0),
    pb_count           INTEGER          NOT NULL CHECK (pb_count >= 0),
    tw_count           INTEGER          NOT NULL CHECK (tw_count >= 0),
    num_lines          INTEGER          NOT NULL CHECK (num_lines > 0),
    -- Results reported by the factory-level transducer (tr).
    observation_end    DOUBLE PRECISION CHECK (observation_end > 0),  -- transducer window length
    makespan           DOUBLE PRECISION CHECK (makespan > 0),         -- time the last wafer left the factory
    factory_throughput DOUBLE PRECISION CHECK (factory_throughput >= 0),
    factory_turnaround DOUBLE PRECISION CHECK (factory_turnaround >= 0),
    unprocessed_jobs   INTEGER          CHECK (unprocessed_jobs >= 0),
    CHECK (pa_count + pb_count + tw_count > 0),
    CHECK (makespan <= observation_end)
);

-- ---------------------------------------------------------------------
-- ISA hierarchy: Component -> Machine | Coordinator | Transducer
-- Disjoint and covering, but the superclass table is kept because the
-- relationships Part of and Gives attach to Component itself.
-- ---------------------------------------------------------------------

-- Component: anything in the model that logs its own state.
-- component_id is the CSV file name: letter(s) = component, digit = stage.
-- Part of (N:1, key constraint) -> segment_name foreign key.
-- Partial participation: the factory-wide transducer 'tr' has no segment.
CREATE TABLE component (
    component_id   VARCHAR(5)  PRIMARY KEY,
    component_type VARCHAR(12) NOT NULL
        CHECK (component_type IN ('machine', 'coordinator', 'transducer')),
    stage_no       SMALLINT    CHECK (stage_no IN (1, 2)),
    segment_name   VARCHAR(20) REFERENCES segment (segment_name) ON UPDATE CASCADE
);

-- Machine: does the processing work. Each machine serves two process steps.
CREATE TABLE machine (
    component_id VARCHAR(5) PRIMARY KEY
        REFERENCES component (component_id) ON DELETE CASCADE,
    machine_code CHAR(1)    NOT NULL CHECK (machine_code BETWEEN 'A' AND 'G'),
    step_a       SMALLINT   NOT NULL CHECK (step_a BETWEEN 1 AND 6),
    step_b       SMALLINT   NOT NULL CHECK (step_b BETWEEN 1 AND 6),
    CHECK (step_a < step_b)
);

-- Coordinator: dispatches wafer lots to the machines of one segment.
CREATE TABLE coordinator (
    component_id VARCHAR(5) PRIMARY KEY
        REFERENCES component (component_id) ON DELETE CASCADE,
    step_a       SMALLINT   NOT NULL CHECK (step_a BETWEEN 1 AND 6),
    step_b       SMALLINT   NOT NULL CHECK (step_b BETWEEN 1 AND 6),
    CHECK (step_a < step_b)
);

-- Transducer: passive probe measuring throughput and turnaround.
CREATE TABLE transducer (
    component_id VARCHAR(5)  PRIMARY KEY
        REFERENCES component (component_id) ON DELETE CASCADE,
    scope        VARCHAR(10) NOT NULL CHECK (scope IN ('factory', 'segment'))
);

-- ---------------------------------------------------------------------
-- Weak entity: Simulation Observation
-- Identified by its two owners (Gives -> Component, During -> Experiment)
-- plus the partial key seq_no. seq_no is the row number in the CSV and is
-- the same global step for every component of an experiment; the
-- simulation time cannot be the key because zero-time steps repeat it.
-- ---------------------------------------------------------------------
CREATE TABLE simulation_observation (
    experiment_id   VARCHAR(20)      REFERENCES experiment (experiment_id) ON DELETE CASCADE,
    component_id    VARCHAR(5)       REFERENCES component (component_id)   ON DELETE CASCADE,
    seq_no          INTEGER          CHECK (seq_no >= 0),
    simulation_time DOUBLE PRECISION CHECK (simulation_time >= 0),  -- NULL for the initial state
    phase           VARCHAR(20)      NOT NULL,
    sigma           DOUBLE PRECISION CHECK (sigma >= 0),            -- 'Infinity' = passive until an input arrives
    t_last          DOUBLE PRECISION,
    t_next          DOUBLE PRECISION,
    PRIMARY KEY (experiment_id, component_id, seq_no)
);

-- Subtype-specific measures, 1:1 with simulation_observation.
-- Split out so the observation table is not a sparse "one table + nulls".
CREATE TABLE machine_observation (
    experiment_id     VARCHAR(20),
    component_id      VARCHAR(5) REFERENCES machine (component_id) ON DELETE CASCADE,
    seq_no            INTEGER,
    load_time         DOUBLE PRECISION CHECK (load_time >= 0),
    unload_time       DOUBLE PRECISION CHECK (unload_time >= 0),
    transport_time    DOUBLE PRECISION CHECK (transport_time >= 0),
    setup_time        DOUBLE PRECISION CHECK (setup_time >= 0),   -- Lithography machines only
    processing_time_a DOUBLE PRECISION CHECK (processing_time_a >= 0),
    processing_time_b DOUBLE PRECISION CHECK (processing_time_b >= 0),
    step_a_count      INTEGER          CHECK (step_a_count >= 0),
    step_b_count      INTEGER          CHECK (step_b_count >= 0),
    machine_ready     SMALLINT         NOT NULL CHECK (machine_ready IN (0, 1)),  -- 1 = signalled ready for work
    wafer_in          VARCHAR(60),     -- wafer lot arriving at this step, e.g. 'Pb2 Pb1 Pb0'
    wafer_out         VARCHAR(60),     -- wafer lot leaving at this step
    PRIMARY KEY (experiment_id, component_id, seq_no),
    FOREIGN KEY (experiment_id, component_id, seq_no)
        REFERENCES simulation_observation ON DELETE CASCADE
);

CREATE TABLE coordinator_observation (
    experiment_id VARCHAR(20),
    component_id  VARCHAR(5) REFERENCES coordinator (component_id) ON DELETE CASCADE,
    seq_no        INTEGER,
    queue_a       INTEGER NOT NULL CHECK (queue_a >= 0),   -- wafers waiting for step_a
    queue_b       INTEGER NOT NULL CHECK (queue_b >= 0),   -- wafers waiting for step_b
    PRIMARY KEY (experiment_id, component_id, seq_no),
    FOREIGN KEY (experiment_id, component_id, seq_no)
        REFERENCES simulation_observation ON DELETE CASCADE
);

-- ---------------------------------------------------------------------
-- Ternary relationship Measures (Transducer, Machine, Experiment):
-- the final throughput and turnaround a transducer reports for a machine
-- at the end of its observation window.
-- ---------------------------------------------------------------------
CREATE TABLE transducer_measurement (
    experiment_id VARCHAR(20)      REFERENCES experiment (experiment_id) ON DELETE CASCADE,
    transducer_id VARCHAR(5)       REFERENCES transducer (component_id)  ON DELETE CASCADE,
    machine_id    VARCHAR(5)       REFERENCES machine (component_id)     ON DELETE CASCADE,
    throughput    DOUBLE PRECISION NOT NULL CHECK (throughput >= 0),
    turnaround    DOUBLE PRECISION NOT NULL CHECK (turnaround >= 0),
    PRIMARY KEY (experiment_id, transducer_id, machine_id)
);

-- ---------------------------------------------------------------------
-- Part of (Component N:1 Segment) as named in the midterm ER diagram.
-- Stored once as component.segment_name; exposed under its ER name here
-- so the relationship is queryable without duplicating the data.
-- ---------------------------------------------------------------------
CREATE VIEW part_of AS
SELECT component_id, segment_name
FROM component
WHERE segment_name IS NOT NULL;
