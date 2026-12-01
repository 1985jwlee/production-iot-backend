# 예제 코드

본문에서 설명한 장치를 서비스별로, 그 서비스가 쓰는 언어로 짧게 다시 구현한 코드입니다. 회사 코드를 옮기지 않고 같은 생각을 외부 의존 없이 다시 구현했습니다.

예제 코드는 모두 Claude Code 로 작성했습니다. 어떤 장치를 어느 서비스 언어로, 어떤 시험으로 보일지는 제가 정했습니다. C# 과 TypeScript 는 제 주력 언어라 코드를 직접 읽고 설명할 수 있습니다. Go 와 Python 은 능숙하지 않아서, 네 언어가 같은 골든 벡터를 통과하는지와 시험 결과로 확인합니다. 브로커, DB, Redis 는 메모리 흉내로 바꿨고 장비 관련 값은 예시입니다.

각 시험에는 "고치기 전" 동작을 재현하는 경우가 하나씩 들어 있습니다. 무엇이 문제였는지 코드로 먼저 보이고, 고친 방식이 그것을 막는다는 것을 보이려는 구성입니다.

## 서비스별 구성

| 폴더 | 실제 서비스 | 언어 | 다루는 문제 |
|---|---|---|---|
| `api-server/` | REST, WebSocket, Kafka 허브 | TypeScript (Bun) | 발행 전에 서버가 죽을 때 명령 유실, 늦게 온 응답이 상태를 되돌리는 문제 |
| `web/` | 운영 화면 | TypeScript (Next.js 쪽 로직만) | 버튼 연타로 같은 요청이 두 번 나가는 문제 |
| `plc-service/` | 장비 제어 (Modbus TCP) | C# (.NET 10) | 재시작 후 명령 누락, 재전달된 명령의 중복 실행, 동작 시간 보호, 인스턴스 인계 |
| `scheduler/` | 자동 살수 판단 | C# (.NET 10) | 두 작업이 같은 현장에 동시에 발행하는 문제 |
| `signature/` | 서비스 사이 전부 | TS, C#, Go, Python | 언어마다 JSON 표기가 달라 서명이 어긋나는 문제, 잘린 키, 단계별 전환 |

Go 서비스(캡처, 기록, 수집)와 Python 서비스(AI 판정, 외부 정보 수집)는 명령 경로에서 서명을 붙이고 확인하는 일만 해서 `signature/` 에만 들어 있습니다.

## 실행

```
bun test                                    # api-server, web, signature/ts
cd plc-service && dotnet run                # .NET 10. 패키지 없음
cd scheduler && dotnet run publish-lock.cs  # .NET 10 파일 기반 실행
cd signature/cs && dotnet run signature.cs
cd signature/go && go test ./...
cd signature/py && python3 -m pytest -q
```

C# 쪽은 패키지 복원 없이 돌리려고 xUnit 대신 작은 확인 함수를 썼습니다. 실패가 있으면 종료 코드 1로 끝납니다.

## 파일 안내

| 파일 | 내용 | 본문 |
|---|---|---|
| `plc-service/CommitAfterProcess.cs` | 자동 커밋과 Latest 시작 위치가 명령을 건너뛰는 과정, 처리 후 커밋, 병렬 처리 중 워터마크 커밋 | README 6.1 |
| `plc-service/Dedupe.cs` | 캐시 락과 명령 기록 두 겹. 캐시 장애 때 시작은 막고 정지는 통과. DB 만으로 판정하면 생기는 경합 | README 6.2 |
| `api-server/commands.ts` | 명령 행을 outbox 로 쓰는 방식, 상태 6개와 조건부 전이, 응답 시간 초과 | README 6.3 |
| `scheduler/publish-lock.cs` | 현장과 시간 슬롯 단위 발행 락, 소유자 확인 후 해제 | README 6.4 |
| `web/submit-guard.ts` | 렌더링 상태로는 같은 틱의 두 번째 클릭을 못 막는 이유 | README 6.4 |
| `plc-service/RunGuard.cs` | 허용 목록 밖 동작 시간 보정, 워치독, 인계 시 진행 중 동작 복구 | README 6.5 |
| `signature/*` | 정규화 규칙, 잘린 키로 기동 금지, off, log, enforce 세 단계 | README 7 |

## 골든 벡터

`signature/vectors/signature.json` 은 TS 구현으로 만든 기준값입니다. 나머지 세 언어는 이 파일을 읽어 같은 문자열과 같은 서명이 나오는지 확인합니다. 벡터를 바꾸려면 이 폴더에서 `bun run vectors` 를 돌린 뒤 네 언어 시험을 모두 다시 돌립니다.

실제 시스템에서는 TS, Python, C# 세 언어가 같은 벡터를 공유했고 Go 서비스는 자기 도메인 벡터만 있었습니다. 예제는 네 언어가 한 파일을 읽게 해서 그 빈칸을 메웠습니다.

`signature/py/test_signature.py` 의 두 번째 시험은 정규화 없이 `json.dumps` 만 쓰면 서명이 어긋난다는 것을 보여 줍니다. 실제 버그도 이런 숫자 표기 차이에서 나왔습니다.

## 일부러 뺀 것

실제 토픽 이름, 메시지 필드, 장비 주소, 동작 시간 허용값, 자동 살수 판단 조건은 회사 자산이라 넣지 않았습니다.
