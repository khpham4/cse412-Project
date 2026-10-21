import os
import glob
import pandas as pd

# Create clean destination directory
os.makedirs('data/clean', exist_ok=True)

experiment_data = []
simulation_obs_data = []
machine_obs_data = []
coordinator_obs_data = []

# Automatically search for experiment folders by their 4-part naming pattern (e.g., 0-6-0-235)
exp_folders = []
for root, dirs, files in os.walk('.'):
    for d in dirs:
            parts = d.split('-')
            if len(parts) == 4 and all(p.isdigit() for p in parts):
                exp_folders.append(os.path.join(root, d))

print(f"Found {len(exp_folders)} experiment folders!")

for exp_folder in exp_folders:
    exp_id = os.path.basename(os.path.normpath(exp_folder))
    
    # Parse experiment parameters from folder name
    parts = list(map(int, exp_id.split('-')))
    experiment_data.append({
        'experiment_id': exp_id,
        'pa_count': parts[0],
        'pb_count': parts[1],
        'tw_count': parts[2],
        'num_lines': parts[3]
    })

    # Loop through the component CSVs inside this experiment folder
    csv_files = glob.glob(os.path.join(exp_folder, '*.csv'))
    for file in csv_files:
        filename = os.path.basename(file)
        comp_id = os.path.splitext(filename)[0]
        
        df = pd.read_csv(file)
        df['experiment_id'] = exp_id
        df['component_id'] = comp_id
        
        if comp_id.startswith(('ab', 'cd', 'ee')):
            coordinator_obs_data.append(df)
        else:
            machine_obs_data.append(df)
            
        simulation_obs_data.append(df)

# Save master clean CSVs
pd.DataFrame(experiment_data).to_csv('data/clean/experiment.csv', index=False)

if simulation_obs_data:
    pd.concat(simulation_obs_data, ignore_index=True).to_csv('data/clean/simulation_observation.csv', index=False)
if machine_obs_data:
    pd.concat(machine_obs_data, ignore_index=True).to_csv('data/clean/machine_observation.csv', index=False)
if coordinator_obs_data:
    pd.concat(coordinator_obs_data, ignore_index=True).to_csv('data/clean/coordinator_observation.csv', index=False)

print("Master clean CSV files generated successfully in data/clean/ with data!")