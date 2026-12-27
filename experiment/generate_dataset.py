#!/usr/bin/env python3
"""
Synthetic Invoice Evaluation Dataset Generator for DocuFlow AI.
Generates 12 diverse synthetic invoices (PDF and PNG formats) along with
their exact ground-truth JSON labels in experiment/dataset/.

No confidential or personal data is used. All entities are fictional.
"""

from __future__ import annotations

import json
import struct
import zlib
from pathlib import Path
from typing import Any

DATASET_DIR = Path(__file__).resolve().parent / "dataset"
DOCS_DIR = DATASET_DIR / "documents"
GT_DIR = DATASET_DIR / "ground_truth"


INVOICE_SPECS: list[dict[str, Any]] = [
    {
        "id": "inv_01_northwind_usd",
        "format": "pdf",
        "ground_truth": {
            "document_type": "invoice",
            "invoice_number": "NW-2026-1001",
            "invoice_date": "2026-02-01",
            "due_date": "2026-03-03",
            "supplier": {
                "name": "Northwind Cloud Systems Inc.",
                "address": "400 Pine Street, Seattle, WA 98101",
                "tax_id": "US-91-8841205",
                "email": "billing@northwind.example"
            },
            "customer": {
                "name": "Contoso Retail Corp",
                "address": "742 Evergreen Terrace, Austin, TX 78701",
                "tax_id": "US-74-3391022"
            },
            "currency": "USD",
            "line_items": [
                {"description": "Kubernetes Production Cluster", "quantity": 1, "unit_price": 1500.00, "tax_rate": 10.0, "tax_amount": 150.00, "total": 1500.00},
                {"description": "Managed PostgreSQL Storage (2TB)", "quantity": 2, "unit_price": 400.00, "tax_rate": 10.0, "tax_amount": 80.00, "total": 800.00}
            ],
            "subtotal": 2300.00,
            "tax_amount": 230.00,
            "discount": 0.00,
            "total": 2530.00,
            "payment_terms": "Net 30",
            "payment_reference": "PO-99201"
        }
    },
    {
        "id": "inv_02_alpine_eur",
        "format": "pdf",
        "ground_truth": {
            "document_type": "invoice",
            "invoice_number": "ALP-2026-0442",
            "invoice_date": "2026-02-10",
            "due_date": "2026-03-12",
            "supplier": {
                "name": "Alpine Precision Tooling GmbH",
                "address": "Industriestrasse 18, 80507 Munich, Germany",
                "tax_id": "DE814920331",
                "email": "ar@alpinetooling.example"
            },
            "customer": {
                "name": "Bavaria Robotics AG",
                "address": "Technikpark 9, 70173 Stuttgart, Germany",
                "tax_id": "DE291044812"
            },
            "currency": "EUR",
            "line_items": [
                {"description": "5-Axis CNC Spindle Calibration", "quantity": 2, "unit_price": 650.00, "tax_rate": 19.0, "tax_amount": 247.00, "total": 1300.00},
                {"description": "Titanium Micro-Drill Bit Set", "quantity": 5, "unit_price": 120.00, "tax_rate": 19.0, "tax_amount": 114.00, "total": 600.00},
                {"description": "Laser Alignment Sensor Module", "quantity": 1, "unit_price": 500.00, "tax_rate": 19.0, "tax_amount": 95.00, "total": 500.00}
            ],
            "subtotal": 2400.00,
            "tax_amount": 437.00,
            "discount": 100.00,
            "total": 2737.00,
            "payment_terms": "Net 30",
            "payment_reference": "REF-ALP-442"
        }
    },
    {
        "id": "inv_03_lumina_gbp",
        "format": "png",
        "ground_truth": {
            "document_type": "invoice",
            "invoice_number": "LUM-3019",
            "invoice_date": "2026-02-14",
            "due_date": "2026-03-16",
            "supplier": {
                "name": "Lumina Design Studio Ltd",
                "address": "19 Shoreditch High St, London E1 6PG",
                "tax_id": "GB449182003",
                "email": "accounts@luminadesign.example"
            },
            "customer": {
                "name": "Horizon FinTech PLC",
                "address": "22 Bishopsgate, London EC2N 4BQ",
                "tax_id": "GB901223811"
            },
            "currency": "GBP",
            "line_items": [
                {"description": "Design System Architecture", "quantity": 1, "unit_price": 3200.00, "tax_rate": 20.0, "tax_amount": 640.00, "total": 3200.00},
                {"description": "WCAG 2.2 Accessibility Audit", "quantity": 1, "unit_price": 800.00, "tax_rate": 20.0, "tax_amount": 160.00, "total": 800.00}
            ],
            "subtotal": 4000.00,
            "tax_amount": 800.00,
            "discount": 0.00,
            "total": 4800.00,
            "payment_terms": "Net 30",
            "payment_reference": "LUM-REF-3019"
        }
    },
    {
        "id": "inv_04_maple_cad",
        "format": "pdf",
        "ground_truth": {
            "document_type": "invoice",
            "invoice_number": "MPL-2026-778",
            "invoice_date": "2026-02-18",
            "due_date": "2026-03-04",
            "supplier": {
                "name": "Maple Freight & Cold Chain Inc.",
                "address": "120 Bay Street, Toronto, ON M5J 2L2",
                "tax_id": "CA-892011442-RT0001",
                "email": "receivables@maplefreight.example"
            },
            "customer": {
                "name": "Northern BioLabs Ltd.",
                "address": "800 Rene-Levesque Blvd, Montreal, QC",
                "tax_id": "CA-771029381-RT0001"
            },
            "currency": "CAD",
            "line_items": [
                {"description": "Refrigerated Express Transit", "quantity": 3, "unit_price": 450.00, "tax_rate": 13.0, "tax_amount": 175.50, "total": 1350.00},
                {"description": "Customs Brokerage Handling", "quantity": 1, "unit_price": 250.00, "tax_rate": 13.0, "tax_amount": 32.50, "total": 250.00}
            ],
            "subtotal": 1600.00,
            "tax_amount": 208.00,
            "discount": 0.00,
            "total": 1808.00,
            "payment_terms": "Net 14",
            "payment_reference": "CA-SHIP-778"
        }
    },
    {
        "id": "inv_05_outback_aud",
        "format": "pdf",
        "ground_truth": {
            "document_type": "invoice",
            "invoice_number": "OBK-5520",
            "invoice_date": "2026-02-20",
            "due_date": None,
            "supplier": {
                "name": "Outback Solar Microgrids Pty Ltd",
                "address": "300 George St, Sydney NSW 2000",
                "tax_id": "ABN-51-824-753-556",
                "email": "billing@outbacksolar.example"
            },
            "customer": {
                "name": "Kangaroo Valley Eco Resort",
                "address": "14 Moss Vale Rd, NSW 2577",
                "tax_id": None
            },
            "currency": "AUD",
            "line_items": [
                {"description": "Bifacial Solar Panel Array (550W)", "quantity": 10, "unit_price": 320.00, "tax_rate": 10.0, "tax_amount": 320.00, "total": 3200.00},
                {"description": "Hybrid Inverter Controller", "quantity": 1, "unit_price": 1800.00, "tax_rate": 10.0, "tax_amount": 180.00, "total": 1800.00}
            ],
            "subtotal": 5000.00,
            "tax_amount": 500.00,
            "discount": None,
            "total": 5500.00,
            "payment_terms": "Due on Receipt",
            "payment_reference": None
        }
    },
    {
        "id": "inv_06_helvetia_chf",
        "format": "png",
        "ground_truth": {
            "document_type": "invoice",
            "invoice_number": "HLV-2026-091",
            "invoice_date": "2026-02-22",
            "due_date": "2026-03-24",
            "supplier": {
                "name": "Helvetia Cyber Advisory AG",
                "address": "Talstrasse 82, 8001 Zurich, Switzerland",
                "tax_id": "CHE-229.401.882",
                "email": "finance@helvetiacyber.example"
            },
            "customer": {
                "name": "Geneva Private Wealth SA",
                "address": "Rue du Rhone 40, 1204 Geneva",
                "tax_id": "CHE-108.332.119"
            },
            "currency": "CHF",
            "line_items": [
                {"description": "Penetration Testing & Threat Modeling", "quantity": 10, "unit_price": 200.00, "tax_rate": 8.1, "tax_amount": 162.00, "total": 2000.00}
            ],
            "subtotal": 2000.00,
            "tax_amount": 162.00,
            "discount": 0.00,
            "total": 2162.00,
            "payment_terms": "Net 30",
            "payment_reference": "CH-091-2026"
        }
    },
    {
        "id": "inv_07_nordic_sek",
        "format": "pdf",
        "ground_truth": {
            "document_type": "invoice",
            "invoice_number": "NRD-8810",
            "invoice_date": "2026-02-25",
            "due_date": "2026-03-27",
            "supplier": {
                "name": "Nordic Telemetry AB",
                "address": "Kungsgatan 44, 111 35 Stockholm, Sweden",
                "tax_id": "SE556701992101",
                "email": "faktura@nordictelemetry.example"
            },
            "customer": {
                "name": "Scandia Wind Power AS",
                "address": "Aker Brygge 12, 0250 Oslo, Norway",
                "tax_id": "NO982110445MVA"
            },
            "currency": "SEK",
            "line_items": [
                {"description": "IoT Turbine Vibration Sensor Subscription", "quantity": 20, "unit_price": 500.00, "tax_rate": 25.0, "tax_amount": 2500.00, "total": 10000.00}
            ],
            "subtotal": 10000.00,
            "tax_amount": 2375.00,
            "discount": 500.00,
            "total": 11875.00,
            "payment_terms": "Net 30",
            "payment_reference": "OCR-8810002"
        }
    },
    {
        "id": "inv_08_pacific_sgd",
        "format": "pdf",
        "ground_truth": {
            "document_type": "invoice",
            "invoice_number": "PAC-SG-409",
            "invoice_date": "2026-03-01",
            "due_date": "2026-03-31",
            "supplier": {
                "name": "Pacific Semiconductor Supply Pte Ltd",
                "address": "1 Fusionopolis Way, Singapore 138632",
                "tax_id": "SG-201804921K",
                "email": "ar@pacificsemi.example"
            },
            "customer": {
                "name": "Apex Embedded Devices Sdn Bhd",
                "address": "Bayan Lepas Industrial Park, Penang",
                "tax_id": "MY-1192034-X"
            },
            "currency": "SGD",
            "line_items": [
                {"description": "ARM Cortex-M7 Microcontroller Tray", "quantity": 100, "unit_price": 12.00, "tax_rate": 9.0, "tax_amount": 108.00, "total": 1200.00},
                {"description": "High-Stability MEMS Oscillator Reels", "quantity": 200, "unit_price": 4.00, "tax_rate": 9.0, "tax_amount": 72.00, "total": 800.00}
            ],
            "subtotal": 2000.00,
            "tax_amount": 180.00,
            "discount": 0.00,
            "total": 2180.00,
            "payment_terms": "Net 30",
            "payment_reference": "SG-PO-409"
        }
    },
    {
        "id": "inv_09_zerotax_usd",
        "format": "pdf",
        "ground_truth": {
            "document_type": "invoice",
            "invoice_number": "CIV-2026-019",
            "invoice_date": "2026-03-04",
            "due_date": "2026-04-03",
            "supplier": {
                "name": "Civic Data Research Partners LLC",
                "address": "1600 K Street NW, Washington, DC 20006",
                "tax_id": "US-52-7192044",
                "email": "grants@civicdata.example"
            },
            "customer": {
                "name": "Open Transit Foundation",
                "address": "200 Broadway, New York, NY 10038",
                "tax_id": None
            },
            "currency": "USD",
            "line_items": [
                {"description": "Regional Ridership Statistical Study", "quantity": 1, "unit_price": 3500.00, "tax_rate": 0.0, "tax_amount": 0.00, "total": 3500.00}
            ],
            "subtotal": 3500.00,
            "tax_amount": 0.00,
            "discount": 0.00,
            "total": 3500.00,
            "payment_terms": "Net 30",
            "payment_reference": "GRANT-OTF-19"
        }
    },
    {
        "id": "inv_10_emerald_eur",
        "format": "png",
        "ground_truth": {
            "document_type": "invoice",
            "invoice_number": "EMR-2026-612",
            "invoice_date": "2026-03-06",
            "due_date": "2026-04-05",
            "supplier": {
                "name": "Emerald Colocation DAC",
                "address": "70 Sir John Rogersons Quay, Dublin 2",
                "tax_id": "IE9824410W",
                "email": "billing@emeraldcolo.example"
            },
            "customer": {
                "name": "Celtic Media Streaming Ltd",
                "address": "12 Lapp's Quay, Cork, Ireland",
                "tax_id": "IE6410922A"
            },
            "currency": "EUR",
            "line_items": [
                {"description": "Full Rack Colocation + Redundant Power", "quantity": 1, "unit_price": 1400.00, "tax_rate": 23.0, "tax_amount": 322.00, "total": 1400.00},
                {"description": "10Gbps Direct Fiber Cross-Connect", "quantity": 2, "unit_price": 300.00, "tax_rate": 23.0, "tax_amount": 138.00, "total": 600.00}
            ],
            "subtotal": 2000.00,
            "tax_amount": 460.00,
            "discount": 0.00,
            "total": 2460.00,
            "payment_terms": "Net 30",
            "payment_reference": "EMR-612"
        }
    },
    {
        "id": "inv_11_missing_due_gbp",
        "format": "pdf",
        "ground_truth": {
            "document_type": "invoice",
            "invoice_number": "THM-904",
            "invoice_date": "2026-03-09",
            "due_date": None,
            "supplier": {
                "name": "Thames IP Legal Chambers LLP",
                "address": "45 Fleet Street, London EC4Y 1BJ",
                "tax_id": "GB331094822",
                "email": "clerks@thamesip.example"
            },
            "customer": {
                "name": "Albion Biotech Ventures Ltd",
                "address": "Cambridge Science Park, CB4 0GZ",
                "tax_id": "GB552019300"
            },
            "currency": "GBP",
            "line_items": [
                {"description": "Patent Prior Art Search & Filing", "quantity": 4, "unit_price": 375.00, "tax_rate": 20.0, "tax_amount": 300.00, "total": 1500.00}
            ],
            "subtotal": 1500.00,
            "tax_amount": 300.00,
            "discount": None,
            "total": 1800.00,
            "payment_terms": "Payable Upon Receipt",
            "payment_reference": None
        }
    },
    {
        "id": "inv_12_bundle_usd",
        "format": "pdf",
        "ground_truth": {
            "document_type": "invoice",
            "invoice_number": "VTX-2026-1205",
            "invoice_date": "2026-03-12",
            "due_date": "2026-04-11",
            "supplier": {
                "name": "Vertex Enterprise Hardware Corp",
                "address": "900 Innovation Pkwy, San Jose, CA 95134",
                "tax_id": "US-94-6610294",
                "email": "orders@vertexhw.example"
            },
            "customer": {
                "name": "Cascade Health Networks",
                "address": "500 SW Market St, Portland, OR 97201",
                "tax_id": "US-93-4401928"
            },
            "currency": "USD",
            "line_items": [
                {"description": "1U Rackmount Edge Server", "quantity": 2, "unit_price": 2200.00, "tax_rate": 8.0, "tax_amount": 352.00, "total": 4400.00},
                {"description": "NVMe Enterprise SSD 3.84TB", "quantity": 4, "unit_price": 350.00, "tax_rate": 8.0, "tax_amount": 112.00, "total": 1400.00},
                {"description": "25GbE SFP28 Optical Transceiver", "quantity": 4, "unit_price": 75.00, "tax_rate": 8.0, "tax_amount": 24.00, "total": 300.00},
                {"description": "3-Year Next-Business-Day Onsite Support", "quantity": 1, "unit_price": 400.00, "tax_rate": 8.0, "tax_amount": 32.00, "total": 400.00}
            ],
            "subtotal": 6500.00,
            "tax_amount": 500.00,
            "discount": 250.00,
            "total": 6750.00,
            "payment_terms": "Net 30",
            "payment_reference": "VTX-PO-8832"
        }
    }
]


