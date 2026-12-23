// 다시 들어온 명령의 중복 실행 방지
// 처리 후 커밋으로 바꾸면 재전달이 생긴다. 그래서 실행 전에 캐시 락(Redis SET NX)과 명령 기록(MySQL)을 함께 본다.
// 실제 서비스는 여기에 현장 단위 락과 장비 상태 재확인(read-back)까지 네 겹이다. 예제는 앞의 두 겹만 둔다.

public interface ILockStore
{
    Task<bool> SetIfAbsentAsync(string key, TimeSpan ttl);
}

public interface ICommandLog
{
    Task<bool> HasActiveAsync(string idempotencyKey);
    Task RecordAsync(string idempotencyKey);
}

public enum CommandKind { Start, Stop }
public enum Decision { Execute, Duplicate, Unknown }

public static class Dedupe
{
    public static async Task<Decision> DecideAsync(string key, CommandKind kind, ILockStore locks, ICommandLog log)
    {
        bool acquired;
        try
        {
            acquired = await locks.SetIfAbsentAsync($"cmd:{key}", TimeSpan.FromMinutes(1));
        }
        catch (Exception)
        {
            // 시작 명령은 중복인지 모르면 실행하지 않는다. 물을 두 번 뿌리는 쪽이 한 번 덜 뿌리는 쪽보다 위험하다.
            // 정지 명령은 반대다. 멈춰야 할 장비를 못 멈추는 쪽이 더 위험하므로 통과시킨다.
            // DB 만 보고 진행하지 않는 이유는 아래 DbOnlyAsync 가 보여 준다.
            return kind == CommandKind.Stop ? Decision.Execute : Decision.Unknown;
        }
        if (!acquired) return Decision.Duplicate;

        // 락 TTL 이 지난 뒤 다시 온 메시지는 락을 새로 잡는다. 그래서 영속 기록을 한 번 더 본다.
        if (await log.HasActiveAsync(key)) return Decision.Duplicate;
        await log.RecordAsync(key);
        return Decision.Execute;
    }

    // 비교용: 락 없이 DB 만 확인하는 방식. 확인과 기록 사이에 다른 처리가 끼어들 수 있다(TOCTOU).
    public static async Task<Decision> DbOnlyAsync(string key, ICommandLog log)
    {
        if (await log.HasActiveAsync(key)) return Decision.Duplicate;
        await log.RecordAsync(key);
        return Decision.Execute;
    }
}
