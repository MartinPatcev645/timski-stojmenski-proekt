"""
Local inference entry point for SeismicEEGAnalyzer (ModelA / ModelB / ModelC).

Aspirational Hub ids (EEGFormer, UniMSE-EEG, braindecode/EEGNetv4_MI-combined) are not
hosted on Hugging Face serverless hf-inference. This script runs honest local equivalents:
    ModelA -> braindecode/biot-pretrained-prest-16chs   (BIOT transformer)
    ModelB -> braindecode/codebrain-pretrained          (CodeBrain encoder)
    ModelC -> PierreGtch/EEGNetv4 (BNCI2014001 variant) (EEGNetv4 motor imagery)

Pipeline:
    1. Load canonical 22 x 1000 channels-x-time matrix from JSON input.
    2. Apply preprocessing (bandpass 0.5-40 Hz, notch 50 Hz, per-channel z-score).
    3. Resize to each model's native (channels, samples) shape.
    4. Run inference and return label + class_index + per-class probability map.
"""
from __future__ import annotations

import argparse
import json
import os
import pickle
import sys
import time
from typing import List, Optional

import numpy as np
import torch

try:
    from preprocessing import preprocess, pipeline_description, scipy_available
except ImportError:  # pragma: no cover
    from .preprocessing import preprocess, pipeline_description, scipy_available  # type: ignore


DEGRADED_CONFIDENCE_FLOOR = 0.10


def _load_input(path: str) -> np.ndarray:
    with open(path, encoding="utf-8") as f:
        data = json.load(f)
    if isinstance(data, dict) and "inputs" in data:
        data = data["inputs"]
    arr = np.asarray(data, dtype=np.float32)
    if arr.ndim != 2:
        raise ValueError(f"Expected 2D channel x time array, got shape {arr.shape}")
    return arr


def _emit(result: dict) -> None:
    print(json.dumps(result, indent=2))


def _fail(model_key: str, message: str, elapsed_ms: int = 0) -> None:
    _emit(
        {
            "success": False,
            "status": "Failed",
            "model_key": model_key,
            "error": message,
            "latency_ms": elapsed_ms,
            "inference_mode": "local",
        }
    )
    sys.exit(1)


def _resize_channels_time(x: np.ndarray, n_chans: int, n_times: int) -> np.ndarray:
    ch, t = x.shape
    out = np.zeros((n_chans, n_times), dtype=np.float32)
    use_ch = min(ch, n_chans)
    use_t = min(t, n_times)
    out[:use_ch, :use_t] = x[:use_ch, :use_t]
    if use_t < n_times and use_ch > 0:
        out[:use_ch, use_t:] = x[:use_ch, use_t - 1 : use_t]
    return out


def _parse_labels(labels_arg: Optional[str]) -> List[str]:
    if not labels_arg:
        return []
    labels_arg = labels_arg.strip()
    if not labels_arg:
        return []
    try:
        parsed = json.loads(labels_arg)
        if isinstance(parsed, list):
            return [str(s) for s in parsed]
    except json.JSONDecodeError:
        pass
    return [s.strip() for s in labels_arg.split(",") if s.strip()]


def _label_for(index: int, labels: List[str]) -> str:
    if 0 <= index < len(labels):
        return labels[index]
    return f"class_{index}"


def _build_prob_map(probs: torch.Tensor, labels: List[str]) -> List[dict]:
    items: List[dict] = []
    for i, p in enumerate(probs.tolist()):
        items.append({"class": _label_for(i, labels), "p": round(float(p), 4)})
    return items


def _determine_status(
    confidence: float,
    probs_len: int,
    expected_classes: Optional[int],
    adapter_warning: bool,
) -> str:
    if confidence < DEGRADED_CONFIDENCE_FLOOR:
        return "Fallback"
    if probs_len == 0:
        return "Fallback"
    if expected_classes is not None and probs_len != expected_classes:
        return "Fallback"
    if adapter_warning:
        return "Fallback"
    return "Success"


