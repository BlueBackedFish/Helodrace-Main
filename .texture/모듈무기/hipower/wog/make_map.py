"""Hand map for the Hi-Power, from wog_auto.py init (draft.json)."""
import json,sys,os
W=os.path.dirname(os.path.abspath(__file__))
d=json.load(open(W+'/draft.json',encoding='utf-8'))
g='g_hipower_'
d['map']={
 g+'barrel':['barrel'],
 g+'chamber_round':['bullet_1','case_1'],
 g+'follower':['follower','magazine_spring','magazine_spring1','magazine_lock_plate'],
 g+'magazine_rounds':['case_%d'%i for i in range(2,14)],
 g+'magazine':['magazine','magazine_floorplate'],
 g+'grips':['left_grip','left_grip_screw','right_grip','right_grip_screw'],
 g+'hammer':['hammer'],
 g+'hammer_spring':['hammer_strut','hammer_strut_pin','mainspring','mainspring_nut','mainspring_support_pin'],
 g+'receiver':['frame','ejector','magazine_latch','magazine_latch_spring','magazine_latch_spring_guide'],
 g+'safety':['left_safety_lever','right_safety_lever','right_safety_lever_pin','safety_lever_retain_pin','safey_lever_retain_spring'],
 g+'slide':['slide','rear_sight','front_sight','extractor','extractor_pin','extractor_spring'],
 g+'slide_inner':['firing_pin','firing_pin_spring','firing_pin_retaining_plate','sear_lever','sear_lever_pin','sear_lever_spring'],
 g+'slide_stop':['slide_stop'],
 g+'recoil_guide':['recoil_spring_guide','ball_1','ball_2','spring'],
 g+'recoil_spring':['recoil_spring'],
 g+'trigger':['trigger','trigger_lever','magazine_safety','magazine_safety_pin','magazine_safety_spring'],
 g+'trigger_group':['sear','sear_pin','sear_spring','sear_spring_with_button','trigger_pin','trigger_spring','trigger_spring1','trigger_spring_pin'],
 g+'receiver_inner':[], g+'barrel_inner':[],
}
d.setdefault('exclude_exact',[]); d['exclude_exact']=sorted(set(d['exclude_exact'])|{'_trigger_assembly'})
d['pivots']={'hammer':'sear_pin'}
json.dump(d,open(W+'/map.json','w',encoding='utf-8'),indent=1)
d['units_cm']=round(1/1.105,4)
d['hand_slices']={'slide':[0.17,0.17]}
d['hand_levels']={'right_grip':3,'left_grip':1,'slide':4,'frame':3,'barrel':3,'hammer':2,'trigger':4}
t=d['trace']
t['parts']={
 g+'grips':{'material':'wood','objects':{'right_grip_screw':'metal','left_grip_screw':'metal'}},
 g+'slide_inner':{'round_columns':['firing_pin_spring'],'cylinder':['firing_pin']},
 g+'magazine_rounds':{'material':'brass','cylinder':True},
 g+'chamber_round':{'material':'brass','objects':{'bullet_1':'copper'},'cylinder':True},
 g+'follower':{'round_columns':['magazine_spring','magazine_spring1']},
 g+'recoil_spring':{'round_columns':['recoil_spring']},
 g+'recoil_guide':{'cylinder':['recoil_spring_guide'],'round_columns':['spring']},
 g+'hammer_spring':{'round_columns':['mainspring']},
 g+'barrel':{'cylinder':['barrel']},
}
d['pivots']={}
json.dump(d,open(W+'/map.json','w',encoding='utf-8'),indent=1)
d['auto']['hand']=[
 'units_cm 0.905: the model is a tenth smaller than the gun (17.8 / 19.7 cm long, 11.5 / 12.7 cm high, case 1.70 / 1.92 cm)',
 'groups as on the M1911: slide with its sights and extractor, slide_inner far wall and firing pin, hammer apart from its strut and mainspring, chambered round apart',
 'hand_slices slide [0.17, 0.17]: near wall with the ejection port, far wall behind the barrel',
 'hand_levels grips 3 / 1: the walnut tone of the M1911 grips',
]
json.dump(d,open(W+'/map.json','w',encoding='utf-8'),indent=1)
