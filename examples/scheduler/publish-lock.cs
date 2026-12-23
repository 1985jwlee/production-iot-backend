// 자동 살수 스케줄러의 발행 락
// 스케줄러의 두 작업이 같은 현장에 동시에 명령을 내던 문제가 있었다. 발행 직전에 락을 잡게 했다.
//   - 인스턴스가 여럿이면 리더 하나만 판단을 돌린다 (리더 락)
//   - 같은 현장, 같은 시간 슬롯에는 한 번만 발행한다 (발행 락)
//   - 해제는 내가 잡은 락일 때만 한다. 실제로는 Redis 에서 Lua 스크립트로 비교와 삭제를 한 번에 한다
//   - 락 저장소가 죽으면 발행하지 않는다
// .NET 10 파일 기반 실행: dotnet run publish-lock.cs

using System.Collections.Concurrent;

var failed = 0;
void Check(string name, bool ok)
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}");
    if (!ok) failed++;
}

{
    var store = new MemStore();
    var published = new ConcurrentBag<string>();
    var jobA = new Publisher(store, "job-a", published);
    var jobB = new Publisher(store, "job-b", published);

    await Task.WhenAll(jobA.TryPublishAsync("site-7", "2026-07-01T03"), jobB.TryPublishAsync("site-7", "2026-07-01T03"));
    Check("두 작업이 같은 현장·슬롯에 동시에 와도 한 번만 발행한다", published.Count == 1);

    await jobB.TryPublishAsync("site-7", "2026-07-01T04");
    Check("다음 슬롯은 따로 발행한다", published.Count == 2);
}
{
    var store = new MemStore();
    store.TrySet("leader", "instance-1");
    Check("남이 잡은 락은 지우지 못한다", !store.DeleteIfOwner("leader", "instance-2") && store.Get("leader") == "instance-1");
    Check("내가 잡은 락만 지운다", store.DeleteIfOwner("leader", "instance-1") && store.Get("leader") is null);
}
{
    var published = new ConcurrentBag<string>();
    var p = new Publisher(new BrokenStore(), "job-a", published);
    var ok = await p.TryPublishAsync("site-7", "2026-07-01T03");
    Check("락 저장소가 죽으면 발행하지 않는다", !ok && published.IsEmpty);
}

Console.WriteLine(failed == 0 ? "모두 통과" : $"{failed}건 실패");
return failed == 0 ? 0 : 1;

interface ILockStore
{
    bool TrySet(string key, string owner); // SET key owner NX PX ttl
    bool DeleteIfOwner(string key, string owner); // if GET key == owner then DEL key
}

sealed class Publisher(ILockStore store, string owner, ConcurrentBag<string> outbox)
{
    public async Task<bool> TryPublishAsync(string siteId, string slot)
    {
        var key = $"publish:{siteId}:{slot}";
        bool acquired;
        try { acquired = store.TrySet(key, owner); }
        catch (Exception) { return false; } // 판단할 수 없으면 발행하지 않는다
        if (!acquired) return false;

        await Task.Delay(5); // 판단과 기록
        outbox.Add($"{siteId}@{slot}"); // 실제로는 outbox 행 저장. 발행은 릴레이가 한다
        // 슬롯 락은 일부러 풀지 않는다. TTL 로 사라질 때까지 같은 슬롯의 재발행을 막는다
        return true;
    }
}

sealed class MemStore : ILockStore
{
    private readonly ConcurrentDictionary<string, string> _keys = new();
    public bool TrySet(string key, string owner) => _keys.TryAdd(key, owner);
    public bool DeleteIfOwner(string key, string owner) =>
        _keys.TryRemove(new KeyValuePair<string, string>(key, owner));
    public string? Get(string key) => _keys.TryGetValue(key, out var v) ? v : null;
}

sealed class BrokenStore : ILockStore
{
    public bool TrySet(string key, string owner) => throw new InvalidOperationException("connection refused");
    public bool DeleteIfOwner(string key, string owner) => throw new InvalidOperationException("connection refused");
}
