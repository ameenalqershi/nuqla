using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Npgsql;

namespace Demo;

/// <summary>Runs many stories at once in demo time, one step at a time and always the earliest first.
/// With a null clock it runs in real time instead: the demo that stays alive.</summary>
internal sealed class DemoEngine(HttpClient api, HttpClient outsideHttp, OutsideWorld outside, NpgsqlDataSource data, DemoClock? clock, DateTimeOffset end)
{
    private readonly PriorityQueue<TaskCompletionSource, (DateTimeOffset, long)> waiting = new();
    private TaskCompletionSource turn = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long order;
    private static readonly System.Text.Json.JsonSerializerOptions Sparse = new(System.Text.Json.JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    public readonly Random Dice = clock is null ? new Random() : new Random(20261219);
    public readonly SortedDictionary<string, (int Times, string First)> Faults = [];
    public long Requests;
    /// <summary>Real time spent, by step: what makes the demo slow.</summary>
    public readonly Dictionary<string, (long Times, double Milliseconds)> Cost = [];
    private void Spent(string on, long since)
    {
        var ms = System.Diagnostics.Stopwatch.GetElapsedTime(since).TotalMilliseconds;
        lock (Cost) { var old = Cost.GetValueOrDefault(on); Cost[on] = (old.Times + 1, old.Milliseconds + ms); }
    }
    public DateTimeOffset End => end;
    public DateTimeOffset Now => clock?.GetUtcNow() ?? DateTimeOffset.UtcNow;
    public bool Live => clock is null;

    public bool Chance(double of) { lock (Dice) return Dice.NextDouble() < of; }
    public int Roll(int from, int below) { lock (Dice) return Dice.Next(from, below); }
    public T Pick<T>(IReadOnlyList<T> from) => from[Roll(0, from.Count)];

    public Task Until(DateTimeOffset at)
    {
        if (clock is null) return at > Now ? Task.Delay(at - Now) : Task.CompletedTask;
        var wake = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        waiting.Enqueue(wake, (at < Now ? Now : at, order++));
        turn.SetResult();
        return wake.Task;
    }
    public Task After(double seconds) => Until(Now.AddSeconds(seconds));

    public void Start(DateTimeOffset at, string name, Func<Task> story)
    {
        if (clock is null) { _ = Live(); return; }
        var wake = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        waiting.Enqueue(wake, (at, order++));
        _ = Run();
        async Task Run() { await wake.Task; await Guarded(); turn.SetResult(); }
        async Task Live() { await Until(at); await Guarded(); }
        async Task Guarded()
        {
            try { await story(); }
            catch (Exception e)
            {
                var key = e is DemoFault f ? $"{name} > {Regex.Replace(f.Step, "[0-9a-f-]{32,36}", "ID")} {f.Status} {f.Code}" : $"{name} > {e.GetType().Name}";
                lock (Faults) Faults[key] = Faults.TryGetValue(key, out var old) ? (old.Times + 1, old.First) : (1, e is DemoFault ? e.Message : e.ToString());
            }
        }
    }

    /// <summary>Plays everything up to the end. What is unfinished then stays unfinished: the trips on the road now.</summary>
    public async Task PlayAsync(Action<DateTimeOffset> daily)
    {
        var day = Now.Date;
        await using var db = await data.OpenConnectionAsync();
        await using var move = new NpgsqlCommand("UPDATE demo_clock.moment SET at=$1", db) { Parameters = { new() { Value = Now.UtcDateTime } } };
        while (waiting.TryDequeue(out var wake, out var at))
        {
            if (at.Item1 > end) return;
            if (at.Item1 > Now)
            {
                clock!.Set(at.Item1);
                move.Parameters[0].Value = Now.UtcDateTime;
                await move.ExecuteNonQueryAsync();
            }
            if (Now.Date != day) { day = Now.Date; daily(Now); }
            turn = new(TaskCreationOptions.RunContinuationsAsynchronously);
            wake.SetResult();
            await turn.Task;
        }
    }

    /// <summary>Wakes the workers of the API until they have done what the story waits for.</summary>
    public async Task<bool> WorkersAsync(string what, Func<Task<bool>> done, int tries = 60, bool needed = true)
    {
        var since = System.Diagnostics.Stopwatch.GetTimestamp();
        clock?.Ring();
        for (var i = 0; i < tries; i++)
        {
            if (await done()) { Spent("wait: " + what, since); return true; }
            await Task.Delay(clock is null ? 500 : Math.Min(50, 4 + i * 2));
            if (i % 3 == 2) clock?.Ring();
        }
        Spent("wait in vain: " + what, since);
        return !needed ? false : throw new InvalidOperationException($"The workers did not finish: {what}");
    }
    public async Task RingAsync(int real = 40) { var since = System.Diagnostics.Stopwatch.GetTimestamp(); clock?.Ring(); await Task.Delay(real); Spent("workers", since); }

    public async Task<List<object?[]>> Query(string sql, params object[] values)
    {
        await using var command = data.CreateCommand(sql);
        foreach (var value in values) command.Parameters.Add(new() { Value = value });
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<object?[]>();
        while (await reader.ReadAsync()) { var row = new object[reader.FieldCount]; reader.GetValues(row); rows.Add(row.Select(v => v is DBNull ? null : v).ToArray()); }
        return rows;
    }

    public string Code(string phone) => Regex.Match(outside.Message(phone) ?? throw new InvalidOperationException("No message arrived."), @"\d{4,8}").Value;

    public async Task StoreAsync(JsonNode ticket, byte[] bytes)
    {
        using var put = new HttpRequestMessage(HttpMethod.Put, (string)ticket["uploadUrl"]!) { Content = new ByteArrayContent(bytes) };
        put.Content.Headers.ContentType = new((string)ticket["contentType"]!);
        foreach (var header in ticket["requiredHeaders"]!.AsArray())
        {
            var (name, value) = ((string)header!["name"]!, (string)header["value"]!);
            if (name.Equals("content-type", StringComparison.OrdinalIgnoreCase)) continue;
            if (!put.Headers.TryAddWithoutValidation(name, value)) put.Content.Headers.TryAddWithoutValidation(name, value);
        }
        using var stored = await outsideHttp.SendAsync(put);
        stored.EnsureSuccessStatusCode();
    }

    public async Task<JsonNode> SendAsync(string token, HttpMethod method, string path, object? body = null, long? version = null)
    {
        using var request = new HttpRequestMessage(method, "/api/v1/" + path);
        if (token.Length > 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (method != HttpMethod.Get) request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        if (version is { } v) request.Headers.TryAddWithoutValidation("If-Match", $"\"{v}\"");
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType(), options: Sparse);
        Interlocked.Increment(ref Requests);
        var since = System.Diagnostics.Stopwatch.GetTimestamp();
        using var response = await api.SendAsync(request);
        Spent($"{method} {Regex.Replace(path.Split('?')[0], "[0-9a-f-]{32,36}", "ID")}", since);
        var text = await response.Content.ReadAsStringAsync();
        if (response.IsSuccessStatusCode) return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
        JsonNode? problem = null;
        try { problem = JsonNode.Parse(text); } catch (System.Text.Json.JsonException) { }
        throw new DemoFault($"{method} {path.Split('?')[0]}", (int)response.StatusCode, (string?)problem?["code"] ?? "", (string?)problem?["detail"] ?? (string?)problem?["title"] ?? text);
    }
}
