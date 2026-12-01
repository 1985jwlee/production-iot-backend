"""서비스 간 메시지 서명. 규칙은 ../ts/signature.ts 머리말과 같다."""

import base64
import hashlib
import hmac
import json
import math


def _normalize(v):
    # json.dumps 는 1.0 을 "1.0" 으로 쓰고 JS 는 "1" 로 쓴다. 이런 표기 차이가 서명을 어긋나게 한다.
    if isinstance(v, bool) or v is None or isinstance(v, (str, int)):
        return v
    if isinstance(v, float):
        if not math.isfinite(v):
            raise ValueError("서명 대상에 NaN, Infinity 는 쓸 수 없다")
        return int(v) if v.is_integer() else v
    if isinstance(v, list):
        return [_normalize(x) for x in v if x is not None]
    if isinstance(v, dict):
        return {k: _normalize(x) for k, x in v.items() if x is not None}
    raise TypeError(f"서명할 수 없는 타입: {type(v).__name__}")


def canonical(v) -> str:
    return json.dumps(_normalize(v), sort_keys=True, separators=(",", ":"), ensure_ascii=False)


def sign(payload, key: str) -> str:
    mac = hmac.new(key.encode(), canonical(payload).encode(), hashlib.sha256).digest()
    return base64.b64encode(mac).decode()
