import { expect, test } from "bun:test";
import { renderStateGuard, syncGuard } from "./submit-guard";

function counter() {
  let n = 0;
  const send = async () => {
    n++;
    await Bun.sleep(5);
  };
  return { send, count: () => n };
}

test("렌더링 상태로 막으면 연타 두 번이 모두 나간다 (고치기 전)", async () => {
  const c = counter();
  const click = renderStateGuard(c.send);
  await Promise.all([click(), click()]);
  expect(c.count()).toBe(2);
});

test("동기 가드는 두 번째 클릭을 버린다", async () => {
  const c = counter();
  const click = syncGuard(c.send);
  expect(await Promise.all([click(), click()])).toEqual([true, false]);
  expect(c.count()).toBe(1);
});

test("요청이 끝나면 다시 누를 수 있다", async () => {
  const c = counter();
  const click = syncGuard(c.send);
  await click();
  await click();
  expect(c.count()).toBe(2);
});
