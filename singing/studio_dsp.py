r"""Commercial-Grade Singing Studio DSP Engine (self-contained inside plugin\singing).

Provides 3 subcommands invoked by SingingPlugin (main.cs) using RVC's bundled Python:
  1. separate      -- 100% offline stem separation from rvc\assets\pymss_weights\
                      (BS-RoFormer Vocals, Mel-Band RoFormer Karaoke Lead/Backing, Dereverb)
  2. analyze-pitch -- Fast GPU/CPU energy-weighted vocal F0 analysis & musically safe
                      key/octave planner (guarantees vocal & instrumental are ALWAYS in key)
  3. mix           -- Commercial studio mixing & mastering engine:
                      * Optional high-quality stereo key transposition of inst + backing
                      * Active-passage RMS auto-balance (vocal vs instrumental vs backing)
                      * Synthesized stereo Studio Plate/Hall Convolution IR (pre-delay + damping)
                      * FFmpeg studio strip: HPF + surgical EQ + De-Esser + dual-stage 1176/LA-2A
                        compression + true FFT Convolution Reverb (afir) + widened backing bus +
                        instrumental pocket EQ + sidechain ducking + bus glue
                      * Two-pass linear EBU R128 mastering (-14 LUFS / -1.0 dBTP, zero pumping)
                      * Smooth fade-out on truncated previews + 48kHz 16-bit PCM WAV output
"""
import argparse
import json
import math
import os
import re
import subprocess
import sys
import traceback
import warnings
from pathlib import Path

warnings.filterwarnings("ignore")

import numpy as np
import soundfile as sf


# Bundled SOTA model map inside <rvc>\assets\pymss_weights\
BUNDLED_MODELS = {
    "bs_roformer_317": (
        "bs_roformer",
        "model_bs_roformer_ep_317_sdr_12.9755.ckpt",
        "model_bs_roformer_ep_317_sdr_12.9755.yaml",
    ),
    "model_bs_roformer_ep_317_sdr_12.9755.ckpt": (
        "bs_roformer",
        "model_bs_roformer_ep_317_sdr_12.9755.ckpt",
        "model_bs_roformer_ep_317_sdr_12.9755.yaml",
    ),
    "bs_roformer_368": (
        "bs_roformer",
        "model_bs_roformer_ep_368_sdr_12.9628.ckpt",
        "model_bs_roformer_ep_368_sdr_12.9628.yaml",
    ),
    "model_bs_roformer_ep_368_sdr_12.9628.ckpt": (
        "bs_roformer",
        "model_bs_roformer_ep_368_sdr_12.9628.ckpt",
        "model_bs_roformer_ep_368_sdr_12.9628.yaml",
    ),
    "karaoke": (
        "mel_band_roformer",
        "model_mel_band_roformer_karaoke_aufr33_viperx_sdr_10.1956.ckpt",
        "config_mel_band_roformer_karaoke.yaml",
    ),
    "model_mel_band_roformer_karaoke_aufr33_viperx_sdr_10.1956.ckpt": (
        "mel_band_roformer",
        "model_mel_band_roformer_karaoke_aufr33_viperx_sdr_10.1956.ckpt",
        "config_mel_band_roformer_karaoke.yaml",
    ),
    "gentle": (
        "mel_band_roformer",
        "dereverb_mel_band_roformer_less_aggressive_anvuew_sdr_18.8050.ckpt",
        "dereverb_mel_band_roformer_anvuew.yaml",
    ),
    "dereverb_mel_band_roformer_less_aggressive_anvuew_sdr_18.8050.ckpt": (
        "mel_band_roformer",
        "dereverb_mel_band_roformer_less_aggressive_anvuew_sdr_18.8050.ckpt",
        "dereverb_mel_band_roformer_anvuew.yaml",
    ),
    "strong": (
        "mel_band_roformer",
        "dereverb_mel_band_roformer_anvuew_sdr_19.1729.ckpt",
        "dereverb_mel_band_roformer_anvuew.yaml",
    ),
    "dereverb_mel_band_roformer_anvuew_sdr_19.1729.ckpt": (
        "mel_band_roformer",
        "dereverb_mel_band_roformer_anvuew_sdr_19.1729.ckpt",
        "dereverb_mel_band_roformer_anvuew.yaml",
    ),
}


def log(msg):
    print(msg, flush=True)


def _setup_rvc_path(rvc_dir):
    if not rvc_dir:
        return ""
    rvc_abs = os.path.abspath(rvc_dir)
    if os.path.isdir(rvc_abs):
        if rvc_abs not in sys.path:
            sys.path.insert(0, rvc_abs)
        tools_dir = os.path.join(rvc_abs, "tools")
        if os.path.isdir(tools_dir) and tools_dir not in sys.path:
            sys.path.insert(0, tools_dir)
    return rvc_abs


