// 골든 벡터 생성기. TS 구현을 기준값으로 삼는다.
// examples 폴더에서: bun run vectors

import { canonical, sign } from "./signature";

const KEY = "example-only-key-0123456789abcdef";

const inputs = [
  `{"b":1,"a":2}`,
  `{"deviceId":"dev-1","durationSec":120,"requestedAt":"2026-07-01T03:00:00.000Z"}`,
  `{"value":1.0,"ratio":0.1,"delta":-3.25,"big":100}`,
  `{"note":"현장 메모","nested":{"z":[3,null,1],"a":{"y":true,"x":null}}}`,
  `{"text":"줄\\n바꿈과 \\"따옴표\\", a<b&c","empty":{},"list":[]}`,
];

const vectors = inputs.map((json) => {
  const v = JSON.parse(json);
  return { json, canonical: canonical(v), hmac: sign(v, KEY) };
});

console.log(JSON.stringify({ key: KEY, vectors }, null, 2));
