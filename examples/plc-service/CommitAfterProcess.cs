// 처리가 끝난 메시지까지만 오프셋을 커밋하는 소비자
// 명령을 잃는 경로는 둘이었다.
// 1) 시작 위치 Latest: 그룹에 커밋된 오프셋이 없을 때(새 그룹, 오프셋 만료)만 쓰이고, 그때 쌓여 있던 명령을 건너뛴다.
//    그룹 ID 가 고정이면 평소 재시작에는 관여하지 않는다.
// 2) 자동 커밋: 정해진 간격으로 받은 위치까지 커밋하므로, 처리 전에 커밋된 뒤 죽으면 그 명령은 다시 오지 않는다.
// 실제 코드는 Confluent.Kafka 에서 EnableAutoCommit = false, AutoOffsetReset = Earliest 로 두고 처리 후 커밋한다.
// 이 예제의 '고치기 전' 시험은 1) 만 재현한다. 2) 는 고친 쪽(처리하다 실패하면 같은 메시지부터 다시 받음)만 보인다.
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
