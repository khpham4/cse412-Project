-- =====================================================================
-- Reference data: the factory layout (same in every experiment).
-- Source: dataset description (Sarjoughian) and the CSV file names.
--   Diffusion    : machines A, B   (steps 1, 5)  coordinator ab  transducer trd
--   Implantation : machines C, D   (steps 2, 4)  coordinator cd  transducer tri
--   Lithography  : machines E, F, G (steps 3, 6) coordinator ee  transducer trl
-- Stage-1 Lithography has three machines (E, F, G); stage 2 only E.
-- =====================================================================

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