def _pdf_escape(text: str) -> str:
    return text.replace("\\", "\\\\").replace("(", "\\(").replace(")", "\\)")


def build_minimal_pdf(gt: dict[str, Any]) -> bytes:
    """Builds a standards-compliant single-page PDF 1.4 document using Helvetica."""
    lines: list[tuple[int, int, int, str]] = []  # (x, y, size, text)
    sup = gt["supplier"]
    cust = gt["customer"]
    ccy = gt["currency"]

    y = 770
    lines.append((45, y, 16, f"{sup['name']}"))
    y -= 18
    lines.append((45, y, 10, f"Address: {sup['address']}"))
    y -= 14
    lines.append((45, y, 10, f"Supplier Tax ID: {sup['tax_id']}   |   Email: {sup['email']}"))
    y -= 28

    lines.append((45, y, 14, f"INVOICE"))
    y -= 18
    lines.append((45, y, 11, f"Invoice Number: {gt['invoice_number']}"))
    y -= 16
    lines.append((45, y, 10, f"Invoice Date: {gt['invoice_date']}"))
    if gt.get("due_date"):
        y -= 15
        lines.append((45, y, 10, f"Due Date: {gt['due_date']}"))
    y -= 15
    lines.append((45, y, 10, f"Currency: {ccy}   |   Payment Terms: {gt.get('payment_terms') or 'N/A'}"))
    if gt.get("payment_reference"):
        y -= 15
        lines.append((45, y, 10, f"Payment Reference: {gt['payment_reference']}"))

    y -= 24
    lines.append((45, y, 11, f"Bill To: {cust['name']}"))
    y -= 15
    lines.append((45, y, 10, f"Customer Address: {cust['address']}"))
    if cust.get("tax_id"):
        y -= 15
        lines.append((45, y, 10, f"Customer Tax ID: {cust['tax_id']}"))

    y -= 28
    lines.append((45, y, 10, "LINE ITEMS:"))
    y -= 16
    for idx, item in enumerate(gt["line_items"], start=1):
        lines.append((
            45,
            y,
            9,
            f"{idx}. {item['description']} | Qty: {item['quantity']} | Unit Price: {ccy} {item['unit_price']:.2f} | Tax Rate: {item['tax_rate']}% | Line Total: {ccy} {item['total']:.2f}"
        ))
        y -= 15

    y -= 20
    lines.append((45, y, 11, f"Subtotal: {ccy} {gt['subtotal']:.2f}"))
    y -= 16
    lines.append((45, y, 11, f"Tax Amount: {ccy} {gt['tax_amount']:.2f}"))
    if gt.get("discount") is not None:
        y -= 16
        lines.append((45, y, 11, f"Discount: {ccy} {gt['discount']:.2f}"))
    y -= 18
    lines.append((45, y, 13, f"Grand Total: {ccy} {gt['total']:.2f}"))

    stream_cmds = ["BT"]
    for x, py, size, txt in lines:
        stream_cmds.append(f"/F1 {size} Tf 1 0 0 1 {x} {py} Tm ({_pdf_escape(txt)}) Tj")
    stream_cmds.append("ET")
    content_bytes = "\n".join(stream_cmds).encode("latin-1", errors="replace")

    objects: list[bytes] = [
        b"1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n",
        b"2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n",
        b"3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>\nendobj\n",
        b"4 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>\nendobj\n",
        f"5 0 obj\n<< /Length {len(content_bytes)} >>\nstream\n".encode("ascii") + content_bytes + b"\nendstream\nendobj\n",
    ]

    out = bytearray(b"%PDF-1.4\n")
    offsets = [0]
    for obj in objects:
        offsets.append(len(out))
        out.extend(obj)

    xref_pos = len(out)
    out.extend(f"xref\n0 {len(offsets)}\n".encode("ascii"))
    out.extend(b"0000000000 65535 f \n")
    for off in offsets[1:]:
        out.extend(f"{off:010d} 00000 n \n".encode("ascii"))

    out.extend(
        f"trailer\n<< /Size {len(offsets)} /Root 1 0 R >>\nstartxref\n{xref_pos}\n%%EOF\n".encode("ascii")
    )
    return bytes(out)


