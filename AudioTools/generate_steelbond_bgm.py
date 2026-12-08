"""
STEELBOND - Real Steel Cyber-Industrial Boxing Rock BGM Generator (Wave 20)

Synthesizes a studio-clean 44.1 kHz 16-bit stereo seamless 16-bar loop (126 BPM, D Minor)
inspired by Real Steel underground / WRB industrial boxing rock:
  - Heavy punchy metallic kick & industrial hydraulic snare + crisp hi-hat groove
  - Tight saw/sub bassline high-passed > 42 Hz (zero muddy hum!)
  - Gritty palm-muted distorted synth-guitar power-chord riff (D5 - F5 - G5 - Bb5 - A5)
  - Tense high-tech metallic 16th-note arpeggio & dramatic stadium brassy hits
  - Seamless crossfaded loop boundary, peak-normalized to -3.0 dBFS, zero clipping.

Output:
  C:\\PRJ5\\Steelbond\\Assets\\Audio\\Music\\Steelbond_ArenaTheme.wav
"""
import os
import numpy as np
from scipy import signal
from scipy.io import wavfile

FS = 44100
BPM = 126.0
BEAT_SEC = 60.0 / BPM
BAR_SEC = BEAT_SEC * 4.0
NUM_BARS = 16
LOOP_SEC = BAR_SEC * NUM_BARS  # 30.476s exact 16-bar 4/4 phrase
LOOP_SAMPLES = int(round(LOOP_SEC * FS))
PEAK_TARGET = 10.0 ** (-3.0 / 20.0)  # -3.0 dBFS
OUT_PATH = r"C:\PRJ5\Steelbond\Assets\Audio\Music\Steelbond_ArenaTheme.wav"


def midi_to_hz(m):
    return 440.0 * (2.0 ** ((m - 69.0) / 12.0))


def butter_filter(x, btype, cutoff, order=4):
    nyq = FS * 0.5
    if isinstance(cutoff, (list, tuple)):
        wn = [min(max(c / nyq, 1e-4), 0.995) for c in cutoff]
    else:
        wn = min(max(cutoff / nyq, 1e-4), 0.995)
    sos = signal.butter(order, wn, btype=btype, output="sos")
    return signal.sosfilt(sos, x)


def add_stereo(buf_l, buf_r, start_idx, mono_or_lr, gain_l=1.0, gain_r=1.0):
    n_total = len(buf_l)
    if isinstance(mono_or_lr, tuple):
        sl, sr = mono_or_lr
    else:
        sl = sr = mono_or_lr
    n = len(sl)
    if start_idx >= n_total or start_idx + n <= 0:
        return
    # Wrap cleanly around the loop seam so reverb/tails carry seamlessly from bar 16 into bar 1!
    for offset in (0, -n_total):
        s0 = start_idx + offset
        e0 = s0 + n
        if e0 <= 0 or s0 >= n_total:
            continue
        dst0 = max(0, s0)
        dst1 = min(n_total, e0)
        src0 = dst0 - s0
        src1 = src0 + (dst1 - dst0)
        buf_l[dst0:dst1] += sl[src0:src1] * gain_l
        buf_r[dst0:dst1] += sr[src0:src1] * gain_r


def synth_kick(rng):
    dur = 0.34
    t = np.arange(int(dur * FS)) / FS
    # Punchy industrial chest-thump pitch drop (148 Hz -> 48 Hz) + metallic beater click
    f = 48.0 + 100.0 * np.exp(-t / 0.022)
    ph = 2.0 * np.pi * np.cumsum(f) / FS
    body = np.sin(ph) * np.exp(-t / 0.115)
    click = butter_filter(rng.standard_normal(len(t)), "bandpass", [1800, 6200], 3) * np.exp(-t / 0.0045)
    x = np.tanh((body * 1.35 + click * 0.45) * 1.4) / np.tanh(1.4)
    return butter_filter(x, "highpass", 44.0, 3)


def synth_industrial_snare(rng):
    dur = 0.28
    t = np.arange(int(dur * FS)) / FS
    # Tight 195 Hz body + metallic anvil ping + snappy noise burst
    f = 165.0 + 95.0 * np.exp(-t / 0.014)
    body = np.sin(2.0 * np.pi * np.cumsum(f) / FS) * np.exp(-t / 0.055)
    anvil = (
        0.45 * np.sin(2.0 * np.pi * 612.0 * t)
        + 0.32 * np.sin(2.0 * np.pi * 1148.0 * t)
        + 0.20 * np.sin(2.0 * np.pi * 1890.0 * t)
    ) * np.exp(-t / 0.065)
    noise = butter_filter(rng.standard_normal(len(t)), "bandpass", [950, 9500], 3) * np.exp(-t / 0.085)
    x = np.tanh((body * 0.85 + anvil * 0.38 + noise * 0.95) * 1.6) / np.tanh(1.6)
    return butter_filter(x, "highpass", 110.0, 2)