def _load_audio_float(path, target_sr=48000, stereo=True):
    """Load audio via soundfile (fallback librosa), resample cleanly via soxr to target_sr."""
    try:
        data, sr = sf.read(path, dtype="float32", always_2d=True)
    except Exception:
        import librosa
        y, sr = librosa.load(path, sr=None, mono=False)
        if y.ndim == 1:
            data = y[:, None].astype(np.float32)
        else:
            data = y.T.astype(np.float32)

    if stereo:
        if data.shape[1] == 1:
            data = np.repeat(data, 2, axis=1)
        elif data.shape[1] > 2:
            data = data[:, :2]
    else:
        if data.shape[1] > 1:
            data = data.mean(axis=1, keepdims=True)

    if sr != target_sr:
        try:
            import soxr
            data = soxr.resample(data, sr, target_sr, quality="VHQ").astype(np.float32)
        except Exception:
            import librosa
            chs = [
                librosa.resample(data[:, c], orig_sr=sr, target_sr=target_sr).astype(np.float32)
                for c in range(data.shape[1])
            ]
            data = np.stack(chs, axis=1)
        sr = target_sr
    return data, sr


# ==============================================================================
# 1. OFFLINE STEM SEPARATION (DIRECT FROM rvc\assets\pymss_weights\)
# ==============================================================================

def cmd_separate(args):
    rvc_abs = _setup_rvc_path(args.rvc)
    inp = os.path.abspath(args.input)
    out_dir = os.path.abspath(args.output)
    os.makedirs(out_dir, exist_ok=True)

    model_key = (args.model or "").strip()
    weights_dir = os.path.join(rvc_abs, "assets", "pymss_weights")

    spec = BUNDLED_MODELS.get(model_key) or BUNDLED_MODELS.get(model_key.lower())
    if spec is not None:
        model_type, ckpt_name, yaml_name = spec
        ckpt_path = os.path.join(weights_dir, ckpt_name)
        yaml_path = os.path.join(weights_dir, yaml_name)
        if os.path.isfile(ckpt_path) and os.path.isfile(yaml_path):
            log(f"[separate] offline bundled: {ckpt_name} ({model_type})")
            from tools.pymss.logger import get_separation_logger
            from tools.pymss.separator import MSSeparator

            logger = get_separation_logger()
            with MSSeparator(
                model_type=model_type,
                model_path=ckpt_path,
                config_path=yaml_path,
                device=args.device or "auto",
                device_ids=[0],
                output_format="wav",
                audio_params={"wav_bit_depth": "FLOAT"},
                use_tta=bool(args.tta),
                store_dirs=out_dir,
                save_as_folder=False,
                logger=logger,
            ) as sep:
                files = sep.process_folder(inp)
            log(f"[separate] done ({len(files)} file(s))")
            return 0

    # Fallback: use pymss.cli for custom catalog model names
    log(f"[separate] fallback pymss.cli: {model_key}")
    cmd = [
        sys.executable, "-m", "tools.pymss.cli", "infer", model_key,
        "-i", inp, "-o", out_dir, "--device", args.device or "auto",
        "--wav-bit-depth", "FLOAT",
    ]
    if args.tta:
        cmd.append("--tta")
    return subprocess.call(cmd, cwd=rvc_abs)


# ==============================================================================
# 2. FAST ENERGY-WEIGHTED PITCH ANALYSIS & MUSICAL KEY PLANNER
# ==============================================================================

def _estimate_f0_fcpe(y_16k, sr=16000):
    import torch
    from torchfcpe import spawn_bundled_infer_model

    device = "cuda" if torch.cuda.is_available() else "cpu"
    model = spawn_bundled_infer_model(device)
    wav = torch.from_numpy(y_16k).float().unsqueeze(0).to(device)
    with torch.no_grad():
        f0 = model.infer(
            wav,
            sr=sr,
            decoder_mode="local_argmax",
            threshold=0.015,
            f0_min=65.0,
            f0_max=1050.0,
            interp_uv=False,
        )
    arr = f0.squeeze().detach().cpu().numpy().astype(np.float64)
    return arr


def _estimate_f0_librosa(y_16k, sr=16000):
    import librosa
    f0 = librosa.yin(y_16k, fmin=65.0, fmax=1000.0, sr=sr, frame_length=2048, hop_length=160)
    return f0.astype(np.float64)


