"""Parts of the M142 HIMARS (../M142HIMARSLowPoly/parts.py, only read), so that both launchers carry the same pods and the same fittings."""
import importlib.util, os
P_ = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'M142HIMARSLowPoly', 'parts.py')
spec = importlib.util.spec_from_file_location('himars_parts', P_); H = importlib.util.module_from_spec(spec); spec.loader.exec_module(H)      # it finds the copy of geom.py in this folder
BY = {q['name']: q for q in H.PARTS}; USED = []


def get(name, d=(0, 0, 0)):
    USED.append(name) if name not in USED else None
    return BY[name]['mesh'].copy().move(d), BY[name]['tone']


def pod(d):
    """Every part of the launch pod, moved by d: [(name, mesh, tone)]."""
    return [(q['name'], *get(q['name'], d)) for q in H.PARTS if q['node'] == 'pod']
