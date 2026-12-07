"""
STEELBOND - Real-Steel Procedural Metal Combat Audio Synthesis (Wave 10)

Generates 12 distinct 44.1 kHz 16-bit PCM mono .wav files into
    c:\\PRJ5\\Steelbond\\Assets\\Audio\\Combat\\

    HeavyPunch_01..03    : sub-bass chest thump pitch drop + inharmonic steel-plate modal ring + transient crunch
    MetalBlock_01..03    : crisp 1.4-5.5 kHz resonant steel partials + high-voltage spark crackle
    ServoWhoosh_01..03   : swept band-pass air whoosh + electric servo whine + pressurised hydraulic hiss
    MechFootstep_01..03  : multi-ton boot thud + hollow steel deck clang + hydraulic ankle lock

Run:
    C:\\Users\\ADMIN\\.local\\bin\\uv.exe run --with numpy --with scipy python generate_metal_combat_audio.py
"""
import os
import numpy as np
from scipy import signal
from scipy.io import wavfile

FS = 44100
OUT_DIR = r"C:\PRJ5\Steelbond\Assets\Audio\Combat"
PEAK_TARGET = 10.0 ** (-1.0 / 20.0)  # -1 dBFS


# ----------------------------------------------------------------------------------------------
# DSP helpers
# ----------------------------------------------------------------------------------------------
def t_axis(dur):
    return np.arange(int(dur * FS)) / FS


def exp_env(t, tau, delay=0.0):
    e = np.exp(-np.maximum(t - delay, 0.0) / tau)
    e[t < delay] = 0.0
    return e


def attack_env(t, attack, tau, delay=0.0):
    tt = t - delay
    a = np.clip(tt / max(attack, 1e-5), 0.0, 1.0)
    d = np.exp(-np.maximum(tt - attack, 0.0) / tau)
    out = a * d
    out[tt < 0] = 0.0
    return out


def butter(x, kind, freq, order=4):
    nyq = FS * 0.5
    if isinstance(freq, (list, tuple)):
        wn = [min(max(f / nyq, 1e-4), 0.999) for f in freq]
    else:
        wn = min(max(freq / nyq, 1e-4), 0.999)
    sos = signal.butter(order, wn, btype=kind, output="sos")
    return signal.sosfilt(sos, x)


def modal_bank(t, freqs, decays, amps, rng, detune=0.004, delay=0.0):
    """Damped inharmonic modal resonator bank (struck steel plate / deck)."""
    out = np.zeros_like(t)
    tt = np.maximum(t - delay, 0.0)
    for f, d, a in zip(freqs, decays, amps):
        if f >= FS * 0.45:
            continue
        # two slightly detuned components per mode -> natural beating shimmer of real steel
        f2 = f * (1.0 + rng.uniform(-detune, detune))
        ph1, ph2 = rng.uniform(0, 2 * np.pi, 2)
        mode = 0.62 * np.sin(2 * np.pi * f * tt + ph1) + 0.38 * np.sin(2 * np.pi * f2 * tt + ph2)
        out += a * mode * np.exp(-tt / d)
    out[t < delay] = 0.0
    return out


def pitch_drop_sine(t, f_start, f_end, tau_pitch, tau_amp, delay=0.0):
    tt = np.maximum(t - delay, 0.0)
    f = f_end + (f_start - f_end) * np.exp(-tt / tau_pitch)
    phase = 2 * np.pi * np.cumsum(f) / FS
    out = np.sin(phase) * np.exp(-tt / tau_amp)
    out[t < delay] = 0.0
    return out


def svf_bandpass_sweep(x, fc_curve, q):
    """Chamberlin state-variable band-pass with per-sample time-varying cutoff."""
    y = np.zeros_like(x)
    low = 0.0
    band = 0.0
    damp = 1.0 / q
    for i in range(len(x)):
        f = 2.0 * np.sin(np.pi * min(fc_curve[i], FS * 0.16) / FS)
        low += f * band
        high = x[i] - low - damp * band
        band += f * high
        y[i] = band
    return y


def sparks(t, rng, density, t_end, hp=3000.0, delay=0.0):
    """Sparse Poisson impulse crackle (high-voltage spark / arc)."""
    x = np.zeros_like(t)
    n0 = int(delay * FS)
    n1 = min(len(t), int((delay + t_end) * FS))
    count = int(density * t_end)
    if n1 > n0 and count > 0:
        idx = rng.integers(n0, n1, size=count)
        # denser and louder at the start of the arc
        weights = np.exp(-(idx - n0) / (0.35 * (n1 - n0) + 1))
        x[idx] += rng.choice([-1.0, 1.0], size=count) * weights * rng.uniform(0.4, 1.0, size=count)
        # each spark gets a tiny resonant tail
        kern_t = np.arange(int(0.004 * FS)) / FS
        kern = np.sin(2 * np.pi * rng.uniform(5500, 9000) * kern_t) * np.exp(-kern_t / 0.0009)
        x = np.convolve(x, kern, mode="same")
    return butter(x, "highpass", hp, order=2)


