using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using Vairas.ChatBackend.Business;
using Vairas.ChatBackend.Persistence;
using Xunit;

namespace Vairas.ChatBackend.Tests;

[Trait("Category", "Postgres")]
public sealed class PostgresTests(ChatPostgres pg) : IClassFixture<ChatPostgres>
{
    [Fact]
    public async Task Native_cursor_and_archive_retry_preserve_exact_results()
    {
        var w = new TestWorld();
        var service = pg.Service(w);
        var created = new List<SessionResponse>();
        for (var i = 0; i < 3; i++)
        {
            created.Add(await service.Conversations.CreateAsync(new(w.School), Guid.NewGuid(), w.Actor, default));
        }

        var page = await service.Conversations.ListAsync(w.School, null, 2, w.Actor, default);
        var rest = await service.Conversations.ListAsync(
            w.School,
            page[^1].CreatedAt,
            2,
            w.Actor,
            default,
            page[^1].SessionId
        );
        Assert.Equal(created.Select(s => s.SessionId).Order(), page.Concat(rest).Select(s => s.SessionId).Order());
        var key = Guid.NewGuid();
        var session = created[0];
        var archived = await service.Conversations.ArchiveAsync(
            w.School,
            session.SessionId,
            new(session.Revision),
            key,
            w.Actor,
            default
        );
        Assert.Equal(
            archived,
            await service.Conversations.ArchiveAsync(
                w.School,
                session.SessionId,
                new(session.Revision),
                key,
                w.Actor,
                default
            )
        );
        await Business.ThrowsBusinessAsync(() =>
            service.Conversations.ArchiveAsync(
                w.School,
                session.SessionId,
                new(session.Revision),
                Guid.NewGuid(),
                w.Actor,
                default
            )
        );
    }

    private async Task<(TestWorld W, ChatServices Service, SessionResponse Session)> Start()
    {
        var w = new TestWorld();
        var service = pg.Service(w);
        var session = await service.Conversations.CreateAsync(new(w.School), Guid.NewGuid(), w.Actor, default);
        return (w, service, session);
    }

