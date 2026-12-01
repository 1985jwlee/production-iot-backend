// 서비스 간 메시지 서명 (HMAC-SHA256, Base64)
// 네 언어(TS, C#, Go, Python)가 같은 메시지에서 같은 서명을 내야 한다.
// 그래서 원문을 그대로 서명하지 않고, 아래 규칙으로 다시 쓴 문자열에 서명한다.
//   1. null 은 지운다. 객체 값이든 배열 원소든 모두
//   2. 객체 키는 사전순 정렬, 공백 없음. 키는 ASCII 만 쓴다 (언어마다 정렬 단위가 달라서)
//   3. 숫자는 JS 표기를 따른다. 소수부가 0이면 정수로 쓴다 (1.0 은 1)
//   4. 시각은 서명 전에 이미 UTC ISO 8601 밀리초 문자열이어야 한다
// Python 서비스가 실수 값을 다른 표기로 써서 서명이 어긋난 적이 있다. 규칙 3 은 그 뒤에 생겼다.

import { createHmac, timingSafeEqual } from "node:crypto";

export function canonical(v: unknown): string {
  if (v === null || typeof v === "boolean" || typeof v === "string") return JSON.stringify(v);
  if (typeof v === "number") {
    if (!Number.isFinite(v)) throw new Error("서명 대상에 NaN, Infinity 는 쓸 수 없다");
    return JSON.stringify(v);
  }
  if (Array.isArray(v)) {
    return `[${v
      .filter((x) => x !== null)
      .map(canonical)
      .join(",")}]`;
  }
  if (typeof v === "object") {
    const o = v as Record<string, unknown>;
    return `{${Object.keys(o)
      .filter((k) => o[k] !== null && o[k] !== undefined)
      .sort()
      .map((k) => `${JSON.stringify(k)}:${canonical(o[k])}`)
      .join(",")}}`;
  }
  throw new Error(`서명할 수 없는 타입: ${typeof v}`);
}

export function sign(payload: unknown, key: string): string {
  return createHmac("sha256", key).update(canonical(payload), "utf8").digest("base64");
}

// 키가 잘린 채 배포돼 메시지가 전부 버려진 장애가 있었다.
// 그 뒤로 짧은 키로는 서비스가 아예 뜨지 않게 했다.
export function assertKey(key: string | undefined, minBytes = 32): string {
  if (!key || Buffer.byteLength(key, "utf8") < minBytes) {
    throw new Error(`서명 키가 없거나 ${minBytes}바이트보다 짧다. 기동을 중단한다`);
  }
  return key;
}

// 전환 단계
//   off     검사하지 않는다
//   log     서명이 없는 메시지는 기록만 하고 통과시킨다
//   enforce 서명이 없으면 버린다
// 서명이 있는데 틀린 메시지는 단계와 관계없이 버린다. 위조와 키 불일치를 구분할 방법이 없어서다.
export type Mode = "off" | "log" | "enforce";

export function verify(
  payload: unknown,
  sig: string | undefined,
  key: string,
  mode: Mode,
  report: (reason: string) => void = () => {},
): boolean {
  if (mode === "off") return true;
  if (!sig) {
    report("signature missing");
    return mode === "log";
  }
  const expected = Buffer.from(sign(payload, key), "base64");
  const actual = Buffer.from(sig, "base64");
  if (actual.length === expected.length && timingSafeEqual(actual, expected)) return true;
  report("signature mismatch");
  return false;
}