def finalize(x, fade_ms=12.0):
    x = x - np.mean(x)
    x = butter(x, "highpass", 22.0, order=2)  # remove DC / sub-rumble below hearing
    n_fade = int(fade_ms * 0.001 * FS)
    if n_fade > 0:
        x[-n_fade:] *= np.linspace(1.0, 0.0, n_fade)
    # tiny 1 ms fade-in to avoid click while keeping the transient
    n_in = int(0.0008 * FS)
    x[:n_in] *= np.linspace(0.0, 1.0, n_in)
    peak = np.max(np.abs(x))
    if peak > 0:
        x = x * (PEAK_TARGET / peak)
    return x


def write_wav(name, x):
    path = os.path.join(OUT_DIR, name)
    pcm = np.clip(np.round(x * 32767.0), -32768, 32767).astype(np.int16)
    wavfile.write(path, FS, pcm)
    return path


# ----------------------------------------------------------------------------------------------
# Sound designs
# ----------------------------------------------------------------------------------------------
PLATE_RATIOS = np.array([1.0, 1.594, 2.136, 2.653, 3.156, 4.06, 5.40, 6.83])


def heavy_punch(variant):
    rng = np.random.default_rng(1100 + variant)
    presets = [
        # f_sub_start, f_sub_end, plate_f0, plate_decay, crunch_band, crunch_tau, dur
        dict(fs0=118.0, fs1=58.0, f0=312.0, pdec=0.42, cband=(1600, 7200), ctau=0.011, dur=0.95, sat=1.6),
        dict(fs0=104.0, fs1=64.0, f0=247.0, pdec=0.55, cband=(1200, 6000), ctau=0.014, dur=1.05, sat=2.0),
        dict(fs0=126.0, fs1=52.0, f0=389.0, pdec=0.34, cband=(2000, 8500), ctau=0.009, dur=0.90, sat=1.4),
    ][variant]
    t = t_axis(presets["dur"])

    # 1) chest-thump sub-bass pitch drop (60-120 Hz)
    sub = pitch_drop_sine(t, presets["fs0"], presets["fs1"], tau_pitch=0.045, tau_amp=0.17)
    sub += 0.35 * pitch_drop_sine(t, presets["fs0"] * 2.01, presets["fs1"] * 2.0, 0.03, 0.07)

    # 2) body thump (low-passed noise punch)
    body = butter(rng.standard_normal(len(t)), "lowpass", 260.0, order=4) * attack_env(t, 0.002, 0.045)

    # 3) damped inharmonic steel-plate ring (distinct modal tuning per variant)
    jitter = 1.0 + rng.uniform(-0.035, 0.035, len(PLATE_RATIOS))
    freqs = presets["f0"] * PLATE_RATIOS * jitter
    decays = presets["pdec"] * np.array([1.0, 0.82, 0.70, 0.58, 0.47, 0.38, 0.30, 0.22]) * rng.uniform(0.85, 1.15, len(freqs))
    amps = np.array([0.55, 0.42, 0.36, 0.28, 0.22, 0.16, 0.11, 0.07]) * rng.uniform(0.75, 1.25, len(freqs))
    ring = modal_bank(t, freqs, decays, amps, rng, delay=0.002)

    # 4) crisp transient crunch (band-passed noise + saturated grit)
    crunch_noise = butter(rng.standard_normal(len(t)), "bandpass", list(presets["cband"]), order=3)
    crunch = np.tanh(3.0 * crunch_noise) * exp_env(t, presets["ctau"])
    # secondary crumple micro-hits (dented armour)
    for k in range(3):
        d = rng.uniform(0.008, 0.035)
        crunch += 0.35 * butter(rng.standard_normal(len(t)), "bandpass", [900, 4800], order=2) * exp_env(t, 0.006, delay=d)

    mix = 1.00 * sub + 0.55 * body + 0.42 * ring + 0.48 * crunch
    mix = np.tanh(presets["sat"] * mix) / np.tanh(presets["sat"])
    return finalize(mix)


