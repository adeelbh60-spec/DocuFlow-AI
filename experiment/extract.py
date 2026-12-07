import os
import json
import base64
import time
from pathlib import Path

from groq import Groq
from dotenv import load_dotenv

load_dotenv()

client = Groq(
    api_key=os.environ["GROQ_API_KEY"]
)

image = base64.b64encode(
    Path("Receipt-2481-9927.png").read_bytes()
).decode("utf-8")

start = time.perf_counter()

response = client.chat.completions.create(
    model="qwen/qwen3.8-27b",
    messages=[
        {
            "role": "user",
            "content": [
                {
                    "type": "text",
                    "text": """
                    Extract the invoice number,
                    invoice date, due date,
                    supplier, customer, currency,
                    line items, subtotal,
                    tax and grand total.

                    Return a valid JSON object.
                    Use null for missing fields.
                    Never invent values.
                    """
                },
                {
                    "type": "image_url",
                    "image_url": {
                        "url": (
                            "data:image/jpeg;base64,"
                            + image
                        )
                    }
                }
            ]
        }
    ],
    temperature=0,
    response_format={"type": "json_object"}
)

elapsed = time.perf_counter() - start

result = json.loads(
    response.choices[0].message.content
)

print(json.dumps(result, indent=2))
print(f"\nProcessing time: {elapsed:.2f}s")
print(f"Token usage: {response.usage.total_tokens}")