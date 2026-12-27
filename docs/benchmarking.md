# DocuFlow AI — AI Evaluation & Benchmarking Methodology

## 1. Overview & Honesty Principles

DocuFlow AI strictly separates four distinct operational and quality signals:

1. **API Processing Success Rate:** Percentage of extraction requests that returned syntactically valid JSON conforming to `ExtractedInvoiceSchema`. *A 100% processing success rate does NOT guarantee extraction accuracy.*
2. **Deterministic Validation Pass Rate:** Percentage of extracted invoices that passed internal mathematical reconciliation (`InvoiceBusinessValidator`: line-item arithmetic, subtotal sum, grand total reconciliation, ISO dates, and duplicate checks).
3. **Model-Reported Confidence:** Intentionally excluded as an accuracy metric because autoregressive LLM self-reported confidence scores are uncalibrated.
4. **Measured Ground-Truth Field Accuracy:** True field-by-field accuracy computed by comparing extracted JSON outputs against labeled ground-truth JSON files in `experiment/dataset/ground_truth/`.

No benchmark numbers in this repository are fabricated. Every metric in `experiment/results/latest_benchmark.json` and `experiment/results/latest_benchmark.md` is produced directly by running `experiment/evaluate.py`.

---

## 2. Synthetic Ground-Truth Evaluation Dataset

Generated deterministically via `experiment/generate_dataset.py` into `experiment/dataset/` (12 fictional business invoices, zero personal or confidential data):

| ID | Format | Currency | Line Items | Key Structural Variations |
| :--- | :---: | :---: | :---: | :--- |
| `inv_01_northwind_usd` | Digital PDF | USD | 2 | Standard Net 30 cloud services invoice (10% tax) |
| `inv_02_alpine_eur` | Digital PDF | EUR | 3 | German VAT (19%) + commercial discount (`100.00`) |
| `inv_03_lumina_gbp` | **Scanned PNG** | GBP | 2 | Pixel-only raster invoice (20% UK VAT) |
| `inv_04_maple_cad` | Digital PDF | CAD | 2 | Canadian HST (13%) with fractional tax amounts (`175.50`, `32.50`) |
| `inv_05_outback_aud` | Digital PDF | AUD | 2 | Intentionally omits `due_date`, `discount`, `customer.tax_id`, `payment_reference` (`null` hallucination test) |
| `inv_06_helvetia_chf` | **Scanned PNG** | CHF | 1 | Pixel-only Swiss VAT (`8.1%`) fractional rate |
| `inv_07_nordic_sek` | Digital PDF | SEK | 1 | High-value Swedish Krona (`11,875.00`) with 25% VAT + discount |
| `inv_08_pacific_sgd` | Digital PDF | SGD | 2 | High-quantity semiconductor unit pricing (`100x`, `200x`, 9% GST) |
| `inv_09_zerotax_usd` | Digital PDF | USD | 1 | Tax-exempt (`tax_amount: 0.00`), absent customer tax ID (`null`) |
| `inv_10_emerald_eur` | **Scanned PNG** | EUR | 2 | Pixel-only Irish VAT (23%) multi-item colocation invoice |
| `inv_11_missing_due_gbp` | Digital PDF | GBP | 1 | Missing `due_date` and `discount` (`null` preservation test) |
| `inv_12_bundle_usd` | Digital PDF | USD | 4 | Multi-line hardware + support bundle with volume discount (`250.00`) |

---

## 3. Normalization & Scoring Rules

For each invoice, 9 core fields/groups are scored under both **Exact Match** and **Normalized Match**:

- **`invoice_number`, `invoice_date`, `due_date`, `currency`:** Case-insensitive trimmed string equality (`null == null` required when absent).
- **`supplier`:** Exact match requires normalized full string equality; normalized match strips corporate legal suffixes (`Inc.`, `Ltd`, `LLC`, `Corp`, `GmbH`, `AG`, `AB`, `DAC`, `Pte`, `Pty`, `LLP`).
- **`line_items`:** Requires extracted line-item count to match ground truth AND sum of extracted line totals to match within `±0.00` (exact) or `±0.05` (normalized).
- **`subtotal`, `tax_amount`, `total`:** Exact match requires 2-decimal equality; normalized tolerance match allows `±0.02` rounding variance.

---

## 4. Measured Benchmark Results

Executed against the 12-invoice suite (`experiment/results/latest_benchmark.md`):

### Model Summary
| Provider | Model | Live LLM | Docs | Overall Field Acc (%) | Exact Match (%) | Numeric Reconciliation Acc (%) | Avg Latency (ms)* | Total Tokens |
| :--- | :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| **Groq** | `qwen/qwen3.8-27b` | Yes | 12 | **95.4%** | **95.4%** | **100.0%** | 20,997.9* | 13,639 |
| **DeterministicBaseline** | `pdf-text-regex-baseline-v1` | No | 12 | **73.1%** | **73.1%** | **75.0%** | 4.3 | 0 |

*\*Note on Groq Free-Tier Latency:* Average latency in batch benchmarking includes polite rate-limit pacing sleeps (`8–16s`) across Groq's free `on_demand` tier (`1,000` Output Tokens Per Minute limit). Individual single-document live inference latency is typically `2.5s – 6.5s`.

### Per-Field Normalized Accuracy (%)
| Model | `invoice_number` | `invoice_date` | `due_date` | `supplier` | `currency` | `line_items` | `subtotal` | `tax_amount` | `total` |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| `qwen/qwen3.8-27b` | **100.0%** | **91.7%** | **100.0%** | **100.0%** | **100.0%** | **66.7%** | **100.0%** | **100.0%** | **100.0%** |
| `pdf-text-regex-baseline-v1` | 75.0% | 75.0% | 75.0% | 75.0% | 75.0% | 58.3% | 75.0% | 75.0% | 75.0% |

### Key Takeaways
1. **Multimodal Lift on Scanned Images (`+22.3%` overall):** The deterministic PDF text baseline achieves near-perfect speed on digital PDFs (`4.3 ms`, `0` tokens) but scores `0%` on the 3 pixel-only PNG scans (`inv_03`, `inv_06`, `inv_10`). Multimodal `qwen/qwen3.8-27b` reads both digital PDF text and raster PNG scans, reaching **100.0%** accuracy on invoice numbers, suppliers, currencies, due dates, subtotals, tax amounts, and grand totals.
2. **Zero Null-Hallucination on `due_date`:** On `inv_05` and `inv_11` where `due_date` was omitted, `qwen/qwen3.8-27b` accurately returned `null` (`100.0%`).
3. **Why Deterministic Validation + Human Review Matters:** Even with `95.4%` overall field accuracy, `line_items` structural grouping (`66.7%`) occasionally differs in line-total vs. tax-inclusive formatting—which `InvoiceBusinessValidator` deterministically catches and routes to the Split-Screen Review UI.

---

## 5. Reproducing the Benchmark

```bash
# 1. Regenerate the 12 synthetic PDF & PNG invoices + ground-truth JSONs
python3 experiment/generate_dataset.py

# 2a. Run offline deterministic baseline only (zero API calls, CI-safe)
python3 experiment/evaluate.py --skip-live

# 2b. Run full evaluation including live Groq qwen/qwen3.8-27b (requires GROQ_API_KEY in .env)
.venv/bin/python experiment/evaluate.py --models qwen/qwen3.8-27b
```
