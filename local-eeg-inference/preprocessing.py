"""
Canonical EEG preprocessing pipeline applied once before any model runs.

Pipeline (executed in order on the channels x time matrix):
    1. Bandpass filter      : 0.5 - 40 Hz, 4th-order Butterworth, zero-phase (filtfilt)
    2. Notch filter         : 50 Hz line noise, Q = 30, zero-phase (filtfilt)
    3. Per-channel z-score  : (x - mean) / std with epsilon guard for flat channels

This module is intentionally framework-agnostic; it takes and returns a 2D
numpy float32 array of shape (n_channels, n_times). Per-model channel and
time-window adaptation happens AFTER this pipeline in run_inference.py.
"""
from __future__ import annotations

from typing import Optional

import numpy as np

try:
    from scipy.signal import butter, filtfilt, iirnotch  # type: ignore
    _HAS_SCIPY = True
except ImportError:  # pragma: no cover
    _HAS_SCIPY = False


BANDPASS_LOW_HZ = 0.5
BANDPASS_HIGH_HZ = 40.0
BANDPASS_ORDER = 4
NOTCH_FREQ_HZ = 50.0
NOTCH_QUALITY = 30.0
ZSCORE_EPS = 1e-8


def bandpass_filter(
    x: np.ndarray,
    fs: int,
    low_hz: float = BANDPASS_LOW_HZ,
    high_hz: float = BANDPASS_HIGH_HZ,
    order: int = BANDPASS_ORDER,
) -> np.ndarray:
    if not _HAS_SCIPY:
        return x
    nyq = 0.5 * fs
    low = max(low_hz / nyq, 1e-4)
    high = min(high_hz / nyq, 0.999)
    if not (0.0 < low < high < 1.0):
        return x
    b, a = butter(order, [low, high], btype="band")
    n_times = x.shape[-1]
    padlen = min(3 * max(len(a), len(b)), max(n_times - 1, 0))
    if padlen <= 0:
        return x
    return filtfilt(b, a, x, axis=-1, padlen=padlen).astype(np.float32, copy=False)


def notch_filter(
    x: np.ndarray,
    fs: int,
    freq_hz: float = NOTCH_FREQ_HZ,
    quality: float = NOTCH_QUALITY,
) -> np.ndarray:
    if not _HAS_SCIPY:
        return x
    nyq = 0.5 * fs
    if not (0.0 < freq_hz < nyq):
        return x
    b, a = iirnotch(freq_hz / nyq, quality)
    n_times = x.shape[-1]
    padlen = min(3 * max(len(a), len(b)), max(n_times - 1, 0))
    if padlen <= 0:
        return x
    return filtfilt(b, a, x, axis=-1, padlen=padlen).astype(np.float32, copy=False)


def zscore_per_channel(x: np.ndarray, eps: float = ZSCORE_EPS) -> np.ndarray:
    mean = x.mean(axis=-1, keepdims=True)
    std = x.std(axis=-1, keepdims=True)
    return ((x - mean) / (std + eps)).astype(np.float32, copy=False)


def preprocess(
    x: np.ndarray,
    fs: int = 250,
    *,
    apply_bandpass: bool = True,
    apply_notch: bool = True,
    apply_zscore: bool = True,
) -> np.ndarray:
    """
    Run the canonical preprocessing pipeline on a channels x time matrix.

    Parameters
    ----------
    x  : 2D numpy array, shape (n_channels, n_times), dtype float32 (cast if needed)
    fs : sampling rate in Hz (default 250)

    Returns
    -------
    Preprocessed array, same shape as input, dtype float32.
    """
    if x.ndim != 2:
        raise ValueError(f"preprocess expects 2D (channels, time); got shape {x.shape}")
    out = np.ascontiguousarray(x, dtype=np.float32)
    if apply_bandpass:
        out = bandpass_filter(out, fs=fs)
    if apply_notch:
        out = notch_filter(out, fs=fs)
    if apply_zscore:
        out = zscore_per_channel(out)
    return out


def pipeline_description(fs: int = 250) -> dict:
    """Structured description of the active pipeline (returned in inference JSON)."""
    return {
        "bandpass_hz": [BANDPASS_LOW_HZ, BANDPASS_HIGH_HZ],
        "bandpass_order": BANDPASS_ORDER,
        "notch_hz": NOTCH_FREQ_HZ,
        "notch_quality": NOTCH_QUALITY,
        "zscore_per_channel": True,
        "sample_rate_hz": fs,
        "scipy_available": _HAS_SCIPY,
    }


def scipy_available() -> bool:
    return _HAS_SCIPY


__all__ = [
    "preprocess",
    "bandpass_filter",
    "notch_filter",
    "zscore_per_channel",
    "pipeline_description",
    "scipy_available",
]
