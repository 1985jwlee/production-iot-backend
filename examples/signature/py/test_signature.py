import json
import pathlib

import pytest

from signature import canonical, sign

DATA = json.loads((pathlib.Path(__file__).parent / "../vectors/signature.json").read_text(encoding="utf-8"))


@pytest.mark.parametrize("v", DATA["vectors"], ids=lambda v: v["json"][:30])
def test_golden_vectors(v):
    payload = json.loads(v["json"])
    assert canonical(payload) == v["canonical"]
    assert sign(payload, DATA["key"]) == v["hmac"]


def test_plain_json_dumps_breaks_signature():
    # 정규화 없이 json.dumps 만 쓰면 1.0 이 "1.0" 으로 나가 다른 언어와 서명이 달라진다 (고치기 전 동작)
    v = next(x for x in DATA["vectors"] if "1.0" in x["json"])
    naive = json.dumps(json.loads(v["json"]), sort_keys=True, separators=(",", ":"), ensure_ascii=False)
    assert naive != v["canonical"]
