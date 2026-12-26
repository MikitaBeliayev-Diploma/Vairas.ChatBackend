namespace Vairas.ChatBackend.Persistence.Repositories;

/// <summary>
/// Each read is a database function, because it crosses the rows row-level security shows to one person. A function
/// has no equivalent in EF Core, so the three statements are raw SQL; every value is passed as a parameter.
/// </summary>
public sealed class AuditRepository(ChatDbContext db) : IAuditRepository
{
    private const string AuditPage = """
        SELECT operation_id AS "OperationId", tool AS "Tool", outcome AS "Outcome", recorded_at AS "RecordedAt",
               actor_user_id AS "ActorUserId", channel AS "Channel", request_digest AS "RequestDigest",
               requested_at AS "RequestedAt", confirmed_by_user_id AS "ConfirmedByUserId",
               confirmed_at AS "ConfirmedAt", error_code AS "ErrorCode"
        FROM chat_audit_page(@school, @limit, @before, @beforeOperation, @outcome, @tool, @operation)
        """;

    private const string Confirmation = """
        SELECT confirmed_at AS "ConfirmedAt", expires_at AS "ExpiresAt"
        FROM chat_confirmation(@school, @conversation, @invocation, @identity, @operation, @digest)
        """;

    private const string PendingExecutions = """
        SELECT school_id AS "SchoolId", user_id AS "UserId", preview_id AS "PreviewId"
        FROM chat_pending_executions(@before, @limit)
        """;

    public async Task<IReadOnlyList<AuditEntryDto>> ListAsync(
        Guid schoolId,
        int limit,
        AuditFilter? filter,
        CancellationToken ct
    )
    {
        // A filter that is not set is sent as a typed NULL: the function tells its parameters apart by type.
        var rows = await db
            .Database.SqlQueryRaw<AuditEntryRow>(
                AuditPage,
                new NpgsqlParameter("school", schoolId),
                new NpgsqlParameter("limit", limit),
                Nullable("before", NpgsqlDbType.TimestampTz, filter?.Before?.ToUniversalTime()),
                Nullable("beforeOperation", NpgsqlDbType.Uuid, filter?.BeforeOperationId),
                Nullable("outcome", NpgsqlDbType.Text, filter?.Outcome),
                Nullable("tool", NpgsqlDbType.Text, filter?.Tool),
                Nullable("operation", NpgsqlDbType.Uuid, filter?.OperationId)
            )
            .ToListAsync(ct);
        return rows.Select(row => new AuditEntryDto(
                row.OperationId,
                row.Tool,
                row.Outcome,
                row.RecordedAt,
                row.ActorUserId,
                row.Channel,
                row.RequestDigest,
                row.RequestedAt,
                row.ConfirmedByUserId,
                row.ConfirmedAt,
                row.ErrorCode
            ))
            .ToArray();
    }

    public async Task<ConfirmationEvidenceDto> FindConfirmationAsync(ConfirmationClaim query, CancellationToken ct)
    {
        var rows = await db
            .Database.SqlQueryRaw<ConfirmationRow>(
                Confirmation,
                new NpgsqlParameter("school", query.SchoolId),
                new NpgsqlParameter("conversation", query.SessionId),
                new NpgsqlParameter("invocation", query.PreviewId),
                new NpgsqlParameter("identity", query.IdentityId),
                new NpgsqlParameter("operation", query.OperationId),
                new NpgsqlParameter("digest", query.ArgumentsFingerprint)
            )
            .ToListAsync(ct);
        // The evidence says that a person agreed; it never says that anything may be carried out.
        return rows.FirstOrDefault() is { } row ? new(true, false, row.ConfirmedAt, row.ExpiresAt) : new(false);
    }

    public async Task<IReadOnlyList<ExecutionLocation>> ListPendingExecutionsAsync(
        DateTimeOffset startedBefore,
        int limit,
        CancellationToken ct
    )
    {
        var rows = await db
            .Database.SqlQueryRaw<PendingExecutionRow>(
                PendingExecutions,
                new NpgsqlParameter("before", startedBefore),
                new NpgsqlParameter("limit", limit)
            )
            .ToListAsync(ct);
        return rows.Select(row => new ExecutionLocation(row.SchoolId, row.UserId, row.PreviewId)).ToArray();
    }

    private static NpgsqlParameter Nullable(string name, NpgsqlDbType type, object? value)
    {
        return new(name, type) { Value = value ?? DBNull.Value };
    }
}
