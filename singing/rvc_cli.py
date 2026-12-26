r"""RVC 推理入口（给 singing 插件用）—— 商用级精修版（适配 20260718 新版结构）

特性：
  - 自动修复 RVC 2026 支持的音高算法（rmvpe / fcpe / pm；旧配置 harvest 自动兼容映射至 fcpe）
  - 干声前置精修：去直流偏置 + 55Hz 次声高通 + -1.0 dBFS 柔和归一化，喂给 HuBERT/RMVPE 更稳定
  - 后置静音门控（Envelope-Guided Interlude Gate）：按原唱干声包络平滑衰减纯间奏底噪/幻觉气声，
    保留全部自然换气与尾音，绝不误切咬字
  - soxr VHQ 48kHz 录音棚级重采样 + 逐采样长度对齐，整首歌零飘移
"""
import argparse
import hashlib
import math
import os
import shutil
import sys
import tempfile
import traceback
import uuid

# 先记录原始工作目录与命令行参数（configs.config 的 Config() 会用 argparse 解析 sys.argv，必须先清空）
ORIG_CWD = os.getcwd()
CLI_ARGV = sys.argv[1:]
sys.argv = sys.argv[:1]

# 尽早解析 --rvc（在 chdir 之前按原始工作目录转成绝对路径）
_early = argparse.ArgumentParser(add_help=False)
_early.add_argument("--rvc", default="")
_known, _ = _early.parse_known_args(CLI_ARGV)
HERE = os.path.abspath(_known.rvc) if _known.rvc else os.path.dirname(os.path.abspath(__file__))
if not os.path.isdir(HERE):
    print("[error] --rvc 指向的目录不存在: " + HERE, flush=True)
    sys.exit(2)
os.chdir(HERE)
sys.path.insert(0, HERE)

# 新版用环境变量定位模型/索引/rmvpe 目录，必须在 import 之前设置
os.environ.setdefault("index_root", "logs")
os.environ.setdefault("outside_index_root", "assets/indices")
os.environ.setdefault("rmvpe_root", "assets/rmvpe")
# 新版默认开 CUDA Graph，实测在 4060 上极慢（一首歌十几分钟），这里默认关掉
os.environ.setdefault("RVC_CUDA_GRAPH", "0")


def log(*a):
    print(*a, flush=True)


def resolve_orig_path(p):
    """按 chdir 之前的原始工作目录解析相对路径，防止相对路径在 chdir(HERE) 后失效"""
    if not p:
        return ""
    if os.path.isabs(p):
        return os.path.normpath(p)
    return os.path.normpath(os.path.join(ORIG_CWD, p))


def _is_ascii(s):
    try:
        s.encode("ascii")
        return True
    except UnicodeEncodeError:
        return False


def _pick_ascii_temp_dir():
    """选择纯 ASCII 临时目录，避免 Windows 中文用户名导致 %TEMP% 同样含非 ASCII 字符"""
    candidates = [
        os.path.join(tempfile.gettempdir(), "rvc_cli_tmp"),
        os.path.join(HERE, "_tmp_ascii"),
    ]
    drive, _ = os.path.splitdrive(HERE)
    if drive:
        candidates.append(os.path.join(drive + os.sep, "rvc_cli_tmp"))
    for d in candidates:
        if _is_ascii(d):
            try:
                os.makedirs(d, exist_ok=True)
                return d
            except Exception:
                continue
    fallback = os.path.join(tempfile.gettempdir(), "rvc_cli_tmp")
    os.makedirs(fallback, exist_ok=True)
    return fallback


def ascii_copy(path):
    """faiss / 底层 C++ 音频库打不开含中文的路径，先按路径哈希复制到纯 ASCII 目录再用（避免同名碰撞）"""
    if not path or not os.path.exists(path):
        return path
    if _is_ascii(path):
        return path
    try:
        d = _pick_ascii_temp_dir()
        abs_p = os.path.abspath(path)
        key = hashlib.sha1(abs_p.encode("utf-8", "ignore")).hexdigest()[:12]
        ext = os.path.splitext(abs_p)[1]
        dst = os.path.join(d, "f_" + key + ext)
        need_copy = True
        if os.path.exists(dst):
            try:
                if (os.path.getsize(dst) == os.path.getsize(abs_p)
                        and int(os.path.getmtime(dst)) >= int(os.path.getmtime(abs_p))):
                    need_copy = False
            except Exception:
                need_copy = True
        if need_copy:
            shutil.copy2(abs_p, dst)
        log("[path] 非 ASCII 路径已映射到 " + dst)
        return dst
    except Exception:
        return path


