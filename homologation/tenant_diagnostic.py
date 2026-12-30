"""Add observation-only, allowlisted logging to the disposable homologation build."""
from pathlib import Path


def replace_once(path: Path, old: str, new: str):
    source = path.read_text(encoding="utf-8-sig")
    if source.count(old) != 1:
        raise RuntimeError("Unexpected pinned frontend diagnostic source")
    path.write_text(source.replace(old, new), encoding="utf-8")


def instrument(root: Path):
    granular = root / "Security/Tenancy/GranularAuthorization.cs"
    replace_once(granular, "using System.Net;", "using Microsoft.Extensions.Logging;\nusing System.Net;")
    replace_once(granular, "public sealed class GranularAuthorizationClient(HttpClient http)",
                 "public sealed class GranularAuthorizationClient(HttpClient http, ILogger<GranularAuthorizationClient> log)")
    replace_once(granular, "            var scopes = response.IsSuccessStatusCode",
                 """            log.LogInformation("JUNINA_GRANULAR_DIAG scopes=http-{Status}", (int)response.StatusCode);
            var scopes = response.IsSuccessStatusCode""")
    replace_once(granular, "            return new(response.StatusCode, scopes ?? []);",
                 """            log.LogInformation("JUNINA_GRANULAR_DIAG scopes=count-{Count}", scopes?.Length ?? 0);
            return new(response.StatusCode, scopes ?? []);""")
    replace_once(granular, "catch (System.Text.Json.JsonException) { return new(HttpStatusCode.ServiceUnavailable, []); }",
                 """catch (System.Text.Json.JsonException) {
            log.LogInformation("JUNINA_GRANULAR_DIAG scopes=json");
            return new(HttpStatusCode.ServiceUnavailable, []);
        }""")
    client = root / "Security/Tenancy/TenantClient.cs"
    replace_once(client, "using System.Net;", "using Microsoft.Extensions.Logging;\nusing System.Net;")
    replace_once(client, "public sealed class TenantClient(HttpClient http) : ITenantClient",
                 "public sealed class TenantClient(HttpClient http, ILogger<TenantClient> log) : ITenantClient")
    replace_once(client, "    {\n        try\n        {\n            using var request",
                 """    {
        log.LogInformation("JUNINA_TENANT_DIAG {Route}=start", tenant is null ? "list" : "resolve");
        try
        {
            using var request""")
    replace_once(client, "using var response = await http.SendAsync(request, ct);",
                 """using var response = await http.SendAsync(request, ct);
            log.LogInformation("JUNINA_TENANT_DIAG {Route}=http-{Status}",
                tenant is null ? "list" : "resolve", (int)response.StatusCode);""")
    replace_once(client, "catch (HttpRequestException) { return new(TenantClientStatus.Unavailable, null); }",
                 """catch (HttpRequestException e) {
            log.LogInformation("JUNINA_TENANT_DIAG {Route}={Outcome}", tenant is null ? "list" : "resolve",
                e is curitibano.blazor.junino.Security.SessionExpiredException ? "session-expired" : "transport");
            return new(TenantClientStatus.Unavailable, null);
        }""")
    replace_once(client, "catch (JsonException) { return new(TenantClientStatus.Unavailable, null); }",
                 """catch (JsonException) {
            log.LogInformation("JUNINA_TENANT_DIAG {Route}=json", tenant is null ? "list" : "resolve");
            return new(TenantClientStatus.Unavailable, null);
        }""")
    state = root / "Security/Tenancy/TenantSelectionState.cs"
    replace_once(state, "namespace curitibano.blazor.junino.Security.Tenancy;",
                 "using Microsoft.Extensions.Logging;\n\nnamespace curitibano.blazor.junino.Security.Tenancy;")
    replace_once(state, "public sealed class TenantSelectionState(ITenantClient client) : IDisposable",
                 "public sealed class TenantSelectionState(ITenantClient client, ILogger<TenantSelectionState> log) : IDisposable")
    replace_once(state, "    public async Task SetIdentityAsync(string? identity)\n    {",
                 """    public async Task SetIdentityAsync(string? identity)
    {
        log.LogInformation("JUNINA_TENANT_DIAG identity={Presence}",
            string.IsNullOrWhiteSpace(identity) ? "missing" : "present");""")
    replace_once(state, "            if (disposed) return;\n            if (owner == identity && owner is not null && (refreshing || choices.Length > 0 || status != TenantClientStatus.Unavailable)) return;",
                 """            if (disposed) {
                log.LogInformation("JUNINA_TENANT_DIAG identity=disposed");
                return;
            }
            if (owner == identity && owner is not null && (refreshing || choices.Length > 0 || status != TenantClientStatus.Unavailable)) {
                log.LogInformation("JUNINA_TENANT_DIAG identity=unchanged status={Status} choices={Count}",
                    status, choices.Length);
                return;
            }""")
    replace_once(state, "            if (disposed || owner is null || refreshing) return;\n            refreshing = true;\n            previous = current?.TenantId;",
                 """            if (disposed || owner is null || refreshing) {
                log.LogInformation("JUNINA_TENANT_DIAG refresh=skipped");
                return;
            }
            refreshing = true;
            previous = current?.TenantId;""")
    replace_once(state, "        var reply = await client.ListAsync(ct);",
                 """        log.LogInformation("JUNINA_TENANT_DIAG refresh=start");
            var reply = await client.ListAsync(ct);
            log.LogInformation("JUNINA_TENANT_DIAG refresh={Status}", reply.Status);""")
    replace_once(state, "                if (!IsCurrent(version)) return;\n                refreshing = false;",
                 """                if (!IsCurrent(version)) {
                    log.LogInformation("JUNINA_TENANT_DIAG refresh=stale");
                    return;
                }
                log.LogInformation("JUNINA_TENANT_DIAG refresh=apply count={Count}", reply.Value?.Length ?? 0);
                refreshing = false;""")
    replace_once(state, "            if (selected is { } id) await SelectAsync(id, version);\n        }\n"
                 "        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }",
                 """            if (selected is { } id) await SelectAsync(id, version);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) {
            log.LogInformation("JUNINA_TENANT_DIAG refresh=cancelled");
        }""")
