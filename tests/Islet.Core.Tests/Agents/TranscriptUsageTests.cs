using System.Text;
using Islet.Core.Agents.Usage;
using Islet.Core.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Islet.Core.Tests.Agents;

public sealed class TranscriptUsageTests : IDisposable
{
    // Shaped like Claude Code's transcript lines (made-up ids and numbers; no real content).
    private const string Reply1 = """{"type":"assistant","timestamp":"2026-11-05T06:30:00.000Z","requestId":"req_1","cwd":"D:\\code\\islet","message":{"id":"msg_1","model":"claude-opus-5-5","content":[{"type":"text","text":"(not read)"}],"usage":{"input_tokens":10,"output_tokens":200,"cache_creation_input_tokens":3000,"cache_read_input_tokens":50000,"cache_creation":{"ephemeral_5m_input_tokens":1000,"ephemeral_1h_input_tokens":2000}}}}""";
    private const string Reply1Again = """{"type":"assistant","timestamp":"2026-11-05T06:30:01.000Z","requestId":"req_1","cwd":"D:\\code\\islet","message":{"id":"msg_1","model":"claude-opus-5-5","content":[{"type":"tool_use"}],"usage":{"input_tokens":10,"output_tokens":200,"cache_creation_input_tokens":3000,"cache_read_input_tokens":50000,"cache_creation":{"ephemeral_5m_input_tokens":1000,"ephemeral_1h_input_tokens":2000}}}}""";
    private const string Reply2 = """{"type":"assistant","timestamp":"2026-11-05T07:00:00.000Z","requestId":"req_2","cwd":"/home/me/site/","message":{"id":"msg_2","model":"claude-sonnet-5-5","usage":{"input_tokens":5,"output_tokens":50,"cache_creation_input_tokens":400,"cache_read_input_tokens":0}}}""";
    private const string Synthetic = """{"type":"assistant","timestamp":"2026-11-05T07:01:00.000Z","message":{"id":"msg_s","model":"<synthetic>","usage":{"input_tokens":0,"output_tokens":0}}}""";
    private const string User = """{"type":"user","timestamp":"2026-11-05T07:02:00.000Z","message":{"role":"user","content":"hello usage"}}""";

    private readonly TempDirectory _temp = new();
    private readonly UsageStore _store;

    public TranscriptUsageTests()
    {
        var db = new IsletDatabase(_temp.Paths, NullLogger<IsletDatabase>.Instance, pooling: false);
        db.Initialize();
        _store = new UsageStore(db);
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void A_reply_line_gives_its_tokens_model_project_and_cache_writes_by_ttl()
    {
        var reply = TranscriptUsage.Parse(Reply1)!;
        reply.Key.ShouldBe("msg_1:req_1");
        reply.Model.ShouldBe("claude-opus-5-5");
        reply.Project.ShouldBe("islet");
        reply.At.ShouldBe(new DateTimeOffset(2026, 11, 5, 6, 30, 0, TimeSpan.Zero));
        (reply.Input, reply.Output, reply.CacheWrite5m, reply.CacheWrite1h, reply.CacheRead).ShouldBe((10L, 200L, 1000L, 2000L, 50000L));
        reply.Total.ShouldBe(53210);

        // Without the per-TTL split, all cache writes count as 5-minute.
        var older = TranscriptUsage.Parse(Reply2)!;
        (older.CacheWrite5m, older.CacheWrite1h).ShouldBe((400L, 0L));
        older.Project.ShouldBe("site");
    }

    [Theory]
    [InlineData(Synthetic)]
    [InlineData(User)]
    [InlineData("""{"type":"assistant","message":{"id":"x","model":"claude-opus-5-5","usage":{"input_tokens":1}}}""")]
    [InlineData("""{"type":"assistant","timestamp":"2026-11-05T07:00:00Z","message":{"model":"claude-opus-5-5","usage":"oops"}}""")]
    [InlineData("""{"type":"assistant","usage" truncated""")]
    [InlineData("")]
    [InlineData("not json at all, but mentions \"usage\"")]
    public void Lines_that_are_not_usable_replies_are_skipped(string line) =>
        TranscriptUsage.Parse(line).ShouldBeNull();

    [Fact]
    public void Reading_takes_whole_lines_only_and_resumes_where_it_stopped()
    {
        var partial = Reply2[..40];
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes($"{Reply1}\r\n{User}\n{Reply1Again}\n{partial}"));
        var (first, offset) = TranscriptUsage.ReadFrom(stream, 0);
        first.Select(r => r.Key).ShouldBe(["msg_1:req_1", "msg_1:req_1"]);
        offset.ShouldBe(stream.Length - partial.Length);

        // The writer finishes the line; the next read starts at the offset and sees only it.
        using var grown = new MemoryStream(Encoding.UTF8.GetBytes($"{Reply1}\r\n{User}\n{Reply1Again}\n{Reply2}\n"));
        var (second, end) = TranscriptUsage.ReadFrom(grown, offset);
        second.Single().Key.ShouldBe("msg_2:req_2");
        end.ShouldBe(grown.Length);
    }

    [Fact]
    public void A_reply_split_over_lines_and_reads_is_stored_once()
    {
        _store.Add("a.jsonl", [TranscriptUsage.Parse(Reply1)!, TranscriptUsage.Parse(Reply1Again)!], 100);
        _store.Add("a.jsonl", [TranscriptUsage.Parse(Reply1Again)!, TranscriptUsage.Parse(Reply2)!], 200);
        var stored = _store.Since(DateTimeOffset.MinValue);
        stored.Count.ShouldBe(2);
        stored.Sum(r => r.Output).ShouldBe(250);
        _store.OffsetOf("a.jsonl").ShouldBe(200);
        _store.OffsetOf("other.jsonl").ShouldBe(0);
    }

    [Fact]
    public void A_truncated_file_is_read_again_without_double_counting()
    {
        var text = $"{Reply1}\n{Reply2}\n";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        var (replies, _) = TranscriptUsage.ReadFrom(stream, offset: 10_000);
        replies.Count.ShouldBe(2);
        _store.Add("b.jsonl", replies, stream.Length);
        _store.Add("b.jsonl", replies, stream.Length);
        _store.Since(DateTimeOffset.MinValue).Count.ShouldBe(2);
    }

    [Fact]
    public void Old_replies_are_pruned_after_ninety_days()
    {
        _store.Add("c.jsonl", [TranscriptUsage.Parse(Reply1)!], 1);
        var now = new DateTimeOffset(2026, 11, 5, 6, 30, 0, TimeSpan.Zero);
        _store.Prune(now + UsageStore.KeepFor - TimeSpan.FromMinutes(1)).ShouldBe(0);
        _store.Prune(now + UsageStore.KeepFor + TimeSpan.FromMinutes(1)).ShouldBe(1);
    }
}
