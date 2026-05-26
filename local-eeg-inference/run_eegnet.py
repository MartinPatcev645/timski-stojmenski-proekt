"""
Free local inference for EEGNetv4 motor imagery.

Note: braindecode/EEGNetv4_MI-combined (used in SeismicEEGAnalyzer appsettings) is not
available on Hugging Face (no model.safetensors / repo 404). This script uses a real
public checkpoint: PierreGtch/EEGNetv4 (BNCI2014-001, 4-class MI).
"""
import json
import os
import pickle

import numpy as np
import torch
from huggingface_hub import hf_hub_download, login

# Public repo with actual weight files (pickle format)
HF_REPO = "PierreGtch/EEGNetv4"
VARIANT = "EEGNetv4_BNCI2014001"  # 3 ch, 385 samples, 4 MI classes

token = os.environ.get("HF_TOKEN")
if token:
    login(token=token, add_to_git_credential=False)

print(f"Loading {HF_REPO}/{VARIANT} ...")
path_kwargs = hf_hub_download(repo_id=HF_REPO, filename=f"{VARIANT}/kwargs.pkl")
path_params = hf_hub_download(repo_id=HF_REPO, filename=f"{VARIANT}/model-params.pkl")

with open(path_kwargs, "rb") as f:
    kwargs = pickle.load(f)

from braindecode.models import EEGNet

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
# Older checkpoints use conv_spatial.weight; braindecode 1.5 uses parametrizations.
if "conv_spatial.weight" in state:
    state["conv_spatial.parametrizations.weight.original"] = state.pop(
        "conv_spatial.weight"
    )
model.load_state_dict(state, strict=True)
model.eval()

# Synthetic demo matching this checkpoint (not 22x1000 from the .NET app)
rng = np.random.default_rng(42)
x = np.zeros((n_chans, n_times), dtype=np.float32)
for ch in range(n_chans):
    t = np.arange(n_times) / 250.0
    x[ch] = (0.3 * np.sin(2 * np.pi * 10 * t + ch * 0.1)).astype(np.float32)

batch = torch.from_numpy(x).unsqueeze(0)
with torch.no_grad():
    logits = model(batch)
    probs = torch.softmax(logits, dim=1).squeeze(0)

pred = int(probs.argmax())
confidence = float(probs[pred])

result = {
    "hub_repo": HF_REPO,
    "variant": VARIANT,
    "architecture": "EEGNetv4",
    "input_shape": [n_chans, n_times],
    "n_classes": n_classes,
    "predicted_class_index": pred,
    "confidence": round(confidence, 4),
    "all_class_probs": [round(float(p), 4) for p in probs],
    "note": (
        "SeismicEEGAnalyzer references braindecode/EEGNetv4_MI-combined, which is missing on HF. "
        "Use this result as free local Model C, or align .NET input to 3x385 for this checkpoint."
    ),
}
print(json.dumps(result, indent=2))
