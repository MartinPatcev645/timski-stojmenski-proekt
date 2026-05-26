# SeismicEEGAnalyzer

Professional .NET 8 console application that compares three Hugging Face EEG models using Microsoft Semantic Kernel orchestration and generates a structured 5-page PDF report.

## Features

- Loads and invokes three EEG models via local Python inference (default) or Hugging Face Inference API:
  - **RunEEGFormer** — [Alaa-Lab/EEGFormer](https://huggingface.co/Alaa-Lab/EEGFormer) (local: `braindecode/biot-pretrained-prest-16chs`)
  - **RunUniMSEEEG** — [DL4mHealth/UniMSE-EEG](https://huggingface.co/DL4mHealth/UniMSE-EEG) (local: `braindecode/codebrain-pretrained`)
  - **RunEEGNetv4** — [braindecode/EEGNetv4_MI-combined](https://huggingface.co/braindecode/EEGNetv4_MI-combined) (local: `PierreGtch/EEGNetv4` BNCI2014001)
- Runs all models in parallel through Semantic Kernel `EEGComparisonPlugin` (`Task.WhenAll`)
- Applies a shared Python preprocessing pipeline: bandpass 0.5–40 Hz, notch 50 Hz, per-channel z-score
- Maps class indices to human-readable motor imagery labels (per-model maps in `appsettings.json`)
- Ensemble voting: majority vote when 2+ models agree; highest-confidence fallback when all disagree
- Compares latency, label agreement, confidence spread, and parallel vs sequential speedup
- Generates natural-language analysis via Hugging Face text generation (Semantic Kernel)
- Exports a 5-page narrative PDF to `./output/` — cover, methodology, results (with probability table), analysis (ensemble + architecture comparison), appendix

## Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Python 3.10+ with `braindecode`, `torch`, `huggingface_hub`, and `scipy`
- Hugging Face account and API token ([create token](https://huggingface.co/settings/tokens))

## Setup

1. Clone or open this project folder.

2. Configure your Hugging Face token:

   ```powershell
   $env:HF_TOKEN = "hf_paste_your_real_token_here"
   ```

3. Set up the Python venv:

   ```powershell
   cd local-eeg-inference
   python -m venv .venv
   .\.venv\Scripts\pip install braindecode torch huggingface_hub scipy
   ```

4. Build and run:

   ```powershell
   cd SeismicEEGAnalyzer
   dotnet restore
   dotnet build
   dotnet run
   ```

## Expected Output

- Console logs for each model: predicted label, confidence, latency, status
- Parallel execution speedup metrics (sequential estimate vs wall-clock)
- Ensemble verdict logged after comparison
- PDF path printed at the end, e.g.:
  ```
  PDF report: C:\...\output\EEGComparisonReport_20260525_143022.pdf
  ```

## Configuration

All settings are in `appsettings.json`:

| Section | Purpose |
|---------|---------|
| `Inference` | Mode (`Local` or `HuggingFaceRouter`), Python path, timeout (600s) |
| `Models` | Model IDs, local checkpoints, class labels, architecture metadata |
| `EegInput` | Channel count (22), samples (1000), sample rate (250 Hz) |
| `SemanticKernel` | Summarization model and prompt template |
| `Output` | Report output directory (`./output`) |
| `Reporting` | App name, author, institution, truncation limits |

### Per-model class labels

Each model declares its own `ClassLabels` array in `appsettings.json`:

```json
"ModelC": {
  "ClassLabels": [ "Left Hand", "Right Hand", "Feet", "Tongue" ],
  "NativeTask": "4-class motor imagery (BNCI2014001)"
}
```

BIOT and CodeBrain use 2-class proxy labels; EEGNetv4 uses native BNCI2014001 MI classes.

## Project Structure

```
SeismicEEGAnalyzer/
├── Program.cs                 # Entry point, DI, orchestration
├── appsettings.json           # Configuration
├── Configuration/             # Options classes
├── Models/                    # ModelResult, ComparisonSummary, EnsembleResult
├── Services/                  # Local inference, EEG input, Python env probe
├── Plugins/                   # EEGComparisonPlugin (RunEEGFormer / RunUniMSEEEG / RunEEGNetv4)
├── Comparison/                # ComparisonAnalyzer (ensemble, parallelism metrics)
└── Reporting/                 # PdfReportGenerator — 5-page technical report (QuestPDF)

local-eeg-inference/
├── run_inference.py           # Local inference entry point
└── preprocessing.py           # Bandpass, notch, z-score pipeline
```

## Inference mode

**Default:** `"Inference": { "Mode": "Local" }` runs `local-eeg-inference/run_inference.py`.

The three configured Hub ids are **not** on serverless `hf-inference`. Local mode uses honest public equivalents documented in the report.

To use the Hugging Face router (only for models on Inference Providers), set `"Mode": "HuggingFaceRouter"`.

## PDF report (5 pages)

| Page | Content |
|------|---------|
| 1 | Cover — project name, author, institution, version, date |
| 2 | Executive summary + methodology (orchestration, preprocessing, model cards) |
| 3 | Results table (traffic-light confidence, status column), probability table, parallelism callout, charts |
| 4 | Ensemble verdict, AI analysis, architecture comparison table |
| 5 | Appendix — hardware/env (CPU, RAM, OS, Python, braindecode, scipy), model status, truncated raw JSON |

## Error handling & model status

| Status | Meaning |
|--------|---------|
| **Success** | Clean inference, confidence ≥ 10%, valid probabilities |
| **Fallback** | Inference succeeded but degraded (low confidence, shape adapter, missing probs) |
| **Failed** | Timeout (600s, process killed), non-zero exit, JSON parse error |

## Smoke test (no Hugging Face inference)

```powershell
$env:SEISMIC_PDF_SMOKE = "1"
dotnet run
```

Generates a sample PDF with mock results to verify QuestPDF layout.

## Build Verification

```powershell
dotnet build
dotnet run
```

## QuestPDF license

This project uses the [QuestPDF Community license](https://www.questpdf.com/license.html) for non-commercial use.
