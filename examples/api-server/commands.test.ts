import { expect, test } from "bun:test";
import { CommandTable, expire, onDeviceResult, relay } from "./commands";

const down = () => Promise.reject(new Error("broker down"));

test("브로커가 죽어 있어도 명령은 남고, 살아나면 나간다", async () => {
  const t = new CommandTable();
  t.insert("k1", "dev-1", { op: "start" });
  expect(await relay(t, down)).toBe(0);
  expect(t.state("k1")).toBe("PENDING");

  const got: string[] = [];
  expect(await relay(t, async (_d, k) => void got.push(k))).toBe(1);
  expect(got).toEqual(["k1"]);
  expect(t.state("k1")).toBe("SENT");
});

test("같은 멱등 키로 두 번 접수되면 두 번째는 저장되지 않는다", () => {
  const t = new CommandTable();
  expect(t.insert("k1", "dev-1", {})).toBe(1);
  expect(t.insert("k1", "dev-1", {})).toBe(0);
});

test("보낸 뒤 SENT 표시 전에 죽으면 한 번 더 나간다 (소비자 쪽 중복 확인이 필요한 이유)", async () => {
  const t = new CommandTable();
  t.insert("k1", "dev-1", {});
  const got: string[] = [];
  await relay(t, async (_d, k) => {
    got.push(k);
    throw new Error("crash before markSent");
  });
  await relay(t, async (_d, k) => void got.push(k));
  expect(got).toEqual(["k1", "k1"]);
});

test("늦게 온 전달 콜백이 ACKED 를 SENT 로 되돌리지 못한다", async () => {
  const t = new CommandTable();
  t.insert("k1", "dev-1", {});
  await relay(t, async () => {});
  expect(onDeviceResult(t, "k1", "ok")).toBe(1);
  expect(t.transition("k1", "SENT")).toBe(0);
  expect(t.state("k1")).toBe("ACKED");
});

test("응답 없이 시간이 지나면 EXPIRED, 그 뒤 온 결과는 무시한다", async () => {
  const t = new CommandTable();
  t.insert("k1", "dev-1", {});
  await relay(t, async () => {}, 0);
  expect(expire(t, 10_000, 5_000)).toEqual(["k1"]);
  expect(onDeviceResult(t, "k1", "ok")).toBe(0);
  expect(t.state("k1")).toBe("EXPIRED");
});

test("장비 상태를 확인할 수 없었던 명령은 UNCONFIRMED 로 두고 나중에 확정한다", async () => {
  const t = new CommandTable();
  t.insert("k1", "dev-1", {});
  await relay(t, async () => {});
  expect(onDeviceResult(t, "k1", "unknown")).toBe(1);
  expect(onDeviceResult(t, "k1", "ok")).toBe(1);
  expect(t.state("k1")).toBe("ACKED");
});

test("보내지도 않은 명령은 ACK 될 수 없다", () => {
  const t = new CommandTable();
  t.insert("k1", "dev-1", {});
  expect(onDeviceResult(t, "k1", "ok")).toBe(0);
});
