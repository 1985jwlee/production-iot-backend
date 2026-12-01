import { expect, test } from "bun:test";
import vectors from "../vectors/signature.json";
import { assertKey, canonical, sign, verify } from "./signature";

const key = vectors.key;

test("골든 벡터와 같은 값을 낸다", () => {
  for (const v of vectors.vectors) {
    const payload = JSON.parse(v.json);
    expect(canonical(payload)).toBe(v.canonical);
    expect(sign(payload, key)).toBe(v.hmac);
  }
});

test("키 순서와 null 유무가 달라도 서명은 같다", () => {
  expect(sign({ a: 1, b: { d: 2, c: 3 }, z: null }, key)).toBe(sign({ b: { c: 3, d: 2 }, a: 1 }, key));
});

test("잘린 키로는 기동하지 않는다", () => {
  expect(() => assertKey("0123456789")).toThrow();
  expect(() => assertKey(undefined)).toThrow();
  expect(assertKey(key)).toBe(key);
});

test("log 단계는 서명 없는 메시지를 기록하고 통과시킨다", () => {
  const reasons: string[] = [];
  expect(verify({ op: "start" }, undefined, key, "log", (r) => reasons.push(r))).toBe(true);
  expect(reasons).toEqual(["signature missing"]);
  expect(verify({ op: "start" }, undefined, key, "enforce")).toBe(false);
});

test("틀린 서명은 log 단계에서도 버린다 (잘린 키 장애가 이 경로였다)", () => {
  const payload = { deviceId: "dev-1", op: "start" };
  const signedWithShortKey = sign(payload, "0123456789");
  const reasons: string[] = [];
  expect(verify(payload, signedWithShortKey, key, "log", (r) => reasons.push(r))).toBe(false);
  expect(reasons).toEqual(["signature mismatch"]);
});

test("값이 바뀐 메시지는 버린다", () => {
  const sig = sign({ durationSec: 60 }, key);
  expect(verify({ durationSec: 6000 }, sig, key, "enforce")).toBe(false);
  expect(verify({ durationSec: 60 }, sig, key, "enforce")).toBe(true);
});