def run_model_a(x: np.ndarray, labels: List[str]) -> dict:
    """ModelA -> BIOT-PREST-16ch (transformer feature extraction proxy)."""
    from braindecode.models import BIOT

    t0 = time.perf_counter()
    model = BIOT.from_pretrained("braindecode/biot-pretrained-prest-16chs", n_outputs=2)
    model.eval()
    n_chans = int(model.n_chans)
    n_times = int(model.n_times)
    adapter_warning = (x.shape[0] < n_chans) or (x.shape[1] < n_times)
    adapted = _resize_channels_time(x, n_chans, n_times)
    batch = torch.from_numpy(adapted).unsqueeze(0)
    with torch.no_grad():
        logits = model(batch)
        probs = torch.softmax(logits, dim=1).squeeze(0)
    pred = int(probs.argmax())
    confidence = float(probs[pred])
    elapsed = int((time.perf_counter() - t0) * 1000)
    label = _label_for(pred, labels)
    return {
        "success": True,
        "status": _determine_status(confidence, len(probs), len(labels) or None, adapter_warning),
        "model_key": "ModelA",
        "label": label,
        "class_index": pred,
        "confidence": round(confidence, 4),
        "all_class_probs": _build_prob_map(probs, labels),
        "local_checkpoint": "braindecode/biot-pretrained-prest-16chs",
        "architecture_role": "transformer_feature_extraction",
        "input_shape_used": [n_chans, n_times],
        "adapter_warning": adapter_warning,
        "latency_ms": elapsed,
        "inference_mode": "local",
        "note": "EEGFormer is not on hf-inference; BIOT transformer used locally as comparable embeddings/classifier.",
    }


def run_model_b(x: np.ndarray, labels: List[str]) -> dict:
    """ModelB -> CodeBrain pretrained encoder (UniMSE-EEG proxy)."""
    from braindecode.models import CodeBrain

    t0 = time.perf_counter()
    model = CodeBrain.from_pretrained("braindecode/codebrain-pretrained")
    model.eval()
    n_chans = int(model.n_chans)
    n_times = int(model.n_times)
    adapter_warning = (x.shape[0] < n_chans) or (x.shape[1] < n_times)
    adapted = _resize_channels_time(x, n_chans, n_times)
    batch = torch.from_numpy(adapted).unsqueeze(0)
    with torch.no_grad():
        logits = model(batch)
        probs = torch.softmax(logits, dim=1).squeeze(0)
    pred = int(probs.argmax())
    confidence = float(probs[pred])
    elapsed = int((time.perf_counter() - t0) * 1000)
    label = _label_for(pred, labels)
    return {
        "success": True,
        "status": _determine_status(confidence, len(probs), len(labels) or None, adapter_warning),
        "model_key": "ModelB",
        "label": label,
        "class_index": pred,
        "confidence": round(confidence, 4),
        "all_class_probs": _build_prob_map(probs, labels),
        "local_checkpoint": "braindecode/codebrain-pretrained",
        "architecture_role": "multimodal_encoder_classification",
        "input_shape_used": [n_chans, n_times],
        "adapter_warning": adapter_warning,
        "latency_ms": elapsed,
        "inference_mode": "local",
        "note": "UniMSE-EEG is not on hf-inference; CodeBrain used locally as comparable pretrained encoder.",
    }


