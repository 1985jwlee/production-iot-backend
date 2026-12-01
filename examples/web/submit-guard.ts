// 버튼을 빠르게 두 번 누르면 같은 요청이 두 번 나가던 문제
// 처음에는 렌더링 상태(useState 의 isSubmitting)로 막았다. 그런데 상태는 다음 렌더에야 바뀌어서,
// 같은 틱 안에 들어온 두 번째 클릭은 아직 false 를 본다.
// useRef 처럼 즉시 바뀌는 값으로 막아야 한다. 아래는 React 없이 두 방식을 흉내 낸 것이다.

type Send = () => Promise<void>;

// 고치기 전: 값이 다음 틱에 반영된다
export function renderStateGuard(send: Send) {
  let isSubmitting = false;
  return async () => {
    if (isSubmitting) return false;
    queueMicrotask(() => {
      isSubmitting = true;
    });
    try {
      await send();
    } finally {
      queueMicrotask(() => {
        isSubmitting = false;
      });
    }
    return true;
  };
}

// 고친 뒤: 확인과 표시가 같은 동기 구간에서 끝난다
export function syncGuard(send: Send) {
  const inFlight = { current: false };
  return async () => {
    if (inFlight.current) return false;
    inFlight.current = true;
    try {
      await send();
    } finally {
      inFlight.current = false;
    }
    return true;
  };
}
