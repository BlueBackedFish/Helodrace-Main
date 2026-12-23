"""Encodes a condition capture as a captioned real-time video: encode_video.py <evidence folder> <output.mp4>"""
import pathlib
import subprocess
import sys

TITLES = {
    "FeverMild": "독감 경증 (0.3)", "FeverSevere": "독감 중증 (0.7)", "FeverExtreme": "독감 위독 (0.9)",
    "Scaria": "스카리아 (평상시)", "ScariaRage": "스카리아 (광폭화)",
    "SleepingSicknessMild": "수면병 경증 (0.3)", "SleepingSicknessSevere": "수면병 중증 (0.7)",
    "SleepingSicknessExtreme": "수면병 위독 (0.9)",
    "BTXRelief": "BTX 복용 직후", "BTXCraving": "BTX 갈망 (욕구 0.35)", "BTXDeficiencyMinor": "BTX 결핍 경미",
    "BTXDeficiencySevere": "BTX 결핍", "BTXDeficiencyCritical": "BTX 결핍 위독",
    "StimulantOnset": "각성제 상승 (데속신)", "DesoxynPeak": "데속신 절정", "StimulantPeak": "벤제드린 절정",
    "ModafinilPeak": "모다피닐 절정", "StimulantComedown": "각성제 하강 (데속신)",
    "StimulantCrashHard": "데속신 크래시", "StimulantCrashLight": "모다피닐 크래시",
    "Rig": "시추기 정비", "Repair": "수리", "Refuel": "연료 보급", "Sledgehammer": "큰 망치 돌파",
    "PowerCutter": "동력 절단기", "Disarm": "불발탄 해체", "SledgehammerIll": "큰 망치 돌파 (독감 경증)",
    "GunCrew": "기관총 사수", "CrewAssembly": "박격포 해체", "FineAssembly": "연구 문서 분석", "Watching": "관측 (잡 동작만 재현)",
    "StomachAche": "식중독", "HypothermiaMild": "저체온 경증", "HypothermiaSevere": "저체온 중증",
    "HeatstrokeMild": "열사병 경증", "HeatstrokeSevere": "열사병 중증", "Weakness": "출혈 중등도", "WeaknessSevere": "출혈 중증",
    "TearGasMild": "CS 가스 경증", "TearGasSevere": "CS 가스 중증", "LungGas": "질식 가스", "AmberOilEarly": "앰버 오일 초기 (동공 축소)",
    "AmberOilTwitching": "앰버 오일 경련", "SensoryMechanites": "감각 기계충",
    "BothFeverStimulant": "겹침 - 독감 중증 + 데속신", "BothCoughKetamine": "겹침 - 폐병 + 케타민", "BothColdDeficiency": "겹침 - 저체온 + BTX 결핍",
    "DogChew": "개껌", "Tipsy": "취기", "Drunk": "만취", "Hangover": "숙취", "Smokeleaf": "스모크리프", "VanillaStimulant": "고주스",
    "Withdrawal": "알코올 금단", "BlancasWithdrawal": "코카인 금단", "StimulantRecovery": "각성제 회복", "StimulantOverdose": "각성제 과다 축적",
    "Sedative": "소나타", "SedativeStrong": "레스토릴",
    "Cough": "폐병 기침", "Chill": "고열 오한", "NodOff": "수면병 꾸벅거림", "Deficiency": "BTX 결핍 위독",
    "FentanylNod": "펜타닐", "KetamineSway": "케타민", "KetamineHands": "케타민 (총을 든 상태)",
    "CoughHands": "기침 (총을 든 상태)", "CoughAimed": "기침 (조준 중에는 멈춤)", "Stagger": "BTX 결핍 걷기 (위 건강함, 아래 결핍)",
    "Opiate": "모르핀", "Fentanyl": "펜타닐", "Ketamine": "케타민",
}
COLUMNS = ["건강함 (비교용)", "정면", "동쪽", "뒷면", "서쪽"]

evidence, output = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2]).resolve()
FONT = "fontfile='C\\:/Windows/Fonts/malgunbd.ttf':fontcolor=white:box=1:boxcolor=black@0.55:boxborderw=12"
filters = []
standing = -1
WITHOUT_COLUMNS = {"Stagger", "Rig", "Repair", "Refuel", "Sledgehammer", "PowerCutter", "Disarm", "SledgehammerIll",
                   "GunCrew", "CrewAssembly", "FineAssembly", "Watching"}
for line in (evidence / "scenes.txt").read_text(encoding="utf-8").split():
    name, start, count = line.split("|")
    last = int(start) + int(count) - 1
    if name not in WITHOUT_COLUMNS:
        standing = last
    filters.append(f"drawtext={FONT}:text='{TITLES[name]}':fontsize=52:x=(w-tw)/2:y=50:enable='between(n,{start},{last})'")
for i, label in enumerate(COLUMNS):
    # One map cell is 1080 / 3.1 pixels wide.
    filters.append(f"drawtext={FONT}:text='{label}':fontsize=30:x={960 + (i - 2) * 1080 / 3.1:.0f}-tw/2:y=960:enable='lte(n,{standing})'")
# One frame per two ticks is 30 fps at normal game speed.
subprocess.run(["ffmpeg", "-v", "error", "-y", "-framerate", "30", "-i", str(evidence / "frames" / "f_%05d.png"),
                "-vf", ",".join(filters), "-c:v", "libx264", "-preset", "fast", "-crf", "20", "-pix_fmt", "yuv420p",
                "-movflags", "+faststart", str(output)], check=True)
print(output, output.stat().st_size)