def run_model_c(x: np.ndarray, labels: List[str]) -> dict:
    """ModelC -> PierreGtch/EEGNetv4 BNCI2014001 (4-class motor imagery)."""
    from braindecode.models import EEGNet
    from huggingface_hub import hf_hub_download

    t0 = time.perf_counter()
    repo = "PierreGtch/EEGNetv4"
    variant = "EEGNetv4_BNCI2014001"
    path_kwargs = hf_hub_download(repo_id=repo, filename=f"{variant}/kwargs.pkl")
    path_params = hf_hub_download(repo_id=repo, filename=f"{variant}/model-params.pkl")
    with open(path_kwargs, "rb") as f:
        kwargs = pickle.load(f)
    legacy = kwargs["module_kwargs"]
    n_chans = legacy["in_chans"]
    n_times = legacy["input_window_samples"]
    n_classes = legacy["n_classes"]
    model = EEGNet(
        n_chans=n_chans,
        n_outputs=n_classes,
        n_times=n_times,
        drop_prob=legacy.get("drop_prob", 0.25),
    )
    state = torch.load(path_params, map_location="cpu", weights_only=True)
    if "conv_spatial.weight" in state:
        state["conv_spatial.parametrizations.weight.original"] = state.pop(
            "conv_spatial.weight"
        )
    model.load_state_dict(state, strict=True)
    model.eval()
    adapter_warning = (x.shape[0] < n_chans) or (x.shape[1] < n_times)
    adapted = _resize_channels_time(x, n_chans, n_times)
    batch = torch.from_numpy(adapted).unsqueeze(0)
    with torch.no_grad():
        logits = model(batch)
        probs = torch.softmax(logits, dim=1).squeeze(0)
    pred = int(probs.argmax())
    confidence = float(probs[pred])
    elapsed = int((time.perf_counter() - t0) * 1000)
    label = _label_for(pred, labels)
    return {
        "success": True,
        "status": _determine_status(confidence, len(probs), len(labels) or n_classes, adapter_warning),
        "model_key": "ModelC",
        "label": label,
        "class_index": pred,
        "confidence": round(confidence, 4),
        "all_class_probs": _build_prob_map(probs, labels),
        "local_checkpoint": f"{repo}/{variant}",
        "architecture_role": "cnn_motor_imagery",
        "input_shape_used": [n_chans, n_times],
        "adapter_warning": adapter_warning,
        "latency_ms": elapsed,
        "inference_mode": "local",
        "note": (
            "Hub id braindecode/EEGNetv4_MI-combined is not on serverless inference; "
            "using PierreGtch/EEGNetv4 (BNCI2014001) locally."
        ),
    }


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--model", required=True, choices=["ModelA", "ModelB", "ModelC"])
    parser.add_argument("--input", required=True, help="Path to JSON float[][] or {inputs: ...}")
    parser.add_argument(
        "--labels",
        default="",
        help="Comma-separated or JSON array of class labels for this model.",
    )
    parser.add_argument(
        "--fs",
        type=int,
        default=250,
        help="Sample rate in Hz for preprocessing filters (default 250).",
    )
    parser.add_argument(
        "--skip-preprocessing",
        action="store_true",
        help="Skip the preprocessing pipeline (for debugging / parity tests).",
    )
    args = parser.parse_args()

    token = os.environ.get("HF_TOKEN")
    if token:
        try:
            from huggingface_hub import login

            login(token=token, add_to_git_credential=False)
        except Exception:
            pass

    try:
        x_raw = _load_input(args.input)
    except Exception as ex:
        _fail(args.model, f"Invalid input file: {ex}")
        return

    try:
        x = x_raw if args.skip_preprocessing else preprocess(x_raw, fs=args.fs)
    except Exception as ex:
        _fail(args.model, f"Preprocessing failed: {ex}")
        return

    labels = _parse_labels(args.labels)

    runners = {
        "ModelA": run_model_a,
        "ModelB": run_model_b,
        "ModelC": run_model_c,
    }
    try:
        result = runners[args.model](x, labels)
        result["preprocessing"] = pipeline_description(args.fs)
        result["preprocessing"]["applied"] = not args.skip_preprocessing
        result["preprocessing"]["scipy_available"] = scipy_available()
        result["canonical_input_shape"] = list(x_raw.shape)
        _emit(result)
    except Exception as ex:
        _fail(args.model, str(ex))


if __name__ == "__main__":
    main()
