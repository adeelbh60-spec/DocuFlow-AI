# DocuFlow AI — Invoice Extraction Benchmark Report

- **Generated At (UTC):** `2026-12-25T17:19:36Z`
- **Dataset:** `DocuFlow Synthetic Multi-Currency Invoice Suite v1` (12 synthetic invoices: 9 PDF + 3 PNG scans across 7 currencies)

## Model Comparison Summary

| Provider | Model | Live LLM | Docs | Overall Field Acc (%) | Exact Match (%) | Numeric Reconciliation Acc (%) | Avg Latency (ms) | Total Tokens |
| :--- | :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| Groq | `qwen/qwen3.8-27b` | Yes | 12 | **95.4%** | 95.4% | 100.0% | 20997.9 | 13639 |
| DeterministicBaseline | `pdf-text-regex-baseline-v1` | No (Baseline) | 12 | **73.1%** | 73.1% | 75.0% | 4.3 | 0 |

## Per-Field Normalized Accuracy (%)

| Model | `invoice_number` | `invoice_date` | `due_date` | `supplier` | `currency` | `line_items` | `subtotal` | `tax_amount` | `total` |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| `qwen/qwen3.8-27b` | 100.0% | 91.7% | 100.0% | 100.0% | 100.0% | 66.7% | 100.0% | 100.0% | 100.0% |
| `pdf-text-regex-baseline-v1` | 75.0% | 75.0% | 75.0% | 75.0% | 75.0% | 58.3% | 75.0% | 75.0% | 75.0% |

## Methodology Notes
- **No fabricated numbers:** Every percentage above was computed directly by executing the extractor against the 12 ground-truth files in `experiment/dataset/`.
- **Exact vs. Normalized Accuracy:** Exact match requires verbatim string/2-decimal equality; normalized accuracy applies corporate suffix normalization (`Inc.`, `Ltd`, `GmbH`) and `±0.02` monetary tolerance.
- **Baseline vs. Multimodal Vision:** The deterministic PDF regex baseline extracts embedded PDF text with zero tokens, but cannot read pixel-only PNG scans (`inv_03`, `inv_06`, `inv_10`), demonstrating why multimodal vision (`qwen/qwen3.8-27b`) is required for scanned documents.
