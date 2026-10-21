import os
import glob
import pandas as pd

# Create clean destination directory
os.makedirs('data/clean', dx_ok=True) # or exist_ok=True

#create list as storage buckets
experiment_data = []
simulation_obs_data = []
machine_obs_data = []
coordinator_obs_data = []

# Loop through all experiment folders inside Two-Stage Dataset
exp_folders = glob.glob('Two-Stage Dataset/*/')

for exp_folder in exp_folders:
    exp_id = os.path.basename(os.path.normpath(exp_folder))
    
    # Parse experiment parameters from folder name (e.g., '0-6-0-235')
    parts = exp_id.split('-')
    if len(parts) == 4:
        pa, pb, tw, lines = map(int, parts)
        experiment_data.append({
            'experiment_id': exp_id,
            'pa_count': pa,
            'pb_count': pb,
            'tw_count': tw,
            'num_lines': lines
        })

    # Loop through the 18 component CSVs inside this experiment folder
    csv_files = glob.glob(os.path.join(exp_folder, '*.csv'))
    for file in csv_files:
        filename = os.path.basename(file)
        comp_id = os.path.splitext(filename)[0]
        
        df = pd.read_csv(file)
        df['experiment_id'] = exp_id
        df['component_id'] = comp_id
        
        # Categorize into the right observation table based on component type
        if comp_id.startswith(('a', 'b', 'c', 'd', 'e', 'f', 'g')):
            machine_obs_data.append(df)
        elif comp_id.startswith('ab') or comp_id.startswith('cd') or comp_id.startswith('ee'):
            coordinator_obs_data.append(df)
        
        simulation_obs_data.append(df)

# Save master clean CSVs
pd.DataFrame(experiment_data).to_csv('data/clean/experiment.csv', index=False)

if simulation_obs_data:
    pd.concat(simulation_obs_data, ignore_index=True).to_csv('data/clean/simulation_observation.csv', index=False)
if machine_obs_data:
    pd.concat(machine_obs_data, ignore_index=True).to_csv('data/clean/machine_observation.csv', index=False)
if coordinator_obs_data:
    pd.concat(coordinator_obs_data, ignore_index=True).to_csv('data/clean/coordinator_observation.csv', index=False)

print("Master clean CSV files generated successfully in data/clean/")