def synth_hihat(rng, open_hat=False):
    dur = 0.20 if open_hat else 0.065
    tau = 0.068 if open_hat else 0.016
    t = np.arange(int(dur * FS)) / FS
    noise = butter_filter(rng.standard_normal(len(t)), "highpass", 6800.0, 3)
    # Metallic FM ring partials
    ring = np.sin(2 * np.pi * 7820 * t) * np.sin(2 * np.pi * 5340 * t)
    return (noise * 0.78 + ring * 0.22) * np.exp(-t / tau)


def synth_power_chord(root_midi, dur_sec, palm_muted=False):
    n = int(dur_sec * FS)
    t = np.arange(n) / FS
    # Root + fifth + octave power chord (D5, F5, G5, Bb5, A5) with dual-tracked stereo detune
    intervals = [0, 7, 12]
    outs = []
    for detune_sign in (-1.0, 1.0):
        sig = np.zeros(n)
        for iv in intervals:
            hz = midi_to_hz(root_midi + iv) * (1.0 + detune_sign * 0.0028)
            # Band-limited rich saw + slight square grit
            ph = 2.0 * np.pi * hz * t
            wave = (
                1.00 * np.sin(ph)
                + 0.58 * np.sin(2 * ph)
                + 0.40 * np.sin(3 * ph)
                + 0.26 * np.sin(4 * ph)
                + 0.18 * np.sin(5 * ph)
                + 0.12 * np.sin(6 * ph)
            )
            sig += wave * (0.45 if iv == 0 else (0.34 if iv == 7 else 0.24))
        # Amp overdrive cabinet shaping
        drive = 3.2 if palm_muted else 4.0
        sig = np.tanh(sig * drive)
        if palm_muted:
            env = np.clip(t / 0.004, 0, 1) * np.exp(-t / 0.075)
            sig = butter_filter(sig, "bandpass", [160, 2100], 3) * env
        else:
            env = np.clip(t / 0.006, 0, 1) * np.exp(-t / max(0.18, dur_sec * 0.85))
            sig = butter_filter(sig, "bandpass", [150, 4400], 3) * env
        # Smooth release anti-click
        fade = min(int(0.012 * FS), n)
        sig[-fade:] *= np.linspace(1.0, 0.0, fade)
        outs.append(sig)
    return outs[0], outs[1]


def synth_bass_note(root_midi, dur_sec):
    n = int(dur_sec * FS)
    t = np.arange(n) / FS
    hz = midi_to_hz(root_midi)
    ph = 2.0 * np.pi * hz * t
    # Tight saw + sub fundamentals, cleanly high-passed > 42 Hz
    wave = np.sin(ph) * 0.85 + np.sin(2 * ph) * 0.42 + np.sin(3 * ph) * 0.24 + np.sin(4 * ph) * 0.14
    wave = np.tanh(wave * 1.9) / np.tanh(1.9)
    env = np.clip(t / 0.005, 0, 1) * np.exp(-t / max(0.12, dur_sec * 0.9))
    fade = min(int(0.010 * FS), n)
    env[-fade:] *= np.linspace(1.0, 0.0, fade)
    sig = butter_filter(wave * env, "bandpass", [45.0, 920.0], 3)
    return sig


def synth_cyber_arp(midi_note, dur_sec):
    n = int(dur_sec * FS)
    t = np.arange(n) / FS
    hz = midi_to_hz(midi_note)
    # High-tech metallic FM pluck
    mod = np.sin(2.0 * np.pi * hz * 2.0 * t) * (1.8 * np.exp(-t / 0.045))
    car = np.sin(2.0 * np.pi * hz * t + mod) + 0.35 * np.sin(2.0 * np.pi * hz * 3.0 * t) * np.exp(-t / 0.03)
    env = np.clip(t / 0.0025, 0, 1) * np.exp(-t / 0.085)
    return butter_filter(car * env, "bandpass", [480.0, 7500.0], 2)