def metal_block(variant):
    rng = np.random.default_rng(2200 + variant)
    presets = [
        dict(f0=1420.0, ratios=[1.0, 1.47, 1.93, 2.51, 3.08, 3.71], dec=0.38, spark_dens=520, dur=0.80),
        dict(f0=1760.0, ratios=[1.0, 1.36, 1.82, 2.27, 2.79, 3.12], dec=0.30, spark_dens=760, dur=0.72),
        dict(f0=1560.0, ratios=[1.0, 1.58, 2.05, 2.62, 3.20, 3.52], dec=0.45, spark_dens=640, dur=0.85),
    ][variant]
    t = t_axis(presets["dur"])

    freqs = np.array(presets["ratios"]) * presets["f0"] * (1.0 + rng.uniform(-0.02, 0.02, len(presets["ratios"])))
    freqs = np.clip(freqs, 1400.0, 5500.0)
    decays = presets["dec"] * np.array([1.0, 0.85, 0.72, 0.60, 0.50, 0.42]) * rng.uniform(0.85, 1.15, len(freqs))
    amps = np.array([0.60, 0.50, 0.42, 0.32, 0.26, 0.20]) * rng.uniform(0.8, 1.2, len(freqs))
    clang = modal_bank(t, freqs, decays, amps, rng, detune=0.006)

    # forearm guard low "tonk" body underneath the clang so it reads as heavy armour
    tonk = modal_bank(t, [420.0 * rng.uniform(0.92, 1.08), 690.0 * rng.uniform(0.92, 1.08)], [0.09, 0.07], [0.5, 0.3], rng)

    # metallic strike click
    click = butter(rng.standard_normal(len(t)), "highpass", 4500.0, order=2) * exp_env(t, 0.0035)

    # sizzling high-voltage spark crackle burst
    spark = sparks(t, rng, density=presets["spark_dens"], t_end=0.28, hp=3200.0, delay=0.004)
    sizzle = butter(rng.standard_normal(len(t)), "bandpass", [5000, 12000], order=2) * attack_env(t, 0.004, 0.07, delay=0.006)

    mix = 0.75 * clang + 0.35 * tonk + 0.55 * click + 0.65 * spark + 0.22 * sizzle
    mix = np.tanh(1.3 * mix) / np.tanh(1.3)
    return finalize(mix)


def servo_whoosh(variant):
    rng = np.random.default_rng(3300 + variant)
    presets = [
        dict(dur=0.62, f_lo=380.0, f_hi=2600.0, peak_t=0.24, servo0=310.0, servo1=920.0, q=2.4, hiss_d=0.20),
        dict(dur=0.70, f_lo=300.0, f_hi=2100.0, peak_t=0.30, servo0=240.0, servo1=760.0, q=2.0, hiss_d=0.26),
        dict(dur=0.55, f_lo=460.0, f_hi=3200.0, peak_t=0.20, servo0=380.0, servo1=1120.0, q=2.8, hiss_d=0.16),
    ][variant]
    t = t_axis(presets["dur"])
    pk = presets["peak_t"]

    # 1) heavy air whoosh: swept band-pass noise, bell-shaped cutoff + amplitude
    bell = np.exp(-0.5 * ((t - pk) / (0.32 * pk + 0.04)) ** 2)
    fc = presets["f_lo"] + (presets["f_hi"] - presets["f_lo"]) * bell
    noise = rng.standard_normal(len(t))
    whoosh = svf_bandpass_sweep(noise, fc, presets["q"])
    whoosh = whoosh / (np.max(np.abs(whoosh)) + 1e-9)
    whoosh *= bell ** 0.8
    # low "air push" layer
    push = butter(noise, "lowpass", 320.0, order=3) * bell
    push = push / (np.max(np.abs(push)) + 1e-9)

    # 2) electric servo motor whine: pitch ramp with gear-mesh FM and harmonics
    ramp = np.clip(t / (pk * 1.1), 0.0, 1.0)
    f_servo = presets["servo0"] + (presets["servo1"] - presets["servo0"]) * (1 - (1 - ramp) ** 2)
    gear = 1.0 + 0.012 * np.sin(2 * np.pi * 38.0 * t)
    ph = 2 * np.pi * np.cumsum(f_servo * gear) / FS
    servo = (np.sin(ph) + 0.45 * np.sin(2 * ph + 0.3) + 0.25 * np.sin(3 * ph + 1.1) + 0.12 * np.sign(np.sin(4 * ph)))
    servo = butter(servo, "lowpass", 5200.0, order=2)
    servo_env = attack_env(t, 0.03, 0.16) * (0.6 + 0.4 * bell)
    servo *= servo_env

    # 3) pressurised hydraulic air hiss (vent burst after the extension)
    hiss = butter(rng.standard_normal(len(t)), "bandpass", [3800, 11000], order=3)
    hiss *= attack_env(t, 0.015, 0.11, delay=presets["hiss_d"])

    mix = 0.80 * whoosh + 0.35 * push + 0.30 * servo + 0.28 * hiss
    return finalize(mix, fade_ms=25.0)


