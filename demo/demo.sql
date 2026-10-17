-- =====================================================================
-- Midterm demo walkthrough. Data is loaded beforehand (scripts/setup_db.sh).
-- Run from the repository root:   psql minifab -f demo/demo.sql
-- or inside psql:                 \i demo/demo.sql
-- Each section waits for Enter so you can talk through it.
-- =====================================================================
\set ON_ERROR_STOP off
\pset null '(null)'
\pset linestyle unicode
\pset border 2

\echo '\n================ 1. ER-to-relational: the tables ================'
\dt
\d simulation_observation
\prompt 'Press Enter to continue...' _

\echo '\n================ 2. Data loaded: SELECT * FROM each table ================'
SELECT * FROM segment;
SELECT * FROM experiment ORDER BY pa_count + pb_count + tw_count;
SELECT * FROM component ORDER BY component_type, component_id;
SELECT * FROM machine;
SELECT * FROM coordinator;
SELECT * FROM transducer;
\prompt 'Press Enter to continue...' _
SELECT * FROM simulation_observation  LIMIT 10;
SELECT * FROM machine_observation     LIMIT 10;
SELECT * FROM coordinator_observation LIMIT 10;
SELECT * FROM transducer_measurement  LIMIT 10;
\ir ../db/04_validate.sql
\prompt 'Press Enter to continue...' _

\echo '\n================ 3. Data types ================'
\d experiment
\d machine_observation
\echo 'sigma = Infinity is stored natively by DOUBLE PRECISION (a component waiting for input):'
SELECT experiment_id, component_id, seq_no, phase, sigma
FROM simulation_observation
WHERE sigma = 'Infinity' AND component_id = 'a1'
LIMIT 5;
\prompt 'Press Enter to continue...' _

\echo '\n================ 4. INSERT / UPDATE / DELETE ================'
\ir ../queries/insert_update_delete.sql
\prompt 'Press Enter to continue...' _

\echo '\n================ 5. Selection queries ================'
\echo '--- Q1. Which machines have been idle the most?'
\ir ../queries/q1_idle_most.sql
\prompt 'Press Enter to continue...' _
\echo '--- Q5. At which processing stage are the largest number of machines idle?'
\ir ../queries/q5_idle_by_segment.sql