def synth_brass_hit(root_midi, dur_sec):
    n = int(dur_sec * FS)
    t = np.arange(n) / FS
    sig_l = np.zeros(n)
    sig_r = np.zeros(n)
    for iv, amp in ((0, 0.55), (7, 0.38), (12, 0.35), (15, 0.22)):
        for det, pan in ((-0.004, 0.72), (0.0, 0.50), (0.004, 0.28)):
            hz = midi_to_hz(root_midi + iv) * (1.0 + det)
            ph = 2.0 * np.pi * hz * t
            w = (np.sin(ph) + 0.65 * np.sin(2 * ph) + 0.45 * np.sin(3 * ph) + 0.30 * np.sin(4 * ph) + 0.18 * np.sin(5 * ph)) * amp * 0.35
            sig_l += w * pan
            sig_r += w * (1.0 - pan)
    env = np.clip(t / 0.022, 0, 1) * np.exp(-t / (dur_sec * 0.65))
    fade = min(int(0.025 * FS), n)
    env[-fade:] *= np.linspace(1.0, 0.0, fade)
    sig_l = butter_filter(np.tanh(sig_l * 1.4), "bandpass", [180.0, 4800.0], 3) * env
    sig_r = butter_filter(np.tanh(sig_r * 1.4), "bandpass", [180.0, 4800.0], 3) * env
    return sig_l, sig_r