def _precondition_vocal(src_path, work_tmp_dir):
    """DC offset removal + 55Hz sub-rumble filter + gentle -1 dBFS normalization for clean RVC input."""
    import numpy as np
    import soundfile as sf
    from scipy import signal

    data, sr = sf.read(src_path, dtype="float32", always_2d=True)
    mono = data.mean(axis=1)
    orig_dur = len(mono) / float(sr)

    # Remove DC offset & subsonic rumble below 55Hz
    mono = mono - float(np.mean(mono))
    sos = signal.butter(4, 55.0, btype="high", fs=sr, output="sos")
    mono = signal.sosfiltfilt(sos, mono).astype(np.float32)

    peak = float(np.max(np.abs(mono))) if len(mono) else 0.0
    if peak > 1e-4:
        target_peak = 10.0 ** (-1.0 / 20.0)  # -1.0 dBFS
        if peak < target_peak * 0.6 or peak > 0.98:
            mono = mono * (target_peak / peak)

    clean_name = "_rvc_in_clean_%d_%s.wav" % (os.getpid(), uuid.uuid4().hex[:8])
    clean_path = os.path.join(work_tmp_dir, clean_name)
    sf.write(clean_path, mono, sr, subtype="FLOAT")
    return clean_path, mono, sr, orig_dur


