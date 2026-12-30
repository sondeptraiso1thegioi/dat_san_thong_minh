"""Dịch vụ hiểu tin nhắn OA chạy cục bộ để backend .NET gọi sang.

Cài:  pip install -r requirements-serve.txt
Chạy: uvicorn serve:app --port 5200   (mô hình đặt ở model\\phobert_final; khác chỗ thì set NLU_MODEL_DIR=...)
Thử:  POST http://localhost:5200/parse  {"text": "tối mai 7h đánh cầu lông gần đây"}
"""
from __future__ import annotations

import os
import time
from datetime import datetime, timedelta, timezone

from fastapi import FastAPI, HTTPException
from pydantic import BaseModel, Field

from nlu_model import Predictor

VN = timezone(timedelta(hours=7))
MODEL_DIR = os.environ.get("NLU_MODEL_DIR", os.path.join(os.path.dirname(__file__), "model", "phobert_final"))

app = FastAPI(title="Sun Sport NLU", version="1.0")
_predictor: Predictor | None = None


def predictor() -> Predictor:
    global _predictor
    if _predictor is None:
        if not os.path.isdir(MODEL_DIR):
            raise HTTPException(503, f"Chưa có mô hình ở {MODEL_DIR}. Giải nén phobert_final.zip từ Drive vào đây.")
        _predictor = Predictor(MODEL_DIR)
    return _predictor


class ParseRequest(BaseModel):
    text: str = Field(..., max_length=500)
    now: datetime | None = Field(None, description="Giờ Việt Nam hiện tại; bỏ trống thì lấy giờ máy chủ.")


@app.on_event("startup")
def warmup():
    if os.path.isdir(MODEL_DIR):
        predictor().predict("chào shop")


@app.get("/health")
def health():
    return {"status": "ready" if _predictor else "no_model", "model_dir": MODEL_DIR}


@app.post("/parse")
def parse(req: ParseRequest):
    now = req.now or datetime.now(VN)
    if now.tzinfo is None:
        now = now.replace(tzinfo=VN)
    t0 = time.perf_counter()
    out = predictor().predict(req.text, now.astimezone(VN))
    out["latency_ms"] = round((time.perf_counter() - t0) * 1000, 1)
    return out