    private async Task<(TestWorld W, ChatServices Service, SessionResponse Session, PreviewResponse Preview)> Preview()
    {
        var (w, service, session) = await Start();
        w.Model.Turns.Enqueue(new(null, [new("preview", "preview_lesson_booking", w.Booking())]));
        var reply = await service.Messages.SendAsync(
            w.School,
            session.SessionId,
            new("Prepare"),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        return (
            w,
            service,
            session,
            await service.Previews.GetAsync(w.School, reply.PreviewId!.Value, w.Actor, default)
        );
    }

    [Fact]
    public async Task Native_guard_keeps_a_refused_preview_and_allows_the_next_one_in_the_same_run()
    {
        // R.16 / AC-051: the database triggers accept a refused write attempt stored once as Rejected, do not count it
        // against the one confirmable preview of a run, and end a preview refused at approval as Rejected.
        var (w, service, session) = await Start();
        var calls = 0;
        w.Owners.PreviewHook = () =>
        {
            if (calls++ == 0)
            {
                throw new ConflictException(FailureReasons.OfOwner("RESOURCE_UNAVAILABLE"));
            }
        };
        w.Model.Turns.Enqueue(new(null, [new("first", "preview_lesson_booking", w.Booking())]));
        w.Model.Turns.Enqueue(new(null, [new("second", "preview_lesson_booking", w.Booking())]));
        w.Model.Turns.Enqueue(new("The first time was taken; I prepared the next free one.", []));
        var reply = await service.Messages.SendAsync(
            w.School,
            session.SessionId,
            new("Book a lesson"),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        Assert.NotNull(reply.PreviewId);
        string Rows(string where) =>
            $"SELECT count(*) FROM tool_invocation WHERE school_id='{w.School}' AND conversation_id='{session.SessionId}' AND {where}";
        Assert.Equal(
            1L,
            await ChatPostgres.Scalar<long>(
                pg.Owner,
                Rows("status='Rejected' AND error_code='RESOURCE_UNAVAILABLE' AND finished_at IS NOT NULL")
            )
        );
        Assert.Equal(1L, await ChatPostgres.Scalar<long>(pg.Owner, Rows("status='AwaitingConfirmation'")));
        // The refusal at approval ends the stored attempt with the reason; it is in the school audit.
        var preview = await service.Previews.GetAsync(w.School, reply.PreviewId!.Value, w.Actor, default);
        w.Owners.PreviewHook = () => throw new ConflictException(FailureReasons.OfOwner("RESOURCE_UNAVAILABLE"));
        var error = await Business.ThrowsBusinessAsync(() =>
            service.Previews.ApproveAsync(
                w.School,
                preview.PreviewId,
                new(preview.OperationId, preview.ArgumentsFingerprint, true),
                preview.OperationId,
                w.Actor,
                default
            )
        );
        Assert.Equal("RESOURCE_UNAVAILABLE", error.Reason.Code);
        Assert.Equal(
            2L,
            await ChatPostgres.Scalar<long>(pg.Owner, Rows("status='Rejected' AND error_code='RESOURCE_UNAVAILABLE'"))
        );
        Assert.Equal(0L, await ChatPostgres.Scalar<long>(pg.Owner, Rows("status='AwaitingConfirmation'")));
        Assert.Equal(
            2,
            (await service.Audit.ListAsync(w.School, 50, w.Actor, default)).Count(x => x.Outcome == "Rejected")
        );
        // The guard itself refuses a second confirmable preview in one run, whatever the application does.
        await using var c = new NpgsqlConnection(pg.Owner);
        await c.OpenAsync();
        await using var copy = new NpgsqlCommand(
            $"""
            INSERT INTO tool_invocation SELECT (jsonb_populate_record(i, jsonb_build_object('id', gen_random_uuid(), 'status', 'AwaitingConfirmation',
                'error_code', null, 'finished_at', null))).* FROM tool_invocation i WHERE i.school_id='{w.School}' AND i.conversation_id='{session.SessionId}' AND i.status='Rejected' LIMIT 1
            """,
            c
        );
        await Assert.ThrowsAsync<PostgresException>(() => copy.ExecuteNonQueryAsync());
    }

    [Fact]
    public async Task Actual_migrations_grants_six_tables_and_restricted_runtime_are_installed()
    {
        Assert.Equal(
            6L,
            await ChatPostgres.Scalar<long>(
                pg.Owner,
                "SELECT count(*) FROM information_schema.tables WHERE table_schema='public' AND table_name<>'__EFMigrationsHistory'"
            )
        );
        Assert.False(
            await ChatPostgres.Scalar<bool>(pg.Runtime, "SELECT has_schema_privilege(current_user,'public','CREATE')")
        );
        Assert.False(
            await ChatPostgres.Scalar<bool>(
                pg.Runtime,
                "SELECT has_table_privilege(current_user,'ai_model_deployment','UPDATE')"
            )
        );
        Assert.False(
            await ChatPostgres.Scalar<bool>(
                pg.Operator,
                "SELECT has_table_privilege(current_user,'chat_message','SELECT')"
            )
        );
    }

    [Fact]
    public async Task Native_completed_run_accepts_one_confirmation_and_returns_its_original_server_time()
    {
        var (w, service, session, preview) = await Preview();
        var approval = await service.Previews.ApproveAsync(
            w.School,
            preview.PreviewId,
            new(preview.OperationId, preview.ArgumentsFingerprint, true),
            preview.OperationId,
            w.Actor,
            default
        );
        var replay = await service.Previews.ApproveAsync(
            w.School,
            preview.PreviewId,
            new(preview.OperationId, preview.ArgumentsFingerprint, true),
            preview.OperationId,
            w.Actor,
            default
        );
        Assert.Equal(approval, replay);
        Assert.False(approval.ExecutionAllowed);
        var evidence = await service.Audit.FindConfirmationAsync(
            new(
                w.School,
                session.SessionId,
                preview.PreviewId,
                w.Actor.IdentityId,
                preview.OperationId,
                preview.ArgumentsFingerprint
            ),
            default
        );
        Assert.True(evidence.Confirmed);
        Assert.False(evidence.ExecutionAllowed);
        Assert.False(
            (
                await service.Audit.FindConfirmationAsync(
                    new(
                        w.School,
                        session.SessionId,
                        preview.PreviewId,
                        Guid.NewGuid(),
                        preview.OperationId,
                        preview.ArgumentsFingerprint
                    ),
                    default
                )
            ).Confirmed
        );
        var audited = Assert.Single(await service.Audit.ListAsync(w.School, 50, w.Actor, default));
        Assert.Single(
            await service.Audit.ListAsync(
                w.School,
                50,
                w.Actor,
                default,
                new(Outcome: audited.Outcome, Tool: audited.Tool, OperationId: audited.OperationId)
            )
        );
        Assert.Empty(await service.Audit.ListAsync(w.School, 50, w.Actor, default, new(Before: audited.RequestedAt)));
        // An entry requested at the very instant of the page boundary is on the next page when the boundary names a later operation.
        Assert.Single(
            await service.Audit.ListAsync(
                w.School,
                50,
                w.Actor,
                default,
                new(Before: audited.RequestedAt, BeforeOperationId: Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff"))
            )
        );
        Assert.Empty(
            await service.Audit.ListAsync(
                w.School,
                50,
                w.Actor,
                default,
                new(Before: audited.RequestedAt, BeforeOperationId: audited.OperationId)
            )
        );
        Assert.Equal(w.Actor.UserId, audited.ActorUserId);
        Assert.Equal("MCP", audited.Channel);
        Assert.Equal(preview.ArgumentsFingerprint, audited.RequestDigest);
        Assert.Equal(w.Actor.UserId, audited.ConfirmedByUserId);
        Assert.NotNull(audited.ConfirmedAt);
        await service.Messages.SendAsync(
            w.School,
            session.SessionId,
            new("More text"),
            Guid.NewGuid(),
            w.Actor,
            default
        );
    }

    [Fact]
    public async Task RLS_blocks_unscoped_foreign_tenant_and_foreign_owner_queries()
    {
        var (w, _, session) = await Start();
        Assert.Equal(0L, await ChatPostgres.Scalar<long>(pg.Runtime, "SELECT count(*) FROM conversation"));
        await using var persistence = pg.Persistence();
        await using var scope = persistence.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var conversations = scope.ServiceProvider.GetRequiredService<IConversationRepository>();
        await using (await unitOfWork.BeginTransactionAsync(w.School, w.Actor.UserId, false, default))
        {
            Assert.NotNull(await conversations.FindAsync(w.School, session.SessionId, default));
        }

        await using (await unitOfWork.BeginTransactionAsync(w.School, Guid.NewGuid(), false, default))
        {
            Assert.Null(await conversations.FindAsync(w.School, session.SessionId, default));
        }

        var otherSchool = Guid.NewGuid();
        await using (await unitOfWork.BeginTransactionAsync(otherSchool, w.Actor.UserId, false, default))
        {
            Assert.Null(await conversations.FindAsync(otherSchool, session.SessionId, default));
        }
    }

    [Fact]
    public async Task Native_concurrent_creation_and_message_retries_do_not_duplicate_rows()
    {
        var w = new TestWorld();
        var service = pg.Service(w);
        var key = Guid.NewGuid();
        var sessions = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => service.Conversations.CreateAsync(new(w.School), key, w.Actor, default))
        );
        Assert.All(sessions, s => Assert.Equal(sessions[0], s));
        var messageKey = Guid.NewGuid();
        var reply = await service.Messages.SendAsync(
            w.School,
            sessions[0].SessionId,
            new("One"),
            messageKey,
            w.Actor,
            default
        );
        Assert.Equal(
            reply,
            await service.Messages.SendAsync(w.School, sessions[0].SessionId, new("One"), messageKey, w.Actor, default)
        );
        Assert.Equal(1, w.Model.Calls);
        Assert.Equal(
            2,
            (await service.Conversations.HistoryAsync(w.School, sessions[0].SessionId, 0, 50, w.Actor, default)).Count
        );
    }

    [Fact]
    public async Task Native_confirmation_race_has_one_winner_and_DB_forbids_business_dispatch()
    {
        var (w, service, session, preview) = await Preview();
        var request = new ApprovalRequest(preview.OperationId, preview.ArgumentsFingerprint, true);
        var replies = await Task.WhenAll(
            Enumerable
                .Range(0, 4)
                .Select(_ =>
                    service.Previews.ApproveAsync(
                        w.School,
                        preview.PreviewId,
                        request,
                        preview.OperationId,
                        w.Actor,
                        default
                    )
                )
        );
        Assert.All(replies, r => Assert.Equal(replies[0], r));
        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            ChatPostgres.Sql(
                pg.Runtime,
                $"BEGIN; SELECT set_config('vairas.school_id','{w.School}',true),set_config('vairas.user_id','{w.Actor.UserId}',true); UPDATE tool_invocation SET status='Executing',revision=revision+1,started_at=clock_timestamp() WHERE id='{preview.PreviewId}'; COMMIT;"
            )
        );
        Assert.Contains("business dispatch disabled", error.MessageText);
        Assert.Equal(
            "Confirmed",
            (await service.Previews.GetAsync(w.School, preview.PreviewId, w.Actor, default)).Status
        );
    }