def cmd_analyze_pitch(args):
    _setup_rvc_path(args.rvc)
    data, sr = _load_audio_float(args.input, target_sr=16000, stereo=False)
    y = data[:, 0]
    dur = len(y) / float(sr)

    # Frame RMS (10ms hop matching FCPE / librosa hop=160)
    hop = 160
    win = 640
    n_frames = max(1, 1 + max(0, len(y) - win) // hop)
    rms = np.zeros(n_frames, dtype=np.float64)
    for i in range(n_frames):
        seg = y[i * hop : i * hop + win]
        rms[i] = math.sqrt(float(np.mean(seg * seg)) + 1e-12)
    peak_rms = float(np.max(rms)) if len(rms) else 0.0
    active_thresh = max(1e-4, peak_rms * (10.0 ** (-28.0 / 20.0)))

    method = "fcpe"
    try:
        f0 = _estimate_f0_fcpe(y, sr=16000)
    except Exception as exc:
        log(f"[pitch] fcpe unavailable ({exc}), falling back to yin")
        method = "yin"
        f0 = _estimate_f0_librosa(y, sr=16000)

    n = min(len(f0), len(rms))
    f0 = f0[:n]
    rms = rms[:n]

    mask = np.isfinite(f0) & (f0 >= 65.0) & (f0 <= 1050.0) & (rms >= active_thresh)
    voiced = f0[mask]
    weights = rms[mask]

    if len(voiced) < 10:
        mask2 = np.isfinite(f0) & (f0 >= 65.0) & (f0 <= 1050.0)
        voiced = f0[mask2]
        weights = rms[mask2]

    if len(voiced) > 0:
        # Weighted median in log-frequency (semitone) space
        order = np.argsort(voiced)
        v_sorted = voiced[order]
        w_sorted = weights[order]
        cdf = np.cumsum(w_sorted) / max(1e-12, float(np.sum(w_sorted)))
        median_f0 = float(np.interp(0.50, cdf, v_sorted))
        p20_f0 = float(np.interp(0.20, cdf, v_sorted))
        p80_f0 = float(np.interp(0.80, cdf, v_sorted))
        voiced_ratio = float(len(voiced)) / float(max(1, n))
    else:
        median_f0 = 0.0
        p20_f0 = 0.0
        p80_f0 = 0.0
        voiced_ratio = 0.0

    mode = (args.mode or "auto").strip().lower()
    target_f0 = float(args.target_f0 or 260.0)
    if target_f0 < 100.0 or target_f0 > 600.0:
        target_f0 = 260.0

    vocal_pitch = 0
    inst_pitch = 0

    if mode in ("auto", "auto_key"):
        if median_f0 > 0:
            raw_semi = 12.0 * math.log2(target_f0 / median_f0)
            if raw_semi >= 7.0:
                oct_shift = 12
            elif raw_semi <= -7.0:
                oct_shift = -12
            else:
                oct_shift = 0

            if mode == "auto":
                # Strict octave mode: 100% harmonically locked to original instrumental!
                vocal_pitch = oct_shift
                inst_pitch = 0
            else:
                # Smart musical transposition: octave + gentle +/-3 semitone song transposition
                rem = int(round(raw_semi - oct_shift))
                inst_pitch = max(-3, min(3, rem))
                vocal_pitch = oct_shift + inst_pitch
        else:
            vocal_pitch = 0
            inst_pitch = 0
    else:
        try:
            manual = int(round(float(mode)))
        except Exception:
            manual = 0
        manual = max(-18, min(18, manual))
        vocal_pitch = manual
        # Keep instrumental harmonically locked if user picks a non-octave semitone!
        rem = ((manual + 6) % 12) - 6
        inst_pitch = rem if rem != 0 else 0

    result = {
        "method": method,
        "duration_sec": round(dur, 2),
        "median_f0": round(median_f0, 1),
        "p20_f0": round(p20_f0, 1),
        "p80_f0": round(p80_f0, 1),
        "voiced_ratio": round(voiced_ratio, 3),
        "target_f0": round(target_f0, 1),
        "mode": mode,
        "vocal_pitch": int(vocal_pitch),
        "inst_pitch": int(inst_pitch),
    }
    print("PITCH_JSON:" + json.dumps(result, ensure_ascii=False), flush=True)
    return 0


# ==============================================================================
# 3. COMMERCIAL STUDIO MIXING & MASTERING ENGINE
# ==============================================================================

def _active_rms_db(audio, sr, mask=None):
    """Compute RMS in dBFS on active frames (or given boolean frame mask)."""
    mono = audio.mean(axis=1) if audio.ndim == 2 else audio
    hop = int(sr * 0.05)  # 50ms frames
    n = max(1, len(mono) // hop)
    trimmed = mono[: n * hop].reshape(n, hop)
    frame_rms = np.sqrt(np.mean(trimmed * trimmed, axis=1) + 1e-12)
    if mask is None:
        peak = float(np.max(frame_rms))
        if peak < 1e-5:
            return -60.0, np.zeros(n, dtype=bool)
        # Vocal-active frames: above -24 dB from peak and above -42 dBFS
        thresh = max(peak * (10.0 ** (-24.0 / 20.0)), 10.0 ** (-42.0 / 20.0))
        mask = frame_rms >= thresh
        if int(np.sum(mask)) < 4:
            mask = frame_rms >= np.percentile(frame_rms, 75)
    else:
        m = min(len(mask), len(frame_rms))
        frame_rms = frame_rms[:m]
        mask = mask[:m]
    sel = frame_rms[mask] if np.any(mask) else frame_rms
    rms_val = float(np.sqrt(np.mean(sel * sel) + 1e-12))
    return 20.0 * math.log10(max(1e-6, rms_val)), mask


def _generate_studio_ir(path, sr=48000, preset="studio"):
    """Synthesize a genuine stereo Studio Plate/Hall Impulse Response WAV for ffmpeg afir.

    Features:
      - Preset-tuned pre-delay (keeps dry lead consonants crisp & upfront)
      - Early stereo reflection cluster (decorrelated L/R wall taps)
      - Smooth diffuse velvet/Gaussian stereo tail with frequency-dependent damping
        (high frequencies decay ~2.2x faster than warm mids, mimicking EMT 140 / Lexicon 480L)
      - Energy-calibrated for consistent reverb send levels across all songs
    """
    from scipy import signal

    cfg = {
        "studio": dict(rt60=1.35, pre_ms=22.0, damp_hz=4800.0, hp_hz=200.0, er_mix=0.35),
        "clear":  dict(rt60=0.92, pre_ms=14.0, damp_hz=5800.0, hp_hz=240.0, er_mix=0.40),
        "live":   dict(rt60=2.05, pre_ms=30.0, damp_hz=4000.0, hp_hz=170.0, er_mix=0.30),
    }.get(preset, dict(rt60=1.35, pre_ms=22.0, damp_hz=4800.0, hp_hz=200.0, er_mix=0.35))

    dur = cfg["rt60"] * 1.15
    n = int(sr * dur)
    pre_n = int(sr * cfg["pre_ms"] / 1000.0)
    rng = np.random.default_rng(20261126)

    t = np.arange(n, dtype=np.float64) / float(sr)
    # Two-band decay: warm body decays at rt60, airy top decays 2.2x faster
    tau_mid = cfg["rt60"] / 6.9078
    tau_hi = (cfg["rt60"] / 2.25) / 6.9078

    env_mid = np.exp(-np.maximum(0.0, t - cfg["pre_ms"] / 1000.0) / tau_mid)
    env_hi = np.exp(-np.maximum(0.0, t - cfg["pre_ms"] / 1000.0) / tau_hi)
    # Smooth 8ms fade-in right after pre-delay so diffuse tail blooms smoothly
    bloom_len = int(sr * 0.012)
    env_mid[:pre_n] = 0.0
    env_hi[:pre_n] = 0.0
    if pre_n + bloom_len < n:
        ramp = 0.5 * (1.0 - np.cos(np.linspace(0.0, math.pi, bloom_len)))
        env_mid[pre_n : pre_n + bloom_len] *= ramp
        env_hi[pre_n : pre_n + bloom_len] *= ramp

    sos_lp = signal.butter(2, cfg["damp_hz"], btype="low", fs=sr, output="sos")
    sos_hp = signal.butter(2, cfg["hp_hz"], btype="high", fs=sr, output="sos")
    sos_hi = signal.butter(2, cfg["damp_hz"], btype="high", fs=sr, output="sos")

    ir = np.zeros((n, 2), dtype=np.float64)
    for ch in range(2):
        noise = rng.standard_normal(n)
        body = signal.sosfilt(sos_lp, noise) * env_mid
        air = signal.sosfilt(sos_hi, noise) * env_hi * 0.65
        tail = signal.sosfilt(sos_hp, body + air)
        ir[:, ch] = tail

    # Add decorrelated stereo early reflections (warm studio room feel)
    er_taps_l = [(0.024, 0.32), (0.033, -0.24), (0.045, 0.20), (0.059, -0.15), (0.074, 0.11)]
    er_taps_r = [(0.027, -0.30), (0.038, 0.25), (0.051, -0.18), (0.064, 0.14), (0.081, -0.10)]
    er = np.zeros((n, 2), dtype=np.float64)
    for sec, gain in er_taps_l:
        idx = int(sec * sr)
        if idx < n:
            er[idx, 0] += gain
    for sec, gain in er_taps_r:
        idx = int(sec * sr)
        if idx < n:
            er[idx, 1] += gain
    er[:, 0] = signal.sosfilt(sos_lp, signal.sosfilt(sos_hp, er[:, 0]))
    er[:, 1] = signal.sosfilt(sos_lp, signal.sosfilt(sos_hp, er[:, 1]))

    # Normalize tail and early reflections cleanly
    tail_rms = math.sqrt(float(np.mean(ir * ir)) + 1e-12)
    ir = ir / max(1e-6, tail_rms * math.sqrt(n)) * 0.95
    er_norm = math.sqrt(float(np.sum(er * er)) / 2.0 + 1e-12)
    if er_norm > 1e-6:
        ir += (er / er_norm) * cfg["er_mix"] * 0.45

    # Gentle tail fade-out on last 50ms to prevent truncation click
    fade = min(int(sr * 0.05), n // 4)
    if fade > 0:
        ir[-fade:, :] *= np.linspace(1.0, 0.0, fade)[:, None]

    # Calibrate total RMS energy to unit gain (0 dB convolution energy)
    total_energy = math.sqrt(float(np.sum(ir * ir)) / 2.0 + 1e-12)
    ir = (ir / max(1e-6, total_energy)).astype(np.float32)
    sf.write(path, ir, sr, subtype="FLOAT")
    return path


def _pitch_shift_stereo(in_path, out_path, n_steps, sr=48000):
    """High-quality stereo key shift preserving exact sample length."""
    import librosa

    data, _ = _load_audio_float(in_path, target_sr=sr, stereo=True)
    orig_len = data.shape[0]
    shifted = np.zeros_like(data)
    for ch in range(2):
        y_s = librosa.effects.pitch_shift(
            data[:, ch],
            sr=sr,
            n_steps=float(n_steps),
            bins_per_octave=12,
            n_fft=4096,
            res_type="soxr_vhq",
        ).astype(np.float32)
        if len(y_s) >= orig_len:
            shifted[:, ch] = y_s[:orig_len]
        else:
            shifted[: len(y_s), ch] = y_s
    sf.write(out_path, shifted, sr, subtype="FLOAT")
    return out_path


def _run_ffmpeg(ff, args, cwd):
    p = subprocess.run(
        [ff] + args,
        cwd=cwd,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        text=True,
        encoding="utf-8",
        errors="replace",
    )
    return p.returncode, p.stdout, p.stderr


def _parse_loudnorm_stats(stderr_text):
    """Extract JSON measurement block from ffmpeg loudnorm pass 1 stderr."""
    matches = re.findall(r"\{[^{}]*\"input_i\"[^{}]*\}", stderr_text, flags=re.S)
    if not matches:
        return None
    try:
        return json.loads(matches[-1])
    except Exception:
        return None


def _make_smooth_cut(ff, full_wav, cut_wav, max_sec, cwd):
    """Create a smooth cosine fade-out preview cut from the already-mastered full WAV."""
    if not cut_wav or max_sec <= 0:
        return False
    info = sf.info(full_wav)
    if info.duration <= max_sec + 0.3:
        return False
    fade_d = min(2.5, max(0.8, max_sec * 0.12))
    fade_st = max(0.0, max_sec - fade_d)
    af = f"afade=t=out:st={fade_st:.3f}:d={fade_d:.3f}:curve=qsin"
    rc, _, _ = _run_ffmpeg(
        ff,
        ["-y", "-i", full_wav, "-t", f"{max_sec:.3f}", "-af", af,
         "-c:a", "pcm_s16le", "-ar", "48000", "-ac", "2", cut_wav],
        cwd,
    )
    return rc == 0 and os.path.isfile(cut_wav)


def _two_pass_master(ff, in_wav, out_wav, cwd, target_i=-14.0, target_tp=-1.0, target_lra=9.0, max_sec=0.0):
    """Two-pass linear EBU R128 mastering (zero pumping!) + optional smooth fade-out cut."""
    info = sf.info(in_wav)
    total_dur = info.duration

    fade_filter = ""
    cut_args = []
    if max_sec > 0 and total_dur > max_sec + 0.3:
        fade_d = min(2.5, max(0.8, max_sec * 0.12))
        fade_st = max(0.0, max_sec - fade_d)
        fade_filter = f",afade=t=out:st={fade_st:.3f}:d={fade_d:.3f}:curve=qsin"
        cut_args = ["-t", f"{max_sec:.3f}"]

    # Pass 1: Measure exact integrated loudness & true peak
    p1_fc = (
        f"alimiter=limit=0.96:attack=5:release=50{fade_filter},"
        f"loudnorm=I={target_i}:TP={target_tp}:LRA={target_lra}:print_format=json"
    )
    rc1, _, err1 = _run_ffmpeg(
        ff, ["-y", "-i", in_wav] + cut_args + ["-af", p1_fc, "-f", "null", "-"], cwd
    )
    stats = _parse_loudnorm_stats(err1) if rc1 == 0 else None

    if stats:
        try:
            mi = float(stats["input_i"])
            mtp = float(stats["input_tp"])
            mlra = float(stats["input_lra"])
            mth = float(stats["input_thresh"])
            off = float(stats["target_offset"])
            if math.isfinite(mi) and mi > -65.0 and math.isfinite(mtp):
                p2_fc = (
                    f"alimiter=limit=0.96:attack=5:release=50{fade_filter},"
                    f"loudnorm=I={target_i}:TP={target_tp}:LRA={target_lra}"
                    f":measured_I={mi:.2f}:measured_TP={mtp:.2f}:measured_LRA={mlra:.2f}"
                    f":measured_thresh={mth:.2f}:offset={off:.2f}:linear=true:print_format=summary"
                )
                rc2, _, err2 = _run_ffmpeg(
                    ff,
                    ["-y", "-i", in_wav] + cut_args
                    + ["-af", p2_fc, "-c:a", "pcm_s16le", "-ar", "48000", "-ac", "2", out_wav],
                    cwd,
                )
                if rc2 == 0 and os.path.isfile(out_wav):
                    log(f"[master] two-pass linear EBU R128 ok (in={mi:.1f} LUFS -> {target_i:.1f} LUFS, TP={target_tp} dBTP)")
                    return True
        except Exception:
            pass

    # Clean single-pass fallback
    fb_fc = f"alimiter=limit=0.95:attack=5:release=50{fade_filter},loudnorm=I={target_i}:TP={target_tp}:LRA={target_lra}"
    rc3, _, _ = _run_ffmpeg(
        ff,
        ["-y", "-i", in_wav] + cut_args
        + ["-af", fb_fc, "-c:a", "pcm_s16le", "-ar", "48000", "-ac", "2", out_wav],
        cwd,
    )
    if rc3 == 0 and os.path.isfile(out_wav):
        log("[master] single-pass loudnorm ok")
        return True
    return False


def cmd_mix(args):
    work_dir = os.path.dirname(os.path.abspath(args.output)) or os.getcwd()
    os.makedirs(work_dir, exist_ok=True)

    ff = args.ffmpeg
    if not ff or not os.path.isfile(ff):
        raise RuntimeError(f"ffmpeg not found: {ff}")

    preset = (args.preset or "studio").strip().lower()
    if preset not in ("studio", "clear", "live", "raw"):
        preset = "studio"

    vocal_gain_db = max(-9.0, min(9.0, float(args.vocal_gain_db or 0.0)))
    inst_pitch = int(args.inst_pitch or 0)
    max_sec = float(args.max_sec or 0.0)

    lead_path = os.path.abspath(args.lead)
    inst_path = os.path.abspath(args.inst) if args.inst and os.path.isfile(args.inst) else None
    back_path = os.path.abspath(args.backing) if args.backing and os.path.isfile(args.backing) else None

    # 1) Optional musical key shift on instrumental + backing harmonies (when non-octave pitch shift)
    if inst_pitch != 0:
        if inst_path:
            shifted_inst = os.path.join(work_dir, "_inst_shifted.wav")
            log(f"[mix] transposing instrumental by {inst_pitch:+d} semitone(s)...")
            inst_path = _pitch_shift_stereo(inst_path, shifted_inst, inst_pitch, sr=48000)
        if back_path:
            shifted_back = os.path.join(work_dir, "_back_shifted.wav")
            log(f"[mix] transposing backing harmonies by {inst_pitch:+d} semitone(s)...")
            back_path = _pitch_shift_stereo(back_path, shifted_back, inst_pitch, sr=48000)

    # 2) Measure active-passage RMS to auto-balance Lead Vocal vs Instrumental vs Backing
    lead_data, _ = _load_audio_float(lead_path, target_sr=48000, stereo=True)
    lead_db, vocal_mask = _active_rms_db(lead_data, 48000, mask=None)

    lead_trim_db = 0.0
    inst_trim_db = 0.0
    back_trim_db = -6.5

    # Preset musical balance targets (lead_over_inst_db = how far lead sits above inst during singing)
    preset_cfg = {
        "studio": dict(
            lead_over_inst=1.8, rev_wet=0.22, back_under_lead=-8.5,
            hp=85, demud_g=-2.4, nasal_g=-1.2, pres_f=3500, pres_g=2.2, air_g=2.0,
            deess=0.30, sc_ratio=1.65, inst_dip=-1.5,
        ),
        "clear": dict(
            lead_over_inst=2.4, rev_wet=0.14, back_under_lead=-10.5,
            hp=95, demud_g=-3.0, nasal_g=-1.4, pres_f=3800, pres_g=2.8, air_g=2.4,
            deess=0.34, sc_ratio=1.80, inst_dip=-2.0,
        ),
        "live": dict(
            lead_over_inst=1.3, rev_wet=0.34, back_under_lead=-6.0,
            hp=78, demud_g=-1.6, nasal_g=-0.8, pres_f=3200, pres_g=1.8, air_g=1.5,
            deess=0.26, sc_ratio=1.50, inst_dip=-1.0,
        ),
        "raw": dict(
            lead_over_inst=1.5, rev_wet=0.0, back_under_lead=-7.0,
            hp=0, demud_g=0.0, nasal_g=0.0, pres_f=3500, pres_g=0.0, air_g=0.0,
            deess=0.0, sc_ratio=1.0, inst_dip=0.0,
        ),
    }[preset]

    if inst_path:
        inst_data, _ = _load_audio_float(inst_path, target_sr=48000, stereo=True)
        inst_db, _ = _active_rms_db(inst_data, 48000, mask=vocal_mask)
        # Bring inst into a healthy mixing headroom (-18 dBFS active) and match lead above it
        inst_trim_db = max(-10.0, min(8.0, -18.0 - inst_db))
        inst_after_db = inst_db + inst_trim_db
        desired_lead_db = inst_after_db + preset_cfg["lead_over_inst"] + vocal_gain_db
        lead_trim_db = max(-10.0, min(10.0, desired_lead_db - lead_db))
        log(
            f"[mix] auto-balance: lead={lead_db:.1f}dB inst={inst_db:.1f}dB -> "
            f"lead_trim={lead_trim_db:+.1f}dB inst_trim={inst_trim_db:+.1f}dB (user={vocal_gain_db:+.1f}dB)"
        )
    else:
        lead_trim_db = max(-8.0, min(8.0, -16.0 - lead_db + vocal_gain_db))

    if back_path:
        back_data, _ = _load_audio_float(back_path, target_sr=48000, stereo=True)
        back_db, _ = _active_rms_db(back_data, 48000, mask=vocal_mask)
        # Never boost quiet high-note leakage tracks above natural level!
        # Also skip if backing track is essentially negligible (< -42 dBFS during singing).
        if back_db > -42.0:
            target_back_db = (lead_db + lead_trim_db) + preset_cfg["back_under_lead"]
            max_natural_trim = min(-2.5, inst_trim_db - 4.0) if inst_path else -3.0
            back_trim_db = max(-22.0, min(max_natural_trim, target_back_db - back_db))
            log(f"[mix] backing harmony: raw={back_db:.1f}dB -> trim={back_trim_db:+.1f}dB (capped <= {max_natural_trim:+.1f}dB)")
        else:
            log(f"[mix] backing track negligible ({back_db:.1f}dB), omitting to avoid original-vocal bleed")
            back_path = None

    premaster_wav = os.path.join(work_dir, "_premaster.wav")

    # 3) RAW preset: clean auto-balanced direct mix (still sample-accurate & fade-safe)
    if preset == "raw":
        inputs = ["-y", "-i", lead_path]
        fc_parts = [
            f"[0:a]aformat=sample_fmts=flt:sample_rates=48000:channel_layouts=stereo,volume={lead_trim_db:.2f}dB[v0]"
        ]
        mix_labels = ["[v0]"]
        idx = 1
        if inst_path:
            inputs += ["-i", inst_path]
            fc_parts.append(
                f"[{idx}:a]aformat=sample_fmts=flt:sample_rates=48000:channel_layouts=stereo,volume={inst_trim_db:.2f}dB[i0]"
            )
            mix_labels.append("[i0]")
            idx += 1
        if back_path:
            inputs += ["-i", back_path]
            fc_parts.append(
                f"[{idx}:a]aformat=sample_fmts=flt:sample_rates=48000:channel_layouts=stereo,volume={back_trim_db:.2f}dB[b0]"
            )
            mix_labels.append("[b0]")
            idx += 1

        if len(mix_labels) == 1:
            fc_parts.append("[v0]anull[out]")
        else:
            # Sum without attenuation distortion via amix + compensate gain
            n_in = len(mix_labels)
            fc_parts.append(
                f"{''.join(mix_labels)}amix=inputs={n_in}:duration=shortest:dropout_transition=0,volume={n_in:.2f}[out]"
            )
        rc, _, err = _run_ffmpeg(
            ff,
            inputs + ["-filter_complex", ";".join(fc_parts), "-map", "[out]", "-c:a", "pcm_f32le", "-ar", "48000", "-ac", "2", premaster_wav],
            work_dir,
        )
        if rc != 0 or not os.path.isfile(premaster_wav):
            raise RuntimeError("raw mix failed: " + err[-400:])

        # Raw still gets gentle safety limiter (+ full output + optional smooth preview cut)
        cut_out = (args.cut_output or "").strip()
        info = sf.info(premaster_wav)
        af = "alimiter=limit=0.96:attack=5:release=50"
        cut_args = []
        if not cut_out and max_sec > 0 and info.duration > max_sec + 0.3:
            fd = min(2.5, max(0.8, max_sec * 0.12))
            af += f",afade=t=out:st={max(0.0, max_sec - fd):.3f}:d={fd:.3f}:curve=qsin"
            cut_args = ["-t", f"{max_sec:.3f}"]
        rc2, _, err2 = _run_ffmpeg(
            ff,
            ["-y", "-i", premaster_wav] + cut_args
            + ["-af", af, "-c:a", "pcm_s16le", "-ar", "48000", "-ac", "2", args.output],
            work_dir,
        )
        if rc2 != 0 or not os.path.isfile(args.output):
            raise RuntimeError("raw finalize failed: " + err2[-400:])
        if cut_out and max_sec > 0:
            _make_smooth_cut(ff, args.output, cut_out, max_sec, work_dir)
        log("[mix] raw direct mix complete")
        return 0

    # 4) COMMERCIAL STUDIO PRESETS (studio / clear / live)
    ir_path = os.path.join(work_dir, f"_studio_ir_{preset}.wav")
    _generate_studio_ir(ir_path, sr=48000, preset=preset)

    inputs = ["-y", "-i", lead_path, "-i", ir_path]
    inst_idx = None
    back_idx = None
    next_idx = 2
    if inst_path:
        inputs += ["-i", inst_path]
        inst_idx = next_idx
        next_idx += 1
    if back_path:
        inputs += ["-i", back_path]
        back_idx = next_idx
        next_idx += 1

    c = preset_cfg
    # Lead vocal studio channel strip:
    # HPF -> Surgical EQ -> De-Esser -> Stage1 Fast Peak Comp (1176) -> Stage2 Smooth Glue Comp (LA-2A)
    # -> Split to dry + parallel convolution reverb send
    fc = [
        (
            f"[0:a]aformat=sample_fmts=flt:sample_rates=48000:channel_layouts=stereo,"
            f"volume={lead_trim_db:.2f}dB,"
            f"highpass=f={c['hp']}:poles=2,"
            f"equalizer=f=280:width_type=q:width=1.3:g={c['demud_g']},"
            f"equalizer=f=1600:width_type=q:width=2.0:g={c['nasal_g']},"
            f"equalizer=f={c['pres_f']}:width_type=q:width=1.4:g={c['pres_g']},"
            f"equalizer=f=11500:width_type=q:width=0.8:g={c['air_g']},"
            f"deesser=i={c['deess']}:m=0.5:f=0.5:s=o,"
            f"acompressor=threshold=-14dB:ratio=3.8:attack=3:release=55:makeup=1.5dB,"
            f"acompressor=threshold=-20dB:ratio=2.3:attack=18:release=160:makeup=1.8dB,"
            f"aformat=sample_fmts=flt:sample_rates=48000:channel_layouts=stereo,"
            f"asplit=3[vdry][vrev_in][vsc]"
        ),
        "[1:a]aformat=sample_fmts=flt:sample_rates=48000:channel_layouts=stereo[ir_a]",
    ]

    if back_idx is not None:
        # Backing harmonies: HPF + warm LPF + stereo width expansion (sides open, center clear for lead!)
        # Also feed a gentle slice into the same studio reverb so lead & backing share one acoustic space!
        fc.append(
            f"[{back_idx}:a]aformat=sample_fmts=flt:sample_rates=48000:channel_layouts=stereo,"
            f"volume={back_trim_db:.2f}dB,"
            f"highpass=f=180:poles=2,lowpass=f=5800,"
            f"stereotools=mlev=0.72:slev=1.28,"
            f"aformat=sample_fmts=flt:sample_rates=48000:channel_layouts=stereo,"
            f"asplit=2[bdry][brev_send]"
        )
        fc.append(
            "[vrev_in][brev_send]amix=inputs=2:duration=longest:weights=1 0.45,volume=1.45,"
            "aformat=sample_fmts=flt:sample_rates=48000:channel_layouts=stereo[rev_sum]"
        )
    else:
        fc.append("[vrev_in]anull[rev_sum]")

    # True Partitioned FFT Convolution Reverb (afir)
    fc.append(
        f"[rev_sum][ir_a]afir=dry=0:wet=10:gtype=gn,"
        f"highpass=f=220,lowpass=f=7200,volume={c['rev_wet']:.3f},"
        f"aformat=sample_fmts=flt:sample_rates=48000:channel_layouts=stereo[vrev]"
    )

    # Combine Lead Dry + Studio Plate/Hall Reverb (+ Widened Backing Harmonies if present)
    if back_idx is not None:
        fc.append(
            "[vdry][vrev][bdry]amix=inputs=3:duration=first:dropout_transition=0,"
            "volume=3.0,aformat=sample_fmts=flt:sample_rates=48000:channel_layouts=stereo[vox_bus]"
        )
    else:
        fc.append(
            "[vdry][vrev]amix=inputs=2:duration=first:dropout_transition=0,"
            "volume=2.0,aformat=sample_fmts=flt:sample_rates=48000:channel_layouts=stereo[vox_bus]"
        )

    if inst_idx is not None:
        # Instrumental pocket EQ + subtle vocal-triggered sidechain ducking
        fc.append(
            f"[{inst_idx}:a]aformat=sample_fmts=flt:sample_rates=48000:channel_layouts=stereo,"
            f"volume={inst_trim_db:.2f}dB,"
            f"equalizer=f=3200:width_type=q:width=1.2:g={c['inst_dip']},"
            f"aformat=sample_fmts=flt:sample_rates=48000:channel_layouts=stereo[inst_eq]"
        )
        fc.append(
            f"[inst_eq][vsc]sidechaincompress=threshold=-22dB:ratio={c['sc_ratio']}:attack=15:release=180:makeup=1,"
            f"aformat=sample_fmts=flt:sample_rates=48000:channel_layouts=stereo[inst_duck]"
        )
        # Final Stereo Bus Glue Compressor
        fc.append(
            "[vox_bus][inst_duck]amix=inputs=2:duration=shortest:dropout_transition=0,"
            "volume=2.0,"
            "acompressor=threshold=-10dB:ratio=1.5:attack=25:release=180:makeup=1dB[out]"
        )
    else:
        fc.append("[vsc]anullsink")
        fc.append(
            "[vox_bus]acompressor=threshold=-10dB:ratio=1.5:attack=25:release=180:makeup=1dB[out]"
        )

    rc, _, err = _run_ffmpeg(
        ff,
        inputs + [
            "-filter_complex", ";".join(fc),
            "-map", "[out]",
            "-c:a", "pcm_f32le", "-ar", "48000", "-ac", "2",
            premaster_wav,
        ],
        work_dir,
    )
    if rc != 0 or not os.path.isfile(premaster_wav):
        raise RuntimeError(f"studio mix filtergraph failed (rc={rc}): {err[-500:]}")

    # 5) Two-pass transparent linear EBU R128 mastering (-14 LUFS, -1.0 dBTP)
    cut_out = (args.cut_output or "").strip()
    master_cut_sec = 0.0 if cut_out else max_sec
    if not _two_pass_master(ff, premaster_wav, args.output, work_dir, max_sec=master_cut_sec):
        raise RuntimeError("mastering stage failed")
    if cut_out and max_sec > 0:
        if _make_smooth_cut(ff, args.output, cut_out, max_sec, work_dir):
            log(f"[mix] smooth preview cut saved ({max_sec:.1f}s)")

    log(f"[mix] commercial studio master complete (preset={preset}, backing={'on' if back_path else 'off'})")
    return 0


def main():
    p = argparse.ArgumentParser(description="SingingPlugin Commercial Studio DSP Engine")
    sub = p.add_subparsers(dest="cmd", required=True)

    p_sep = sub.add_parser("separate")
    p_sep.add_argument("--rvc", required=True)
    p_sep.add_argument("--model", required=True)
    p_sep.add_argument("--input", required=True)
    p_sep.add_argument("--output", required=True)
    p_sep.add_argument("--device", default="auto")
    p_sep.add_argument("--tta", action="store_true")

    p_pit = sub.add_parser("analyze-pitch")
    p_pit.add_argument("--rvc", required=True)
    p_pit.add_argument("--input", required=True)
    p_pit.add_argument("--mode", default="auto")
    p_pit.add_argument("--target-f0", type=float, default=260.0)

    p_mix = sub.add_parser("mix")
    p_mix.add_argument("--lead", required=True)
    p_mix.add_argument("--inst", default="")
    p_mix.add_argument("--backing", default="")
    p_mix.add_argument("--preset", default="studio")
    p_mix.add_argument("--vocal-gain-db", type=float, default=0.0)
    p_mix.add_argument("--inst-pitch", type=int, default=0)
    p_mix.add_argument("--max-sec", type=float, default=0.0)
    p_mix.add_argument("--cut-output", default="")
    p_mix.add_argument("--ffmpeg", required=True)
    p_mix.add_argument("--output", required=True)

    args = p.parse_args()
    if args.cmd == "separate":
        return cmd_separate(args)
    if args.cmd == "analyze-pitch":
        return cmd_analyze_pitch(args)
    if args.cmd == "mix":
        return cmd_mix(args)
    return 2


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception:
        traceback.print_exc()
        sys.exit(1)
