// 시험 실행기. 패키지 없이 돌리려고 xUnit 대신 직접 확인한다.
// dotnet run   (실패가 있으면 종료 코드 1)

var failed = 0;
void Check(string name, bool ok)
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}");
    if (!ok) failed++;
}

// 처리 후 커밋
{
    var p = new Partition("c1", "c2");
    var done = new List<string>();
    await Consumer.PollAsync(p, m => { done.Add(m); return Task.CompletedTask; }, StartFrom.Latest);
    Check("처음 뜰 때 Latest 면 꺼져 있던 동안의 명령을 건너뛴다 (고치기 전)", done.Count == 0);
}
{
    var p = new Partition("c1", "c2", "c3");
    var done = new List<string>();
    var failOnce = true;
    Task Flaky(string m)
    {
        if (m == "c2" && failOnce) { failOnce = false; throw new TimeoutException("device timeout"); }
        done.Add(m);
        return Task.CompletedTask;
    }
    try { await Consumer.PollAsync(p, Flaky, StartFrom.Earliest); } catch (TimeoutException) { }
    await Consumer.PollAsync(p, Flaky, StartFrom.Earliest);
    Check("처리 중 실패하면 그 메시지부터 다시 받는다", done.SequenceEqual(["c1", "c2", "c3"]));
}
{
    var w = new WatermarkTracker(start: 0);
    w.Complete(0);
    w.Complete(2);
    var stuck = w.CommitOffset;
    w.Complete(1);
    Check("병렬 처리 중에는 빠짐없이 끝난 지점까지만 커밋한다", stuck == 1 && w.CommitOffset == 3);
}

// 중복 확인
{
    var locks = new MemLocks();
    var log = new MemLog();
    var first = await Dedupe.DecideAsync("a1", CommandKind.Start, locks, log);
    var second = await Dedupe.DecideAsync("a1", CommandKind.Start, locks, log);
    Check("처음 온 명령만 실행한다", first == Decision.Execute && second == Decision.Duplicate);

    locks.ExpireAll();
    Check("락이 만료된 뒤 재전달돼도 명령 기록이 막는다",
        await Dedupe.DecideAsync("a1", CommandKind.Start, locks, log) == Decision.Duplicate);

    var broken = new BrokenLocks();
    Check("캐시가 죽으면 시작 명령은 실행하지 않는다",
        await Dedupe.DecideAsync("a2", CommandKind.Start, broken, log) == Decision.Unknown);
    Check("캐시가 죽어도 정지 명령은 통과시킨다",
        await Dedupe.DecideAsync("a3", CommandKind.Stop, broken, log) == Decision.Execute);
}
{
    var log = new MemLog();
    var both = await Task.WhenAll(Dedupe.DbOnlyAsync("a1", log), Dedupe.DbOnlyAsync("a1", log));
    Check("DB 만 보면 동시에 온 같은 명령이 둘 다 실행된다 (캐시 장애 때 DB 로 우회하지 않는 이유)",
        both.All(d => d == Decision.Execute));

    var locked = await Task.WhenAll(
        Dedupe.DecideAsync("b1", CommandKind.Start, new SharedLocks(), log),
        Dedupe.DecideAsync("b1", CommandKind.Start, new SharedLocks(), log),
        Dedupe.DecideAsync("b1", CommandKind.Start, new SharedLocks(), log));
    Check("락을 함께 쓰면 하나만 실행된다", locked.Count(d => d == Decision.Execute) == 1);
}

// 동작 시간 보호
{
    int[] allowed = [60, 180, 300];
    Check("허용 값은 그대로", RunGuard.Clamp(180, allowed) == 180);
    Check("목록 밖 값은 안쪽으로 보정", RunGuard.Clamp(250, allowed) == 180 && RunGuard.Clamp(99999, allowed) == 300);
    Check("값이 없거나 너무 작으면 가장 짧은 값", RunGuard.Clamp(null, allowed) == 60 && RunGuard.Clamp(5, allowed) == 60);

    var t0 = DateTimeOffset.UnixEpoch;
    Run[] runs = [new("a", t0, 60), new("b", t0, 300)];
    Check("워치독은 시간과 여유가 모두 지난 장비만 고른다",
        !RunGuard.Overdue(runs, t0.AddSeconds(65)).Any()
        && RunGuard.Overdue(runs, t0.AddSeconds(71)).SequenceEqual(["a"]));

    var (stop, watch) = RunGuard.TakeOver(runs, t0.AddSeconds(100));
    Check("인계 시 이미 끝났어야 할 동작은 바로 멈추고 나머지는 계속 감시한다",
        stop.SequenceEqual(["a"]) && watch.Single().DeviceId == "b");
}

Console.WriteLine(failed == 0 ? "모두 통과" : $"{failed}건 실패");
return failed == 0 ? 0 : 1;

sealed class MemLocks : ILockStore
{
    private readonly HashSet<string> _keys = [];
    public Task<bool> SetIfAbsentAsync(string key, TimeSpan ttl) => Task.FromResult(_keys.Add(key));
    public void ExpireAll() => _keys.Clear();
}

// 여러 인스턴스가 같은 Redis 를 보는 상황
sealed class SharedLocks : ILockStore
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> Keys = new();
    public Task<bool> SetIfAbsentAsync(string key, TimeSpan ttl) => Task.FromResult(Keys.TryAdd(key, 0));
}

sealed class BrokenLocks : ILockStore
{
    public Task<bool> SetIfAbsentAsync(string key, TimeSpan ttl) =>
        Task.FromException<bool>(new InvalidOperationException("connection refused"));
}

sealed class MemLog : ICommandLog
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _active = new();

    public async Task<bool> HasActiveAsync(string key)
    {
        await Task.Delay(5); // DB 왕복
        return _active.ContainsKey(key);
    }

    public async Task RecordAsync(string key)
    {
        await Task.Delay(5);
        _active.TryAdd(key, 0);
    }
}
