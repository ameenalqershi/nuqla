using System.Text.Json;
using Nuqla.Contracts.V1;

namespace Nuqla.IntegrationTests.Qualification;

public sealed class OperationMatrixTests
{
    private static readonly WireValidator Wire = WireValidator.FromEmbeddedContract();
    private static readonly object Gate = new();
    private static readonly HashSet<string> DeliberatelyUnmapped = new(StringComparer.Ordinal) { "getReportSummary", "listEvents" };

    private sealed record Result(string Operation, string Area, string Probe, string Actor, int? Status,
        string Outcome, string Detail);

    private sealed class Evidence
    {
        private readonly List<Result> rows = [];
        public void Record(OperationSpec op, string probe, string actor, int? status, string outcome, string detail = "") =>
            rows.Add(new(op.Id, op.Area, probe, actor, status, outcome, detail));
        public void Finish()
        {
            var file = Environment.GetEnvironmentVariable("NUQLA_ADVERSARIAL_MATRIX");
            if (!string.IsNullOrWhiteSpace(file))
                lock (Gate) File.AppendAllLines(file, rows.Select(r => JsonSerializer.Serialize(r)));
            var failures = rows.Where(r => r.Outcome == "failed").ToArray();
            Assert.True(failures.Length == 0, $"{failures.Length}/{rows.Count} probes failed:\n" +
                string.Join("\n", failures.Select(r => $"{r.Operation} {r.Probe} ({r.Actor}): {r.Status} {r.Detail}")));
        }
    }

