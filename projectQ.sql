------------------------------------------ PART 1------------------------------------------------------
CREATE TABLE experiment (
    experiment_id      VARCHAR(20)      PRIMARY KEY,
    pa_count           INTEGER          NOT NULL CHECK (pa_count >= 0),
    pb_count           INTEGER          NOT NULL CHECK (pb_count >= 0),
    tw_count           INTEGER          NOT NULL CHECK (tw_count >= 0),
    num_lines          INTEGER          NOT NULL CHECK (num_lines > 0),
    CHECK (pa_count + pb_count + tw_count > 0)
);


CREATE TABLE simulation_observation (
    simulation_time DOUBLE PRECISION CHECK (simulation_time >= 0),  -- NULL for the initial state
	experiment_id     VARCHAR(20) REFERENCES experiment(experiment_id),
    component_id	VARCHAR(5)		NOT NULL,
	seq_no          INTEGER			NOT NULL,
	phase           VARCHAR(20)      NOT NULL,
    sigma           DOUBLE PRECISION CHECK (sigma >= 0),            
    loadTime          DOUBLE PRECISION,
    unloadTime          DOUBLE PRECISION,
	processingTime1		DOUBLE PRECISION,
	transportTime		DOUBLE PRECISION,
	processingTime5		DOUBLE PRECISION,
    PRIMARY KEY (simulation_time, experiment_id, component_id, seq_no)
);


CREATE TABLE segment (
    segment_name VARCHAR(20) PRIMARY KEY
        CHECK (segment_name IN ('Diffusion', 'Implantation', 'Lithography'))
);


CREATE TABLE component (
    component_id   VARCHAR(5)  PRIMARY KEY,
    component_type VARCHAR(12) NOT NULL,
	stage_no		SMALLINT,
	segment_name VARCHAR(12)
);

CREATE TABLE part_of (
    component_id   VARCHAR(5)  PRIMARY KEY
		REFERENCES component(component_id),
    segment_name VARCHAR(20) NOT NULL REFERENCES segment(segment_name)
);

CREATE TABLE machine (
    component_id VARCHAR(5) PRIMARY KEY
        REFERENCES component (component_id) ON DELETE CASCADE,
    machine_code CHAR(1)    NOT NULL CHECK (machine_code BETWEEN 'A' AND 'G'),
	step_a       SMALLINT   NOT NULL CHECK (step_a BETWEEN 1 AND 6),
    step_b       SMALLINT   NOT NULL CHECK (step_b BETWEEN 1 AND 6),
    CHECK (step_a < step_b)
);

CREATE TABLE machine_observation (
    simulation_time     DOUBLE PRECISION CHECK (simulation_time >= 0),
    experiment_id       VARCHAR(20) REFERENCES experiment(experiment_id) ON DELETE CASCADE,
    component_id        VARCHAR(5)  REFERENCES machine(component_id) ON DELETE CASCADE,
    seq_no              INTEGER          NOT NULL,
	machine_ready       INTEGER     CHECK (machine_ready IN (0, 1)),
    d_in                DOUBLE PRECISION,
    l_6_out             DOUBLE PRECISION,
    i_2_out             DOUBLE PRECISION,
    PRIMARY KEY (simulation_time, experiment_id, component_id, seq_no)
);

CREATE TABLE coordinator (
    component_id VARCHAR(5) PRIMARY KEY
        REFERENCES component (component_id) ON DELETE CASCADE,
    step_a       SMALLINT   NOT NULL CHECK (step_a BETWEEN 1 AND 6),
    step_b       SMALLINT   NOT NULL CHECK (step_b BETWEEN 1 AND 6),
    CHECK (step_a < step_b)	
);

