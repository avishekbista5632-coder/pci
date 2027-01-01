import hashlib
import hmac
import time
from fastapi import Header, HTTPException, Request
from app.config import settings


def compute_signature(secret: str, timestamp: str, body: bytes) -> str:
    msg = timestamp.encode("utf-8") + b"." + body
    return hmac.new(secret.encode("utf-8"), msg, hashlib.sha256).hexdigest()


async def verify_internal_hmac(
    request: Request,
    x_pci_timestamp: str | None = Header(default=None),
    x_pci_signature: str | None = Header(default=None),
) -> None:
    if not settings.internal_hmac_secret:
        raise HTTPException(status_code=500, detail="Internal HMAC secret not configured.")
    if not x_pci_timestamp or not x_pci_signature:
        raise HTTPException(status_code=401, detail="Missing internal authentication headers.")

    try:
        ts = int(x_pci_timestamp)
    except ValueError as exc:
        raise HTTPException(status_code=401, detail="Invalid timestamp header.") from exc

    if abs(time.time() - ts) > 300:
        raise HTTPException(status_code=401, detail="Expired internal request timestamp.")

    body = await request.body()
    expected = compute_signature(settings.internal_hmac_secret, x_pci_timestamp, body)
    if not hmac.compare_digest(expected, x_pci_signature.lower()):
        raise HTTPException(status_code=401, detail="Invalid internal HMAC signature.")