def mech_footstep(variant):
    rng = np.random.default_rng(4400 + variant)
    presets = [
        dict(dur=0.85, th0=72.0, th1=42.0, deck_f0=164.0, deck_dec=0.38, lock_d=0.11, lock_f=2400.0),
        dict(dur=0.95, th0=66.0, th1=38.0, deck_f0=141.0, deck_dec=0.46, lock_d=0.14, lock_f=1900.0),
        dict(dur=0.80, th0=80.0, th1=46.0, deck_f0=188.0, deck_dec=0.32, lock_d=0.09, lock_f=2800.0),
    ][variant]
    t = t_axis(presets["dur"])

    # 1) heavy low-end boot thud
    thud = pitch_drop_sine(t, presets["th0"] * 1.6, presets["th1"], tau_pitch=0.03, tau_amp=0.16)
    thud += 0.6 * butter(rng.standard_normal(len(t)), "lowpass", 180.0, order=4) * attack_env(t, 0.003, 0.06)

    # 2) hollow steel deck resonant clang (hollow-box mode ratios)
    deck_ratios = np.array([1.0, 2.32, 3.86, 5.10, 6.95, 9.2])
    freqs = presets["deck_f0"] * deck_ratios * (1.0 + rng.uniform(-0.03, 0.03, len(deck_ratios)))
    decays = presets["deck_dec"] * np.array([1.0, 0.75, 0.55, 0.42, 0.30, 0.22])
    amps = np.array([0.55, 0.40, 0.30, 0.20, 0.12, 0.08]) * rng.uniform(0.8, 1.2, len(freqs))
    deck = modal_bank(t, freqs, decays, amps, rng, detune=0.008, delay=0.003)
    grit = butter(rng.standard_normal(len(t)), "bandpass", [700, 3500], order=2) * exp_env(t, 0.012)

    # 3) hydraulic ankle lock: mechanical clunk + latch click + short pressure hiss
    ld = presets["lock_d"]
    clunk = modal_bank(t, [presets["lock_f"] * 0.18, presets["lock_f"] * 0.31], [0.035, 0.025], [0.6, 0.4], rng, delay=ld)
    latch = butter(rng.standard_normal(len(t)), "bandpass", [presets["lock_f"], presets["lock_f"] * 2.6], order=3) * exp_env(t, 0.004, delay=ld)
    lock_hiss = butter(rng.standard_normal(len(t)), "bandpass", [2500, 7500], order=3) * attack_env(t, 0.008, 0.055, delay=ld + 0.012)

    mix = 1.0 * thud + 0.40 * deck + 0.25 * grit + 0.35 * clunk + 0.30 * latch + 0.16 * lock_hiss
    mix = np.tanh(1.5 * mix) / np.tanh(1.5)
    return finalize(mix)


# ----------------------------------------------------------------------------------------------
def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    jobs = []
    for v in range(3):
        jobs.append((f"HeavyPunch_{v + 1:02d}.wav", heavy_punch(v)))
    for v in range(3):
        jobs.append((f"MetalBlock_{v + 1:02d}.wav", metal_block(v)))
    for v in range(3):
        jobs.append((f"ServoWhoosh_{v + 1:02d}.wav", servo_whoosh(v)))
    for v in range(3):
        jobs.append((f"MechFootstep_{v + 1:02d}.wav", mech_footstep(v)))

    print(f"{'File':<22}{'SR':>7}{'Ch':>4}{'Bits':>6}{'Dur(s)':>8}{'Peak dBFS':>11}{'RMS dBFS':>10}{'Clip':>6}{'Bytes':>9}")
    fingerprints = []
    for name, data in jobs:
        path = write_wav(name, data)
        sr, pcm = wavfile.read(path)
        f = pcm.astype(np.float64) / 32768.0
        peak = np.max(np.abs(f))
        rms = np.sqrt(np.mean(f ** 2))
        clipped = int(np.sum(np.abs(pcm.astype(np.int32)) >= 32767))
        ch = 1 if pcm.ndim == 1 else pcm.shape[1]
        print(f"{name:<22}{sr:>7}{ch:>4}{pcm.dtype.itemsize * 8:>6}{len(pcm) / sr:>8.3f}{20 * np.log10(peak):>11.2f}{20 * np.log10(rms):>10.2f}{clipped:>6}{os.path.getsize(path):>9}")
        assert sr == 44100 and pcm.dtype == np.int16 and peak > 0.5 and rms > 0.005 and clipped == 0
        # spectral fingerprint for distinctness check
        spec = np.abs(np.fft.rfft(f[: FS // 2], n=FS // 2))
        fingerprints.append(spec / (np.linalg.norm(spec) + 1e-12))

    max_sim = 0.0
    for i in range(len(fingerprints)):
        for j in range(i + 1, len(fingerprints)):
            max_sim = max(max_sim, float(np.dot(fingerprints[i], fingerprints[j])))
    print(f"[MetalCombatAudio] Generated {len(jobs)} files into {OUT_DIR}; max pairwise spectral similarity={max_sim:.3f} (<0.98 => distinct)")
    assert max_sim < 0.98


if __name__ == "__main__":
    main()
