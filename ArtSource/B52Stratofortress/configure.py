"""Finalize the inspected B-52 intake without modifying the supplied source."""
from pathlib import Path
import json

ROOT = Path(__file__).resolve().parent
def read(path):
    return json.loads(path.read_text(encoding='utf-8'))
def write(path, data):
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2)+'\n', encoding='utf-8')

profile = read(ROOT/'vehicle.json')
profile['axes'].update(confirmed=True)
profile['variant_notes'] = 'Supplied B-52H, source retracted gear and neutral controls; no blueprint supplied.'
profile['render_pipeline'] = 'build.py then package.py; exact top aircraft renderer, not ground-vehicle TAN renderer'
for part in profile['parts']:
    name = part['label']
    role = 'body'
    if name.startswith(('flap', 'elevator', 'aileron_interceptor')) or name == 'rudder': role = 'control'
    if name.startswith(('prop01_', 'radiator')): role = 'engine_inside'
    if name.startswith('wheel'): role = 'rubber'
    if name.startswith('gear'): role = 'mechanism'
    if name.startswith(('seat_', 'interior', 'bomb_', 'hatch')): role = 'interior'
    hidden = None
    if name.startswith(('jet_flame', 'flare', 'optic1_', 'optic2_', 'prop02_', 'prop03_')):
        hidden = 'Source effect/billboard, retained in hidden archive; physical fan meshes remain.'
    if name.startswith('b_52h_pylon_'):
        hidden = 'Overlapping alternative weapon pylons; clean aircraft export, all options archived.'
    if name == 'gun1_cover':
        hidden = 'Detached source cover laid out about 28 m outside the airframe; original position archived.'
    part.update(role=role, mode='flat', layer='hull', confirmed=True)
    if hidden: part['archive_reason'] = hidden
write(ROOT/'vehicle.json', profile)
style = dict(source_sha256=profile['sources']['obj']['sha256'], master_resolution=4096,
    outline_pixels=12, transparent_margin_pixels=20,
    nominal_wingspan_m=56.4, nominal_length_m=48.5,
    reference_url='https://www.afgsc.af.mil/About/Fact-Sheets/Article/630716/b-52-stratofortress/',
    palette=dict(body=[160,169,174], wing=[145,155,162], control=[127,139,148],
        vertical_tail=[183,191,196], horizontal_tail=[132,143,151], radome=[110,120,127], glass=[53,78,88],
        engine=[141,152,160], engine_lip=[176,184,188], engine_inside=[65,75,82],
        exhaust=[91,103,112], mechanism=[103,114,122], rubber=[54,61,66],
        interior=[85,95,103], joint=[88,101,110]),
    paint='Constant RGB emission on whole source components; flat fuselage/nacelles, darker wings/horizontal tail, brighter vertical tail',
    joint_diameter_m=dict(fuselage=.0525,other=.035),
    source_geometry='All source groups and UVs retained; archive_reason controls visibility only')
write(ROOT/'style.json', style)
# Contiguous face ranges retain the stable source mapping without repeating 868k integers.
inventory = read(ROOT/'inventory.json')
for group in inventory['groups']:
    if 'faces' not in group: continue
    ids = group.pop('faces'); ranges=[]
    for n in ids:
        if ranges and n == ranges[-1][1]+1: ranges[-1][1]=n
        else: ranges.append([n,n])
    group['source_face_ranges_inclusive'] = ranges
write(ROOT/'inventory.json', inventory)
print('Configured', len(profile['parts']), 'inspected source groups')