# Minimal crisp 5x7 ASCII pixel glyph table so PNG invoices are readable by vision LLMs with zero external dependencies
FONT_5X7: dict[str, list[str]] = {
    "A": ["01110", "10001", "10001", "11111", "10001", "10001", "10001"],
    "B": ["11110", "10001", "10001", "11110", "10001", "10001", "11110"],
    "C": ["01111", "10000", "10000", "10000", "10000", "10000", "01111"],
    "D": ["11110", "10001", "10001", "10001", "10001", "10001", "11110"],
    "E": ["11111", "10000", "10000", "11110", "10000", "10000", "11111"],
    "F": ["11111", "10000", "10000", "11110", "10000", "10000", "10000"],
    "G": ["01111", "10000", "10000", "10011", "10001", "10001", "01111"],
    "H": ["10001", "10001", "10001", "11111", "10001", "10001", "10001"],
    "I": ["11111", "00100", "00100", "00100", "00100", "00100", "11111"],
    "J": ["00111", "00010", "00010", "00010", "10010", "10010", "01100"],
    "K": ["10001", "10010", "10100", "11000", "10100", "10010", "10001"],
    "L": ["10000", "10000", "10000", "10000", "10000", "10000", "11111"],
    "M": ["10001", "11011", "10101", "10101", "10001", "10001", "10001"],
    "N": ["10001", "11001", "10101", "10011", "10001", "10001", "10001"],
    "O": ["01110", "10001", "10001", "10001", "10001", "10001", "01110"],
    "P": ["11110", "10001", "10001", "11110", "10000", "10000", "10000"],
    "Q": ["01110", "10001", "10001", "10001", "10101", "10010", "01101"],
    "R": ["11110", "10001", "10001", "11110", "10100", "10010", "10001"],
    "S": ["01111", "10000", "10000", "01110", "00001", "00001", "11110"],
    "T": ["11111", "00100", "00100", "00100", "00100", "00100", "00100"],
    "U": ["10001", "10001", "10001", "10001", "10001", "10001", "01110"],
    "V": ["10001", "10001", "10001", "10001", "10001", "01010", "00100"],
    "W": ["10001", "10001", "10001", "10101", "10101", "11011", "10001"],
    "X": ["10001", "10001", "01010", "00100", "01010", "10001", "10001"],
    "Y": ["10001", "10001", "01010", "00100", "00100", "00100", "00100"],
    "Z": ["11111", "00001", "00010", "00100", "01000", "10000", "11111"],
    "0": ["01110", "10001", "10011", "10101", "11001", "10001", "01110"],
    "1": ["00100", "01100", "00100", "00100", "00100", "00100", "01110"],
    "2": ["01110", "10001", "00001", "00110", "01000", "10000", "11111"],
    "3": ["11110", "00001", "00001", "01110", "00001", "00001", "11110"],
    "4": ["10010", "10010", "10010", "11111", "00010", "00010", "00010"],
    "5": ["11111", "10000", "10000", "11110", "00001", "00001", "11110"],
    "6": ["01111", "10000", "10000", "11110", "10001", "10001", "01110"],
    "7": ["11111", "00001", "00010", "00100", "01000", "01000", "01000"],
    "8": ["01110", "10001", "10001", "01110", "10001", "10001", "01110"],
    "9": ["01110", "10001", "10001", "01111", "00001", "00001", "11110"],
    "-": ["00000", "00000", "00000", "11111", "00000", "00000", "00000"],
    ".": ["00000", "00000", "00000", "00000", "00000", "01100", "01100"],
    ",": ["00000", "00000", "00000", "00000", "00100", "00100", "01000"],
    ":": ["00000", "01100", "01100", "00000", "01100", "01100", "00000"],
    "/": ["00001", "00010", "00100", "00100", "01000", "10000", "00000"],
    "@": ["01110", "10001", "10111", "10101", "10110", "10000", "01111"],
    "%": ["11001", "11010", "00100", "00100", "01011", "10011", "00000"],
    "&": ["01100", "10010", "10100", "01000", "10101", "10010", "01101"],
    "+": ["00000", "00100", "00100", "11111", "00100", "00100", "00000"],
    "|": ["00100", "00100", "00100", "00100", "00100", "00100", "00100"],
    " ": ["00000", "00000", "00000", "00000", "00000", "00000", "00000"],
}


