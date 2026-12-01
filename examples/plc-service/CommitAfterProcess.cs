// 처리가 끝난 메시지까지만 오프셋을 커밋하는 소비자
// 처음에는 자동 커밋에 시작 위치 Latest 였다. 이 조합이면 서비스가 꺼져 있던 동안 들어온 명령을 재시작 후 건너뛴다.
// 실제 코드는 Confluent.Kafka 에서 EnableAutoCommit = false, AutoOffsetReset = Earliest 로 두고 처리 후 커밋한다.
// 여기서는 파티션을 리스트로 흉내 낸다.

public enum StartFrom { Earliest, Latest }

public sealed class Partition(params string[] messages)
{
    public List<string> Log { get; } = [.. messages];
    public int? Committed { get; set; } // 다음에 읽을 오프셋. 커밋 기록이 없으면 null
}

public static class Consumer
{
    public static async Task PollAsync(Partition p, Func<string, Task> handle, StartFrom start)
    {
        var offset = p.Committed ?? (start == StartFrom.Earliest ? 0 : p.Log.Count);
        while (offset < p.Log.Count)
        {
            await handle(p.Log[offset]); // 실패하면 예외가 나가고 커밋하지 않는다. 다음 poll 은 같은 메시지부터
            offset++;
            p.Committed = offset;
        }
    }
}

// 현장이 다르면 명령을 병렬로 처리하므로, 한 파티션 안에서도 완료 순서가 오프셋 순서와 다르다.
// 그래서 "앞에서부터 빠짐없이 끝난 지점"(워터마크)까지만 커밋한다.
// 3번이 먼저 끝나도 2번이 안 끝났으면 커밋 위치는 2에 머문다. 재시작하면 2, 3을 다시 받고 3은 중복 확인에서 걸러진다.
public sealed class WatermarkTracker(long start)
{
    private readonly SortedSet<long> _done = [];
    public long CommitOffset { get; private set; } = start; // 커밋할 값 = 다음에 읽을 오프셋

    public void Complete(long offset)
    {
        if (offset < CommitOffset) return;
        _done.Add(offset);
        while (_done.Remove(CommitOffset)) CommitOffset++;
    }
}
