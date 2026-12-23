// 장비 동작 시간 보호
// 1. 허용 목록에 없는 동작 시간은 목록 안의 값으로 보정한다. 그대로 넘기면 장비가 멈추지 않을 수 있다.
// 2. 정지 명령이 유실돼도 시간이 지나면 소프트웨어 워치독이 강제로 멈춘다.
// 3. 다른 인스턴스가 일을 넘겨받을 때, 저장된 진행 중 동작을 읽어 워치독 대상에 다시 올린다.
// 허용 목록 값은 예시다. 실제 값은 현장 설정에서 온다.

public sealed record Run(string DeviceId, DateTimeOffset StartedAt, int DurationSec);

public static class RunGuard
{
    public static int Clamp(int? requestedSec, IReadOnlyCollection<int> allowed)
    {
        if (allowed.Count == 0) throw new ArgumentException("허용 목록이 비어 있다");
        var sorted = allowed.Order().ToArray();
        var n = requestedSec ?? 0;
        // 요청 이하인 값 중 가장 큰 것. 없으면 가장 짧은 값
        var fit = sorted.Where(s => s <= n).DefaultIfEmpty(sorted[0]).Max();
        return fit;
    }

    public static IEnumerable<string> Overdue(IEnumerable<Run> runs, DateTimeOffset now, int graceSec = 10) =>
        runs.Where(r => now > r.StartedAt.AddSeconds(r.DurationSec + graceSec)).Select(r => r.DeviceId);

    // 인계 시점: 이미 시간이 지난 것은 즉시 정지 대상, 나머지는 계속 감시
    public static (List<string> StopNow, List<Run> Watch) TakeOver(IEnumerable<Run> persisted, DateTimeOffset now)
    {
        var all = persisted.ToList();
        var stop = Overdue(all, now, graceSec: 0).ToList();
        return (stop, all.Where(r => !stop.Contains(r.DeviceId)).ToList());
    }
}