CREATE TABLE coordinator_observation (
    simulation_time   DOUBLE PRECISION CHECK (simulation_time >= 0),
    experiment_id     VARCHAR(20) REFERENCES experiment(experiment_id) ON DELETE CASCADE,
    component_id      VARCHAR(5)  REFERENCES coordinator(component_id) ON DELETE CASCADE,
    seq_no			  INTEGER	  NOT NULL,
	phase             VARCHAR(20) NOT NULL,
    sigma             DOUBLE PRECISION CHECK (sigma >= 0),
    PRIMARY KEY (simulation_time, experiment_id, component_id, seq_no)
);

CREATE TABLE transducer (
    component_id VARCHAR(5)  PRIMARY KEY
        REFERENCES component (component_id) ON DELETE CASCADE,
    scope        VARCHAR(10) NOT NULL CHECK (scope IN ('factory', 'segment'))
);


CREATE TABLE transducer_measurement (
    experiment_id VARCHAR(20)      REFERENCES experiment (experiment_id) ON DELETE CASCADE,
    transducer_id VARCHAR(5)       REFERENCES transducer (component_id)  ON DELETE CASCADE,
    machine_id    VARCHAR(5)       REFERENCES machine (component_id)     ON DELETE CASCADE,
    throughput    DOUBLE PRECISION NOT NULL CHECK (throughput >= 0),
    turnaround    DOUBLE PRECISION NOT NULL CHECK (turnaround >= 0),
    PRIMARY KEY (experiment_id, transducer_id, machine_id)
);

--------------------------------------------PART 2 ------------------------------------------------------

--LOAD THE SIMULATION DATA WITH COPY
COPY experiment              
FROM 'C:\Users\kimba\Desktop\cse412-Project-Queries\out\experiment.csv' 
WITH (FORMAT csv, HEADER true);

COPY simulation_observation  
FROM 'C:\Users\kimba\Desktop\cse412-Project-Queries\out\simulation_observation.csv'  
WITH (FORMAT csv, HEADER true);

COPY machine_observation     
FROM 'C:\Users\kimba\Desktop\cse412-Project-Queries\out\machine_observation.csv'     
WITH (FORMAT csv, HEADER true);

COPY coordinator_observation 
FROM 'C:\Users\kimba\Desktop\cse412-Project-Queries\out\coordinator_observation.csv' 
WITH (FORMAT csv, HEADER true);

COPY transducer_measurement  
FROM 'C:\Users\kimba\Desktop\cse412-Project-Queries\out\transducer_measurement.csv'  
WITH (FORMAT csv, HEADER true);

ANALYZE;

	INSERT INTO segment (segment_name) VALUES
	    ('Diffusion'),
	    ('Implantation'),
	    ('Lithography');
	
	INSERT INTO component (component_id, component_type, stage_no, segment_name) VALUES
	    -- machines
	    ('a1', 'machine', 1, 'Diffusion'),    ('a2', 'machine', 2, 'Diffusion'),
	    ('b1', 'machine', 1, 'Diffusion'),    ('b2', 'machine', 2, 'Diffusion'),
	    ('c1', 'machine', 1, 'Implantation'), ('c2', 'machine', 2, 'Implantation'),
	    ('d1', 'machine', 1, 'Implantation'), ('d2', 'machine', 2, 'Implantation'),
	    ('e1', 'machine', 1, 'Lithography'),  ('e2', 'machine', 2, 'Lithography'),
	    ('f1', 'machine', 1, 'Lithography'),  ('g1', 'machine', 1, 'Lithography'),
	    -- coordinators
	    ('ab1', 'coordinator', 1, 'Diffusion'),    ('ab2', 'coordinator', 2, 'Diffusion'),
	    ('cd1', 'coordinator', 1, 'Implantation'), ('cd2', 'coordinator', 2, 'Implantation'),
	    ('ee1', 'coordinator', 1, 'Lithography'),  ('ee2', 'coordinator', 2, 'Lithography'),
	    -- transducers ('tr' observes the whole factory, so it has no stage or segment)
	    ('tr',   'transducer', NULL, NULL),
	    ('trd1', 'transducer', 1, 'Diffusion'),    ('trd2', 'transducer', 2, 'Diffusion'),
	    ('tri1', 'transducer', 1, 'Implantation'), ('tri2', 'transducer', 2, 'Implantation'),
	    ('trl1', 'transducer', 1, 'Lithography'),  ('trl2', 'transducer', 2, 'Lithography');
	
	INSERT INTO machine (component_id, machine_code, step_a, step_b) VALUES
	    ('a1', 'A', 1, 5), ('a2', 'A', 1, 5),
	    ('b1', 'B', 1, 5), ('b2', 'B', 1, 5),
	    ('c1', 'C', 2, 4), ('c2', 'C', 2, 4),
	    ('d1', 'D', 2, 4), ('d2', 'D', 2, 4),
	    ('e1', 'E', 3, 6), ('e2', 'E', 3, 6),
	    ('f1', 'F', 3, 6), ('g1', 'G', 3, 6);
	
	INSERT INTO coordinator (component_id, step_a, step_b) VALUES
	    ('ab1', 1, 5), ('ab2', 1, 5),
	    ('cd1', 2, 4), ('cd2', 2, 4),
	    ('ee1', 3, 6), ('ee2', 3, 6);


	INSERT INTO transducer (component_id, scope) VALUES
    ('tr',   'factory'),
    ('trd1', 'segment'), ('trd2', 'segment'),
    ('tri1', 'segment'), ('tri2', 'segment'),
    ('trl1', 'segment'), ('trl2', 'segment');


