using System.Text.Json;

namespace Junina.SecurityAudit;

public static class SecurityAuditStores
{
    public static ISecurityAuditStore Create(AuditLimits limits, bool labExport)
    {
        if (!labExport) return new MemorySecurityAuditStore(limits);
        string path = Path.Combine(Path.GetTempPath(), "junina-security-audit.ndjson");
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        // Lab only. Preserve prior process evidence when the volatile stream restarts.
        return new MemorySecurityAuditStore(limits, e =>
        {
            using var file = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(e, options);
            file.Write(bytes);
            file.WriteByte((byte)'\n');
            file.Flush();
        });
    }
}