def main():
    rng = np.random.default_rng(2026)
    mix_l = np.zeros(LOOP_SAMPLES, dtype=np.float64)
    mix_r = np.zeros(LOOP_SAMPLES, dtype=np.float64)

    kick = synth_kick(rng)
    snare = synth_industrial_snare(rng)
    hat_c = synth_hihat(rng, open_hat=False)
    hat_o = synth_hihat(rng, open_hat=True)

    # 16-bar D Minor progression (D5 - F5 - G5 - Bb5 - A5)
    # Bars 0-3: Driving D5 chug -> F5 -> G5 -> A5
    # Bars 4-7: D5 -> Bb5 -> G5 -> A5 (heavy arena chorus lift)
    # Bars 8-11: High-intensity D5 -> F5 -> Bb5 -> A5 with cyber arps + brass stabs
    # Bars 12-15: Climax D5 -> G5 -> Bb5 -> A5 turnaround into Bar 0!
    bar_chords = [
        50, 50, 53, 55,  # D3, D3, F3, G3
        50, 58, 55, 57,  # D3, Bb3, G3, A3
        50, 53, 58, 57,  # D3, F3, Bb3, A3
        50, 55, 58, 57,  # D3, G3, Bb3, A3
    ]
    arp_scale_dm = [62, 65, 69, 72, 74, 72, 69, 65]  # D4, F4, A4, C5, D5...

    step_sec = BEAT_SEC / 4.0  # 16th-note grid

    for bar in range(NUM_BARS):
        root_gtr = bar_chords[bar]
        root_bass = root_gtr - 12  # D2 (73.4 Hz), F2, G2, Bb2, A2 — cleanly above 42 Hz!
        bar_start_sec = bar * BAR_SEC

        # --- Drums (16th-note grid) ---
        kick_steps = [0, 3, 6, 8, 10, 14] if (bar % 4 == 3) else [0, 3, 6, 10]
        snare_steps = [4, 12, 15] if (bar % 4 == 3) else [4, 12]
        for st in range(16):
            idx = int(round((bar_start_sec + st * step_sec) * FS))
            if st in kick_steps:
                add_stereo(mix_l, mix_r, idx, kick, 0.72, 0.72)
            if st in snare_steps:
                g = 0.62 if st in (4, 12) else 0.36
                add_stereo(mix_l, mix_r, idx, snare, g * 0.98, g * 1.02)
            if st % 2 == 0:
                is_open = (st == 14) or (st == 6 and bar >= 8)
                h = hat_o if is_open else hat_c
                gh = 0.19 if is_open else (0.14 if st % 4 == 0 else 0.09)
                add_stereo(mix_l, mix_r, idx, h, gh * 1.15, gh * 0.85)

        # --- Driving Tight Bassline (8th/16th industrial groove) ---
        bass_pattern = [(0, 2), (2, 1), (3, 2), (6, 2), (8, 2), (10, 2), (12, 2), (14, 2)]
        for st, dur_steps in bass_pattern:
            idx = int(round((bar_start_sec + st * step_sec) * FS))
            note_m = root_bass + (12 if st == 14 and bar % 2 == 1 else 0)
            bn = synth_bass_note(note_m, dur_steps * step_sec * 1.15)
            add_stereo(mix_l, mix_r, idx, bn, 0.44, 0.44)

        # --- Palm-Muted + Open Distorted Power-Chord Guitar Riff ---
        riff = [
            (0, 3, False),
            (3, 2, True),
            (5, 1, True),
            (6, 2, False),
            (8, 2, True),
            (10, 2, False),
            (12, 2, True),
            (14, 2, False if bar % 2 == 1 else True),
        ]
        for st, dur_steps, muted in riff:
            idx = int(round((bar_start_sec + st * step_sec) * FS))
            g_l, g_r = synth_power_chord(root_gtr, dur_steps * step_sec * 1.25, palm_muted=muted)
            amp = 0.30 if muted else 0.36
            add_stereo(mix_l, mix_r, idx, (g_l, g_r), amp, amp)

        # --- High-Tech Metallic 16th-Note Arpeggio (bars 4..15) ---
        if bar >= 4:
            arp_amp = 0.16 if bar < 8 else 0.21
            for st in range(16):
                idx = int(round((bar_start_sec + st * step_sec) * FS))
                m_note = arp_scale_dm[(st + bar * 2) % len(arp_scale_dm)]
                if root_gtr == 58 and m_note % 12 == 9:  # adapt A -> Bb over Bb5
                    m_note += 1
                arp = synth_cyber_arp(m_note, step_sec * 1.4)
                pan_l = 0.35 + 0.30 * (0.5 + 0.5 * np.sin((bar * 16 + st) * 0.45))
                pan_r = 1.0 - pan_l
                add_stereo(mix_l, mix_r, idx, arp, arp_amp * pan_l * 1.5, arp_amp * pan_r * 1.5)

        # --- Dramatic Stadium Brassy Hits on Downbeats (bars 0, 4, 8, 10, 12, 14) ---
        if bar in (0, 4, 8, 10, 12, 14):
            idx = int(round(bar_start_sec * FS))
            br_l, br_r = synth_brass_hit(root_gtr, BEAT_SEC * 1.8)
            add_stereo(mix_l, mix_r, idx, (br_l, br_r), 0.28, 0.28)

    # Clean stereo bus mastering: high-pass > 42 Hz (ZERO muddy 50/60 Hz hum!), gentle glue saturation, -3 dBFS normalize
    mix_l = butter_filter(mix_l - np.mean(mix_l), "highpass", 42.0, 3)
    mix_r = butter_filter(mix_r - np.mean(mix_r), "highpass", 42.0, 3)

    mix_l = np.tanh(mix_l * 1.15) / np.tanh(1.15)
    mix_r = np.tanh(mix_r * 1.15) / np.tanh(1.15)

    # Seamless 20ms loop-boundary micro-crossfade so playback loops with zero click
    xfade = int(0.020 * FS)
    ramp = np.linspace(0.0, 1.0, xfade)
    mix_l[:xfade] = mix_l[:xfade] * ramp + mix_l[-xfade:] * (1.0 - ramp)
    mix_r[:xfade] = mix_r[:xfade] * ramp + mix_r[-xfade:] * (1.0 - ramp)

    peak = max(np.max(np.abs(mix_l)), np.max(np.abs(mix_r)))
    if peak > 0:
        gain = PEAK_TARGET / peak
        mix_l *= gain
        mix_r *= gain

    stereo = np.stack([mix_l, mix_r], axis=-1)
    pcm = np.clip(np.round(stereo * 32767.0), -32768, 32767).astype(np.int16)

    os.makedirs(os.path.dirname(OUT_PATH), exist_ok=True)
    wavfile.write(OUT_PATH, FS, pcm)

    # Verification readback
    sr, verify = wavfile.read(OUT_PATH)
    vf = verify.astype(np.float64) / 32768.0
    pk_db = 20.0 * np.log10(np.max(np.abs(vf)) + 1e-12)
    rms_db = 20.0 * np.log10(np.sqrt(np.mean(vf ** 2)) + 1e-12)
    clips = int(np.sum(np.abs(verify.astype(np.int32)) >= 32767))
    print(f"[SteelbondBGM] Wrote {OUT_PATH} | SR={sr} Ch={verify.shape[1]} Bits=16 Dur={len(verify)/sr:.3f}s ({NUM_BARS} bars @ {BPM} BPM) Peak={pk_db:.2f}dBFS RMS={rms_db:.2f}dBFS Clips={clips} Bytes={os.path.getsize(OUT_PATH)}")
    assert sr == 44100 and verify.shape[1] == 2 and clips == 0 and -3.3 <= pk_db <= -2.7


if __name__ == "__main__":
    main()