-------------------------------------------------PART 3------------------------------------------------
--select * from experiment;
--select * from simulation_observation;
--select * from machine_observation;
--select * from coordinator_observation;
--select * from transducer_measurement;

-- insert
insert into experiment(experiment_id, pa_count, pb_count, tw_count, num_lines)
VALUES ('3-3-3-999', 3, 3, 3, 999)

insert into simulation_observation (simulation_time, experiment_id, component_id,
seq_no, phase, sigma, loadTime, unloadTime, processingTime1, transportTime,
processingTime5)
VALUES (0,'3-3-3-999', 'a1', 1, 'idle', 'inf', 0, 0, 0, 0, 0)
-- update
update simulation_observation
set loadTime = 3
where experiment_id = '3-3-3-999';
select * from simulation_observation where experiment_id = '3-3-3-999';

-- delete
delete from simulation_observation where experiment_id = '3-3-3-999';
delete from experiment where experiment_id = '3-3-3-999';
select * from simulation_observation where experiment_id = '3-3-3-999';
select * from experiment where experiment_id = '3-3-3-999';

-- Which machines have been idle the most?
with total_stats as (
	select so.experiment_id, m.machine_code, COUNT(*) total_steps,
	sum(case when so.phase = 'idle' THEN 1 ELSE 0 END) as idle_count
	from simulation_observation so
	join machine m on m.component_id = so.component_id
	group by so.experiment_id, m.machine_code
)
select experiment_id, machine_code, 
ROUND((idle_count::numeric / total_steps) * 100, 2) as idle_percentage
from total_stats
order by idle_percentage desc;

-- At which processing stage are the largest number of machines idle?
with total_stats as (
	select so.experiment_id, c.segment_name, c.stage_no as processing_stage, 
	COUNT(*) as total_count, 
	sum(case when so.phase = 'idle' THEN 1 ELSE 0 END) as idle_count
	from simulation_observation so
	join component c on c.component_id = so.component_id
	group by so.experiment_id,  c.segment_name, c.stage_no
)
select experiment_id, segment_name, processing_stage,
ROUND((idle_count::numeric / total_count) * 100, 2) as idle_percentage
from total_stats
order by idle_percentage desc;

-- Which machines have the lowest throughput across experiments?
select m.machine_code, tm.machine_id, 
ROUND(AVG(tm.throughput):: numeric, 4) as avg_throughput,
ROUND(MIN(tm.throughput):: numeric, 4) as min_throughput
from transducer_measurement tm
join machine m on m.component_id = tm.machine_id
group by m.machine_code, tm.machine_id
order by avg_throughput asc;