    [Fact]
    public async Task Native_message_and_confirmation_mutation_is_denied_and_membership_change_archives()
    {
        var (w, service, session, preview) = await Preview();
        var error = await Assert.ThrowsAsync<PostgresException>(() =>
            ChatPostgres.Sql(pg.Runtime, "UPDATE chat_message SET content='changed'")
        );
        Assert.Equal("42501", error.SqlState);
        w.Owners.Stamp = new string('b', 64);
        await Business.ThrowsBusinessAsync(() =>
            service.Conversations.GetAsync(w.School, session.SessionId, w.Actor, default)
        );
        Assert.Equal(
            "Archived",
            await ChatPostgres.Scalar<string>(
                pg.Owner,
                $"SELECT status::text FROM conversation WHERE id='{session.SessionId}'"
            )
        );
        Assert.Equal(
            "Cancelled",
            await ChatPostgres.Scalar<string>(
                pg.Owner,
                $"SELECT status::text FROM tool_invocation WHERE id='{preview.PreviewId}'"
            )
        );
    }

    [Fact]
    public async Task Native_timeout_recovery_does_not_accept_a_late_model_completion()
    {
        var (w, service, session) = await Start();
        var entered = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        w.Model.BeforeResponse = async _ =>
        {
            entered.TrySetResult();
            await release.Task;
        };
        var first = service.Messages.SendAsync(
            w.School,
            session.SessionId,
            new("Wait"),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var run = await ChatPostgres.Scalar<Guid>(
            pg.Owner,
            $"SELECT id FROM assistant_run WHERE conversation_id='{session.SessionId}'"
        );
        w.Clock.Now = w.Clock.Now.AddSeconds(61);
        Assert.Equal(
            "Failed",
            (await service.Messages.GetRunAsync(w.School, session.SessionId, run, w.Actor, default)).Status
        );
        release.TrySetResult();
        await Business.ThrowsBusinessAsync(() => first);
        Assert.Single(await service.Conversations.HistoryAsync(w.School, session.SessionId, 0, 50, w.Actor, default));
    }
}