def build_invoice_png(gt: dict[str, Any]) -> bytes:
    """Renders a crisp synthetic PNG invoice using pure Python (zlib/struct) so no native deps are required."""
    sup = gt["supplier"]
    cust = gt["customer"]
    ccy = gt["currency"]

    text_lines = [
        f"INVOICE NUMBER: {gt['invoice_number']}",
        f"SUPPLIER: {sup['name']}",
        f"SUPPLIER ADDRESS: {sup['address']}",
        f"SUPPLIER TAX ID: {sup['tax_id']}",
        f"SUPPLIER EMAIL: {sup['email']}",
        f"INVOICE DATE: {gt['invoice_date']}",
        f"DUE DATE: {gt.get('due_date') or 'N/A'}",
        f"CUSTOMER: {cust['name']}",
        f"CUSTOMER ADDRESS: {cust['address']}",
        f"CUSTOMER TAX ID: {cust.get('tax_id') or 'N/A'}",
        f"CURRENCY: {ccy}   TERMS: {gt.get('payment_terms') or 'N/A'}",
        f"PAYMENT REF: {gt.get('payment_reference') or 'N/A'}",
        "------------------------------------------------------------",
    ]
    for idx, item in enumerate(gt["line_items"], start=1):
        text_lines.append(
            f"ITEM {idx}: {item['description']} | QTY {item['quantity']} | PRICE {item['unit_price']:.2f} | TAX {item['tax_rate']}% | TOTAL {item['total']:.2f}"
        )
    text_lines.extend([
        "------------------------------------------------------------",
        f"SUBTOTAL: {ccy} {gt['subtotal']:.2f}",
        f"TAX AMOUNT: {ccy} {gt['tax_amount']:.2f}",
        f"DISCOUNT: {ccy} {(gt['discount'] or 0.0):.2f}",
        f"GRAND TOTAL: {ccy} {gt['total']:.2f}",
    ])

    scale = 2
    width = 1050
    height = 80 + len(text_lines) * 26
    # Grayscale PNG (color type 0): white background (255), dark slate ink (25)
    canvas = [bytearray([255] * width) for _ in range(height)]

    def draw_text(line: str, start_x: int, start_y: int) -> None:
        cx = start_x
        for ch in line.upper():
            glyph = FONT_5X7.get(ch, FONT_5X7[" "])
            for gy, row_str in enumerate(glyph):
                for gx, bit in enumerate(row_str):
                    if bit == "1":
                        for sy in range(scale):
                            for sx in range(scale):
                                py = start_y + gy * scale + sy
                                px = cx + gx * scale + sx
                                if 0 <= py < height and 0 <= px < width:
                                    canvas[py][px] = 25
            cx += 6 * scale

    y_cursor = 36
    for line in text_lines:
        draw_text(line, 36, y_cursor)
        y_cursor += 26

    raw_scanlines = b"".join(b"\x00" + bytes(row) for row in canvas)

    def png_chunk(chunk_type: bytes, data: bytes) -> bytes:
        crc = zlib.crc32(chunk_type + data) & 0xFFFFFFFF
        return struct.pack(">I", len(data)) + chunk_type + data + struct.pack(">I", crc)

    ihdr = struct.pack(">IIBBBBB", width, height, 8, 0, 0, 0, 0)
    idat = zlib.compress(raw_scanlines, level=6)
    return (
        b"\x89PNG\r\n\x1a\n"
        + png_chunk(b"IHDR", ihdr)
        + png_chunk(b"IDAT", idat)
        + png_chunk(b"IEND", b"")
    )


def main() -> None:
    DOCS_DIR.mkdir(parents=True, exist_ok=True)
    GT_DIR.mkdir(parents=True, exist_ok=True)

    manifest = []
    for spec in INVOICE_SPECS:
        doc_id = spec["id"]
        fmt = spec["format"]
        gt = spec["ground_truth"]

        doc_filename = f"{doc_id}.{fmt}"
        doc_path = DOCS_DIR / doc_filename
        gt_path = GT_DIR / f"{doc_id}.json"

        if fmt == "pdf":
            doc_path.write_bytes(build_minimal_pdf(gt))
        else:
            doc_path.write_bytes(build_invoice_png(gt))

        gt_path.write_text(json.dumps(gt, indent=2), encoding="utf-8")
        manifest.append({
            "id": doc_id,
            "document_file": doc_filename,
            "ground_truth_file": gt_path.name,
            "format": fmt,
            "currency": gt["currency"],
            "total": gt["total"]
        })

    (DATASET_DIR / "manifest.json").write_text(json.dumps(manifest, indent=2), encoding="utf-8")
    print(f"Generated {len(manifest)} synthetic benchmark invoices in {DATASET_DIR}")


if __name__ == "__main__":
    main()
