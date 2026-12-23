"""Encodes a condition capture as a captioned real-time video: encode_video.py <evidence folder> <output.mp4>"""
import pathlib
import subprocess
import sys

TITLES = {
    "FeverMild": "독감 경증 (0.3)", "FeverSevere": "독감 중증 (0.7)", "FeverExtreme": "독감 위독 (0.9)",
    "Scaria": "스카리아 (평상시)", "ScariaRage": "스카리아 (광폭화)",
    "SleepingSicknessMild": "수면병 경증 (0.3)", "SleepingSicknessSevere": "수면병 중증 (0.7)",
    "SleepingSicknessExtreme": "수면병 위독 (0.9)",
}
COLUMNS = ["건강함 (비교용)", "정면", "동쪽", "뒷면", "서쪽"]

evidence, output = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2]).resolve()
FONT = "fontfile='C\\:/Windows/Fonts/malgunbd.ttf':fontcolor=white:box=1:boxcolor=black@0.55:boxborderw=12"
filters = []
for line in (evidence / "scenes.txt").read_text(encoding="utf-8").split():
    name, start, count = line.split("|")
    last = int(start) + int(count) - 1
    filters.append(f"drawtext={FONT}:text='{TITLES[name]}':fontsize=52:x=(w-tw)/2:y=50:enable='between(n,{start},{last})'")
for i, label in enumerate(COLUMNS):
    # One map cell is 1080 / 3.1 pixels wide.
    filters.append(f"drawtext={FONT}:text='{label}':fontsize=30:x={960 + (i - 2) * 1080 / 3.1:.0f}-tw/2:y=960")
# One frame per two ticks is 30 fps at normal game speed.
subprocess.run(["ffmpeg", "-v", "error", "-y", "-framerate", "30", "-i", str(evidence / "frames" / "f_%05d.png"),
                "-vf", ",".join(filters), "-c:v", "libx264", "-preset", "fast", "-crf", "20", "-pix_fmt", "yuv420p",
                "-movflags", "+faststart", str(output)], check=True)
print(output, output.stat().st_size)