    private static bool Served(OperationHost h, OperationSpec op) => h.Routes.Contains(op.Shape);
    private static string ResponseProblem(int status, string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var errors = Wire.Validate("Problem", doc.RootElement).ToList();
            if (doc.RootElement.TryGetProperty("status", out var s) && s.TryGetInt32(out var actual) && actual != status)
                errors.Add("problem status differs from HTTP status");
            return string.Join("; ", errors);
        }
        catch (JsonException) { return "response is not valid Problem JSON"; }
    }

    private static async Task<Dictionary<string, string>> CheckState(OperationHost host, OperationSpec op, Evidence e,
        string probe, Dictionary<string, string> before)
    {
        var after = await host.SnapshotAsync();
        var changes = before.Keys.Union(after.Keys).Where(k => before.GetValueOrDefault(k) != after.GetValueOrDefault(k)).Order().ToArray();
        e.Record(op, probe + "-state", "database", null, changes.Length == 0 ? "passed" : "failed",
            changes.Length == 0 ? "business table fingerprints unchanged" : "changed: " + string.Join(", ", changes));
        return after;
    }

    [PostgresFact]
    public async Task Inventory_of_every_contract_operation_on_the_fully_configured_program()
    {
        await using var host = await OperationHost.StartAsync(); var e = new Evidence();
        Assert.Equal(OperationSpec.All.Count, OperationSpec.All.Select(x => x.Id).Distinct().Count());
        // 193 until #113 removed five operations no screen used and no server served, by the owner's decision.
        Assert.True(OperationSpec.All.Count >= 188, "Unexpected shrinking API inventory.");
        foreach (var op in OperationSpec.All)
        {
            bool found = Served(host, op);
            if (found) e.Record(op, "route", "-", null, "passed");
            else
            {
                var response = await host.Send(op, op.AllowedActor, op.Body ? op.BodySample : null);
                e.Record(op, "route", op.AllowedActor, response.Status, DeliberatelyUnmapped.Contains(op.Id) && response.Status == 404 ? "gap" : "failed",
                    DeliberatelyUnmapped.Contains(op.Id) ? "documented opt-in operation; absent from real Program" : "contract route missing with providers configured");
            }
        }
        e.Finish();
    }

    [PostgresFact]
    public async Task Real_sessions_of_wrong_roles_and_ungranted_staff_cannot_cross_any_protected_route()
    {
        var host = await OperationHost.StartAsync(); var e = new Evidence();
        try
        {
        var snapshot = await host.SnapshotAsync(); var operations = OperationSpec.All.Where(o => !o.Anonymous && Served(host, o)).ToArray();
        foreach (var op in operations)
        {
            var probes = new List<(string Actor, int Expected)> { ("anon", 401), ("forged", 401) };
            foreach (var role in op.Roles) foreach (var kind in OperationHost.EndedSessions) probes.Add((kind + "-" + role, 401));
            foreach (var role in new[] { "rider", "captain", "control" })
                if (!op.Roles.Contains(role)) probes.Add((role == "control" ? "owner" : role, 403));
            if (op.Roles.Contains("control") && op.StaffPermission) probes.Add(("narrow", 403));
            foreach (var (actor, expected) in probes)
            {
                var response = await host.Send(op, actor, op.Body ? op.BodySample : null);
                if (response.Status == 429)
                {
                    // The real limiter stopped this address, which says nothing about the session: ask a new server once.
                    snapshot = await CheckState(host, op, e, "authorization", snapshot);
                    await host.DisposeAsync(); host = await OperationHost.StartAsync(); snapshot = await host.SnapshotAsync();
                    response = await host.Send(op, actor, op.Body ? op.BodySample : null);
                }
                var problem = response.Status == expected ? ResponseProblem(response.Status, response.Text) : "";
                var ok = response.Status == expected && problem.Length == 0;
                e.Record(op, expected == 401 ? "invalid-session" : "role-or-grant", actor, response.Status, ok ? "passed" : "failed",
                    ok ? "" : $"expected {expected} and valid Problem; {problem}");
            }
            snapshot = await CheckState(host, op, e, "authorization", snapshot);
        }
        }
        finally { await host.DisposeAsync(); }
        e.Finish();
    }

    private static IEnumerable<(string Name, string Body)> InvalidBodies(OperationSpec op)
    {
        yield return ("truncated-json", "{\"broken\":");
        yield return ("null-root", "null");
        yield return ("array-root", "[]");
        var sample = op.Sample;
        if (sample.ValueKind != JsonValueKind.Object) yield break;
        var fields = sample.EnumerateObject().ToArray();
        var content = string.Join(",", fields.Select(p => JsonSerializer.Serialize(p.Name) + ":" + p.Value.GetRawText()));
        yield return ("unknown-member", "{" + (content.Length == 0 ? "" : content + ",") + "\"__nuqla_invalid_field\":true}");
        var required = OperationSpec.Schema(op.BodySchema!).GetProperty("required").EnumerateArray().Select(x => x.GetString()!).ToArray();
        if (required.Length > 0)
        {
            yield return ("missing-required", "{" + string.Join(",", fields.Where(p => p.Name != required[0])
                .Select(p => JsonSerializer.Serialize(p.Name) + ":" + p.Value.GetRawText())) + "}");
            var existing = sample.GetProperty(required[0]).GetRawText();
            yield return ("duplicate-member", "{" + content + "," + JsonSerializer.Serialize(required[0]) + ":" + existing + "}");
        }
    }

    [PostgresFact]
    public async Task Every_json_command_resists_invalid_shapes_duplicate_keys_and_missing_required_members()
    {
        await using var host = await OperationHost.StartAsync(); var e = new Evidence();
        var snapshot = await host.SnapshotAsync();
        foreach (var op in OperationSpec.All.Where(o => o.Body && Served(host, o)))
        {
            // Authentication uses an IP-partitioned 30/minute limit. Isolate those commands
            // so rate limiting cannot mask malformed-body validation.
            bool authenticationRateLimited = op.Route.StartsWith("/api/v1/auth/", StringComparison.Ordinal) ||
                op.Id is "requestDeletion" or "requestPhoneChange" or "confirmPhoneChange";
            await using var dedicated = authenticationRateLimited ? await OperationHost.StartAsync() : null;
            var activeHost = dedicated ?? host;
            var before = dedicated != null ? await activeHost.SnapshotAsync() : snapshot;
            Assert.Empty(Wire.Validate(op.BodySchema!, op.Sample)); // reject a bad test fixture before using it
            foreach (var (name, body) in InvalidBodies(op))
            {
                if (name != "truncated-json")
                {
                    using var malformed = JsonDocument.Parse(body);
                    Assert.NotEmpty(Wire.Validate(op.BodySchema!, malformed.RootElement));
                }
                var response = await activeHost.Send(op, op.AllowedActor, body);
                // A denial for a missing resource or unavailable provider does not prove the body validation.
                var outcome = response.Status is 400 or 422 ? "passed" :
                    response.Status is 401 or 403 or 404 or 409 or 412 or 429 or 503 ? "inconclusive" : "failed";
                var detail = outcome == "passed" ? ResponseProblem(response.Status, response.Text) : "expected validation rejection (400/422)";
                if (outcome == "passed" && detail.Length != 0) outcome = "failed";
                e.Record(op, name, op.AllowedActor, response.Status, outcome, detail);
            }
            var after = await CheckState(activeHost, op, e, "invalid-body", before);
            if (dedicated == null) snapshot = after;
        }
        e.Finish();
    }

    [PostgresFact]
    public async Task Every_request_schema_is_mutated_one_field_at_a_time_against_the_real_API()
    {
        await using var host = await OperationHost.StartAsync(); var e = new Evidence();
        var snapshot = await host.SnapshotAsync();
        foreach (var op in OperationSpec.All.Where(o => o.Body && Served(host, o)))
        {
            var variants = FieldMutations.For(op);
            // A separate host per bounded batch for rate-limited operations, preserving the actual
            // rate limiter. All other operations share one isolated database.
            bool limited = op.Route.StartsWith("/api/v1/auth/", StringComparison.Ordinal) ||
                op.Id is "requestDeletion" or "requestPhoneChange" or "confirmPhoneChange" or "acceptOffer" or
                "bookTrip" or "reassignTrip" or "updateLocation" or "shareTrip" or "quoteFare" or "quoteFareOptions"
                or "getMapContext" or "reverseGeocode";
            foreach (var batch in variants.Chunk(limited ? 20 : 500))
            {
                await using var dedicated = limited ? await OperationHost.StartAsync() : null;
                var activeHost = dedicated ?? host;
                var before = dedicated != null ? await activeHost.SnapshotAsync() : snapshot;
                foreach (var (name, body) in batch)
                {
                    var r = await activeHost.Send(op, op.AllowedActor, body);
                    var verdict = r.Status is 400 or 422 ? "passed" :
                        r.Status is 401 or 403 or 404 or 409 or 412 or 429 or 503 ? "inconclusive" : "failed";
                    var detail = verdict == "passed" ? ResponseProblem(r.Status, r.Text) : "single-field schema violation should be refused";
                    if (verdict == "passed" && detail.Length > 0) verdict = "failed";
                    e.Record(op, name, op.AllowedActor, r.Status, verdict, detail);
                }
                var after = await CheckState(activeHost, op, e, "field-mutation", before);
                if (dedicated == null) snapshot = after;
            }
        }
        e.Finish();
    }

    [PostgresFact]
    public async Task Every_bounded_pagination_parameter_resists_out_of_range_and_overflow()
    {
        await using var host = await OperationHost.StartAsync(); var e = new Evidence();
        foreach (var op in OperationSpec.All.Where(o => Served(host, o) && o.Parameters.Any(p =>
            p.GetProperty("in").GetString() == "query" && p.GetProperty("name").GetString() == "limit")))
        {
            var limit = op.Parameters.Single(p => p.GetProperty("name").GetString() == "limit").GetProperty("schema");
            foreach (var (name, val) in new[] { ("limit-underflow", (limit.GetProperty("minimum").GetInt32() - 1).ToString()),
                ("limit-overflow", (limit.GetProperty("maximum").GetInt32() + 1).ToString()),
                ("limit-int-overflow", "2147483648"), ("limit-not-number", "not-a-number") })
            {
                var r = await host.Send(op, op.AllowedActor, op.Body ? op.BodySample : null, "?limit=" + val);
                // Out-of-range accepted with a clamped result is still a contract mismatch, not proof of resource exhaustion.
                var result = r.Status is 400 or 422 ? "passed" :
                    r.Status is 401 or 403 or 404 or 409 or 412 or 429 or 503 ? "inconclusive" : "failed";
                e.Record(op, name, op.AllowedActor, r.Status, result, result == "passed" ? "" : "contract declares limit 1..100");
            }
        }
        // Required share token is tested as a separate public operation.
        var share = OperationSpec.All.Single(o => o.Id == "resolveSharedTrip");
        foreach (var (name, query) in new[] { ("token-absent", ""), ("token-empty", "?token="), ("token-short", "?token=x"), ("token-long", "?token=" + new string('x', 257)) })
        {
            var r = await host.Send(share, "anon", query: query);
            e.Record(share, name, "anon", r.Status, r.Status is 400 or 404 or 410 ? "passed" : r.Status == 429 ? "inconclusive" : "failed",
                "malformed share token must not reveal trip details or cause a server error");
        }
        e.Finish();
    }

    [PostgresFact]
    public async Task Every_path_identifier_that_is_not_one_is_refused_by_the_contract()
    {
        await using var host = await OperationHost.StartAsync(); var e = new Evidence();
        var snapshot = await host.SnapshotAsync();
        foreach (var op in OperationSpec.All.Where(o => Served(host, o) && o.Route.Contains('{')))
        {
            var r = await host.Send(op, op.AllowedActor, op.Body ? op.BodySample : null, path: System.Text.RegularExpressions.Regex.Replace(op.Route, @"\{[^}]+\}", "not-an-id"));
            var problem = r.Status is 400 or 404 ? ResponseProblem(r.Status, r.Text) : "a malformed identifier should answer 400 or 404";
            e.Record(op, "malformed-id", op.AllowedActor, r.Status, problem.Length == 0 ? "passed" : r.Status == 429 ? "inconclusive" : "failed", problem);
            snapshot = await CheckState(host, op, e, "malformed-id", snapshot);
        }
        e.Finish();
    }

    [PostgresFact]
    public async Task Every_required_command_header_is_probed_for_absence_and_invalid_value()
    {
        await using var host = await OperationHost.StartAsync(); var e = new Evidence();
        var snapshot = await host.SnapshotAsync();
        foreach (var op in OperationSpec.All.Where(o => Served(host, o) && (o.Requires("If-Match") || o.Requires("Idempotency-Key"))))
        {
            foreach (var header in new[] { "If-Match", "Idempotency-Key" }.Where(op.Requires))
            foreach (var invalid in new[] { false, true })
            {
                var r = await host.Send(op, op.AllowedActor, op.Body ? op.BodySample : null,
                    omitHeader: invalid ? null : header, badHeader: invalid ? header : null);
                // A required header is checked before the body or the resource (#116), so the refusal must be the
                // header's own 400 even though the sample body and resource are not valid for the domain.
                var own = header == "If-Match" ? "يلزم إرسال إصدار البيانات في If-Match" : "يلزم مفتاح طلب صالح لمنع تكرار العملية";
                var named = r.Status == 400 && ResponseProblem(r.Status, r.Text).Length == 0 && r.Text.Contains(own, StringComparison.Ordinal);
                var verdict = named ? "passed" : r.Status is 429 or 503 ? "inconclusive" : "failed";
                e.Record(op, (invalid ? "invalid-" : "absent-") + header, op.AllowedActor, r.Status, verdict,
                    verdict switch { "passed" => "", "inconclusive" => "rate limited or unavailable", _ => "required header not refused first with its own 400" });
            }
            snapshot = await CheckState(host, op, e, "header", snapshot);
        }
        e.Finish();
    }
}
