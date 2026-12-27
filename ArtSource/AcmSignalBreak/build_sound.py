"""Makes Sounds/Foundation/HD_ACM_SignalBreak.mp3: a video signal losing its sync. Needs numpy and ffmpeg."""
import pathlib, subprocess
import numpy as np

RATE = 44100
root = pathlib.Path(__file__).resolve().parents[2]
rng = np.random.default_rng(12)
t = np.arange(int(RATE * 0.62)) / RATE

# Hiss limited to the band of a small speaker.
spectrum = np.fft.rfft(rng.standard_normal(t.size))
f = np.fft.rfftfreq(t.size, 1 / RATE)
hiss = np.fft.irfft(spectrum * np.exp(-((np.log2(np.maximum(f, 1) / 3200)) / 1.3) ** 2), t.size)
hiss /= np.abs(hiss).max()

# The 60 Hz field rate buzzing through, slipping down as the sync is lost.
phase = 2 * np.pi * np.cumsum(60 - 14 * t / t[-1]) / RATE
buzz = np.tanh(5 * np.sin(phase)) * 0.5 + np.sin(7 * phase) * 0.25
# The signal comes and goes in steps.
steps = np.repeat(rng.choice([0.25, 0.7, 1.0], 40), t.size // 40 + 1)[:t.size]
steps = np.convolve(steps, np.ones(90) / 90, "same")

tail = np.minimum(t / 0.004, 1) * np.exp(-t * 4.2) * np.minimum((t[-1] - t) / 0.05, 1)
sound = (hiss * 0.75 * steps + buzz * 0.32) * tail
sound *= 0.7 / np.abs(sound).max()

subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-f", "f32le", "-ar", str(RATE), "-ac", "1", "-i", "-",
                "-b:a", "128k", str(root / "Sounds/Foundation/HD_ACM_SignalBreak.mp3")],
               input=sound.astype("<f4").tobytes(), check=True)
