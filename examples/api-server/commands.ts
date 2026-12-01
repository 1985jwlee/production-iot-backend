// API 서버의 살수 명령 처리
// 명령 행을 먼저 PENDING 으로 저장하고, 발행은 릴레이가 한다. 명령 행이 곧 outbox 행이다.
// 서버가 발행 직전에 죽어도 PENDING 행이 남아 재시작 후 다시 나간다.
// 상태는 조건부 갱신(UPDATE ... WHERE state IN (...))으로만 바꾸고, 바뀐 행 수로 성공을 판단한다.

export type State = "PENDING" | "SENT" | "ACKED" | "FAILED" | "EXPIRED" | "UNCONFIRMED";

// 어떤 상태에서 어떤 상태로 갈 수 있는가. 종결 상태(ACKED, FAILED, EXPIRED)에서는 나갈 수 없다.
const from: Record<State, State[]> = {
  PENDING: [],
  SENT: ["PENDING", "SENT"], // 같은 행이 재발행되면 SENT 에서 SENT. 이미 ACKED 인 행을 되돌리지는 못한다
  ACKED: ["SENT", "UNCONFIRMED"],
  FAILED: ["PENDING", "SENT", "UNCONFIRMED"],
  EXPIRED: ["SENT"], // 장비 응답이 끝내 오지 않음
  UNCONFIRMED: ["SENT"], // 장비 상태를 읽을 수 없어 성공 여부를 모름
};

export interface Command {
  key: string; // 멱등 키. 장비 쪽 결과에도 그대로 실려 돌아온다
  deviceId: string; // Kafka 메시지 키. 같은 장비의 명령은 같은 파티션으로 가서 순서가 지켜진다
  body: unknown;
  state: State;
  sentAt?: number;
}

export class CommandTable {
  rows = new Map<string, Command>();

  insert(key: string, deviceId: string, body: unknown) {
    if (this.rows.has(key)) return 0; // 멱등 키 UNIQUE
    this.rows.set(key, { key, deviceId, body, state: "PENDING" });
    return 1;
  }

  transition(key: string, to: State, now = Date.now()): number {
    const row = this.rows.get(key);
    if (!row || !from[to].includes(row.state)) return 0;
    row.state = to;
    if (to === "SENT") row.sentAt = now;
    return 1;
  }

  state(key: string) {
    return this.rows.get(key)?.state;
  }
}

export type Send = (deviceId: string, key: string, body: unknown) => Promise<void>;

// 릴레이: PENDING 행을 보내고, 전달이 확인되면 SENT 로 바꾼다. 실패하면 PENDING 으로 남아 다음 주기에 다시 간다.
export async function relay(t: CommandTable, send: Send, now = Date.now()) {
  let sent = 0;
  for (const row of t.rows.values()) {
    if (row.state !== "PENDING") continue;
    try {
      await send(row.deviceId, row.key, row.body);
    } catch {
      continue;
    }
    sent += t.transition(row.key, "SENT", now);
  }
  return sent;
}

// 장비 쪽 서비스가 돌려준 결과. 멱등 키로 어떤 명령의 결과인지 찾는다.
export function onDeviceResult(t: CommandTable, key: string, result: "ok" | "fail" | "unknown") {
  const to: State = result === "ok" ? "ACKED" : result === "fail" ? "FAILED" : "UNCONFIRMED";
  return t.transition(key, to);
}

// 보냈는데 응답이 없는 명령 정리
export function expire(t: CommandTable, now: number, timeoutMs: number) {
  const out: string[] = [];
  for (const row of t.rows.values()) {
    if (row.state === "SENT" && row.sentAt !== undefined && now - row.sentAt > timeoutMs) {
      if (t.transition(row.key, "EXPIRED") === 1) out.push(row.key);
    }
  }
  return out;
}