def _apply_envelope_gate(out_audio, out_sr, ref_mono, ref_sr):
    """Smoothly suppress pure-interlude RVC noise/hallucinations using original dry vocal envelope."""
    import numpy as np

    # Compute 10ms frame RMS on original dry vocal
    hop = max(1, int(ref_sr * 0.01))
    win = max(hop * 2, int(ref_sr * 0.03))
    n_frames = max(1, 1 + max(0, len(ref_mono) - win) // hop)
    rms = np.empty(n_frames, dtype=np.float32)
    for i in range(n_frames):
        seg = ref_mono[i * hop : i * hop + win]
        rms[i] = math.sqrt(float(np.mean(seg * seg)) + 1e-12)

    peak_rms = float(np.max(rms)) if len(rms) else 0.0
    if peak_rms < 1e-4:
        return out_audio

    # Soft knee threshold: open fully above -36 dB below vocal peak, gently attenuate below -46 dB
    hi_th = max(peak_rms * (10.0 ** (-36.0 / 20.0)), 10.0 ** (-48.0 / 20.0))
    lo_th = hi_th * (10.0 ** (-12.0 / 20.0))
    floor_gain = 10.0 ** (-38.0 / 20.0)  # -38 dB floor during silent interludes

    raw_gain = np.clip((rms - lo_th) / max(1e-9, (hi_th - lo_th)), 0.0, 1.0)
    raw_gain = floor_gain + (1.0 - floor_gain) * (raw_gain * raw_gain)

    # Lookahead hold (40ms before onset so initial consonants never get clipped!) + smooth release (240ms)
    look_frames = 4
    if look_frames > 0 and len(raw_gain) > look_frames:
        padded = np.pad(raw_gain, (0, look_frames), mode="edge")
        raw_gain = np.maximum.reduce([padded[k : k + len(raw_gain)] for k in range(look_frames + 1)])

    # Asymmetric attack (25ms) / release (240ms) smoothing
    att_a = math.exp(-0.01 / 0.025)
    rel_a = math.exp(-0.01 / 0.240)
    env = np.empty_like(raw_gain)
    cur = float(raw_gain[0])
    for i in range(len(raw_gain)):
        g = float(raw_gain[i])
        if g > cur:
            cur = att_a * cur + (1.0 - att_a) * g
        else:
            cur = rel_a * cur + (1.0 - rel_a) * g
        env[i] = cur

    x_old = np.linspace(0.0, 1.0, len(env), dtype=np.float64)
    x_new = np.linspace(0.0, 1.0, len(out_audio), dtype=np.float64)
    gain_curve = np.interp(x_new, x_old, env).astype(np.float32)
    return (out_audio * gain_curve).astype(np.float32)


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--rvc", default="")
    p.add_argument("--input", required=True)
    p.add_argument("--output", required=True)
    p.add_argument("--model", required=True)
    p.add_argument("--pitch", type=int, default=0)
    p.add_argument("--f0method", default="rmvpe")
    p.add_argument("--index", default="")
    p.add_argument("--index-rate", type=float, default=0.35)
    p.add_argument("--protect", type=float, default=0.33)
    p.add_argument("--rms", type=float, default=0.25)
    p.add_argument("--target-sr", type=int, default=48000)
    p.add_argument("--no-gate", action="store_true")
    p.add_argument("--device", default="")
    p.add_argument("--half", default="auto", choices=["auto", "true", "false"])
    args = p.parse_args(CLI_ARGV)

    input_abs = resolve_orig_path(args.input)
    output_abs = resolve_orig_path(args.output)
    model_abs = resolve_orig_path(args.model)
    index_abs = resolve_orig_path(args.index) if args.index else ""

    if not os.path.exists(input_abs):
        raise RuntimeError("输入文件不存在: " + input_abs)
    if not os.path.exists(model_abs):
        raise RuntimeError("模型文件不存在: " + model_abs)

    # RVC 2026 only supports rmvpe / fcpe / pm; gracefully remap legacy harvest -> fcpe
    f0method = (args.f0method or "rmvpe").strip().lower()
    if f0method == "harvest":
        log("[warn] RVC 2026 不支持 harvest，已自动切换为更精准的 fcpe")
        f0method = "fcpe"
    if f0method not in ("rmvpe", "fcpe", "pm"):
        log("[warn] 未知 f0method=" + f0method + "，改用 rmvpe")
        f0method = "rmvpe"

    index_rate = max(0.0, min(1.0, float(args.index_rate)))
    protect = max(0.0, min(0.5, float(args.protect)))
    rms = max(0.0, min(1.0, float(args.rms)))

    import numpy as np
    import soundfile as sf

    # Pre-condition dry lead vocal in ASCII temp dir
    tmp_dir = _pick_ascii_temp_dir()
    clean_in = None
    try:
        clean_in, ref_mono, ref_sr, orig_dur = _precondition_vocal(input_abs, tmp_dir)
        model_safe = ascii_copy(model_abs)

        os.environ["weight_root"] = os.path.dirname(model_safe)
        sid = os.path.basename(model_safe)

        try:
            import torch  # noqa: F401
            if args.device:
                os.environ["RVC_DEVICE"] = args.device
            from configs.config import Config
            from infer.vc.modules import VC
        except Exception:
            traceback.print_exc()
            return 1

        config = Config()
        if args.half == "true":
            config.is_half = True
        elif args.half == "false":
            config.is_half = False
        log("[config] device=%s  半精度=%s  f0=%s  index=%.2f  protect=%.2f  rms=%.2f"
            % (config.device, config.is_half, f0method, index_rate, protect, rms))

        vc = VC(config)
        vc.get_vc(sid)
        log("[model] 已加载 %s  采样率 %d  版本 %s  f0 %d"
            % (sid, vc.tgt_sr, vc.version, vc.if_f0))

        index = index_abs
        if index and not os.path.exists(index):
            log("[warn] index 不存在，忽略: " + index)
            index = ""
        if index:
            index = ascii_copy(index)

        info, (sr, audio) = vc.vc_single(
            0, clean_in, args.pitch, f0method, index,
            index_rate, 0, rms, protect,
        )
        log(info)
        if audio is None:
            log("[error] 推理没有产出音频")
            return 1

        # Convert int16 RVC output to float32 for clean studio post-processing
        if audio.dtype == np.int16:
            audio_f = (audio.astype(np.float32) / 32768.0)
        else:
            audio_f = audio.astype(np.float32)

        # Resample cleanly via soxr VHQ to 48000 Hz studio standard
        out_sr = int(args.target_sr) if args.target_sr and args.target_sr >= 16000 else int(sr)
        if int(sr) != out_sr:
            try:
                import soxr
                audio_f = soxr.resample(audio_f, int(sr), out_sr, quality="VHQ").astype(np.float32)
            except Exception:
                import librosa
                audio_f = librosa.resample(audio_f, orig_sr=int(sr), target_sr=out_sr).astype(np.float32)

        # Sample-lock duration to original dry vocal so mix never drifts
        target_len = int(round(orig_dur * out_sr))
        if target_len > 0:
            if len(audio_f) > target_len:
                audio_f = audio_f[:target_len]
            elif len(audio_f) < target_len:
                audio_f = np.pad(audio_f, (0, target_len - len(audio_f)), mode="constant")

        # Apply envelope-guided interlude silence gate to remove RVC floor artifacts
        if not args.no_gate:
            try:
                audio_f = _apply_envelope_gate(audio_f, out_sr, ref_mono, ref_sr)
            except Exception as exc:
                log("[warn] interlude gate skipped: " + str(exc))

        # Gentle safety peak ceiling (-0.5 dBFS) in 32-bit float intermediate WAV
        peak = float(np.max(np.abs(audio_f))) if len(audio_f) else 0.0
        if peak > 0.944:
            audio_f = audio_f * (0.944 / peak)

        os.makedirs(os.path.dirname(output_abs) or ".", exist_ok=True)
        sf.write(output_abs, audio_f, out_sr, subtype="FLOAT")
        log("[done] 写出 %s  (%.1f 秒 @ %d Hz)" % (output_abs, len(audio_f) / float(out_sr), out_sr))
        return 0
    finally:
        try:
            if clean_in and os.path.exists(clean_in):
                os.remove(clean_in)
        except Exception:
            pass


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception:
        traceback.print_exc()
        sys.exit(1)
