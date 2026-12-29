"""Which doors open on each vehicle, and how its hull pictures are made. Angles in degrees; a positive turn about z is to port."""
A = 88                                                       # how far a cab door swings: nearly square to the hull, as a shield for whoever stands behind it


def sides(name, node, hinge):
    """The same door on both sides: hinge 1 at its front edge, -1 at its rear edge."""
    return {f'{name}Right': [(f'{node}_r', 'z', A * hinge)], f'{name}Left': [(f'{node}_l', 'z', -A * hinge)]}


SMALL = r'(?P<hull>\w+?)_(?P<view>north|east|south|west)\.png'
VEHICLES = {
    # args: of its sprite_render.py; hulls: layer there -> game picture; size: px of the game picture; line: outline px at 1024;
    # soft: shrunk in linear light, or with Lanczos as its sprite_compose.py does; room: how much larger the canvas of a door layer is than the hull's;
    # flat: doors that lie on the ground when open, under people's feet instead of in front of them
    'HMMWV': dict(source='HMMWVLowPoly', args=('{out}', 'tan', 'm1151_m2'), picture=r'(?P<hull>\w+)_tan_(?P<view>north|east|south|west)\.png', hulls={'m1151': 'm1151'},
                  size=640, line=10, doors={**sides('front', 'door_front', 1), **sides('rear', 'door_back', 1)}),
    'JLTV': dict(source='JLTVLowPoly', args=('{out}', 'tan', 'hgc', 'rws', 'gp'), picture=r'(?P<hull>\w+)_tan_(?P<view>north|east|south|west)_body\.png',
                 hulls={'hgc': 'vehicle', 'rws': 'crows', 'gp': 'hatch'}, size=720, line=10, doors={**sides('front', 'door_front', 1), **sides('rear', 'door_back', -1)}),
    'MATV': dict(source='MATVLowPoly', args=('{out}', 'tan'), picture=r'(?P<hull>\w+)_tan_(?P<view>north|east|south|west)\.png', hulls={'hull_full': 'vehicle', 'hull_crows': 'crows'},
                 size=720, line=10, doors={**sides('front', 'door_front', 1), **sides('rear', 'door_back', -1)}),
    'BearCatG3': dict(source='BearCatG3LowPoly', args=('{out}', 'black', 'police'), picture=r'(?P<hull>\w+)_black_(?P<view>north|east|south|west)_body\.png', hulls={'police': 'vehicle'},
                      size=704, line=10, room=1.3, doors={**sides('front', 'door_front', 1), **sides('side', 'door_side', 1), 'back': [('door_back_r', 'z', A), ('door_back_l', 'z', -A)]}),
    'M142': dict(source='M142HIMARSLowPoly', args=('{folder}/model/himars.glb', '{out}'), picture=SMALL, hulls={'hull': 'hull'}, size=928, line=8, soft=False, doors=sides('cab', 'door', 1)),
    'M270': dict(source='M270MLRSLowPoly', args=('{folder}/model/m270.glb', '{out}'), picture=SMALL, hulls={'hull': 'hull'}, size=896, line=8, soft=False, doors=sides('cab', 'door', 1)),
    'M113A3': dict(source='M113A3LowPoly', args=('{folder}/model/m113a3.glb', '{out}'), picture=SMALL, hulls={'hull': 'vehicle'}, size=1024, line=8, soft=False, room=1.3, flat=('ramp',), doors={'ramp': [('ramp', 'x', 95)]}),
}
