namespace Vairas.ChatBackend.Tests.Database;

[Category("Integration")]
public sealed class PostgresTests : IntegrationTestBase
{
    [Test]
    public async Task Native_cursor_and_archive_retry_preserve_exact_results()
    {
        var w = new TestWorld();
        var service = Database.Service(w);
        var created = new List<SessionDto>();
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
        Assert.That(
            page.Concat(rest).Select(s => s.SessionId).Order(),
            Is.EqualTo(created.Select(s => s.SessionId).Order())
        );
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
        Assert.That(
            await service.Conversations.ArchiveAsync(
                w.School,
                session.SessionId,
                new(session.Revision),
                key,
                w.Actor,
                default
            ),
            Is.EqualTo(archived)
        );
        await Expect.ThrowsBusinessAsync(() =>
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

    [Test]
    public async Task A_key_that_opened_a_conversation_in_one_school_is_refused_in_another()
    {
        var w = new TestWorld();
        var service = Database.Service(w);
        var key = Guid.NewGuid();
        var opened = await service.Conversations.CreateAsync(new(w.School), key, w.Actor, default);
        var error = await Expect.ThrowsBusinessAsync(() =>
            service.Conversations.CreateAsync(new(Guid.NewGuid()), key, w.Actor, default)
        );
        Assert.That(error.Reason.Code, Is.EqualTo("IDEMPOTENCY_KEY_REUSED"));
        Assert.That(error.HttpStatus(), Is.EqualTo(409));
        Assert.That(
            await ChatPostgres.Scalar<long>(Database.Owner, "SELECT count(*) FROM conversation"),
            Is.EqualTo(1)
        );
        Assert.That(await service.Conversations.CreateAsync(new(w.School), key, w.Actor, default), Is.EqualTo(opened));
    }

    [Test]
    public async Task A_key_that_archived_a_conversation_in_one_school_is_refused_in_another()
    {
        var w = new TestWorld();
        var service = Database.Service(w);
        var otherSchool = Guid.NewGuid();
        var first = await service.Conversations.CreateAsync(new(w.School), Guid.NewGuid(), w.Actor, default);
        var second = await service.Conversations.CreateAsync(new(otherSchool), Guid.NewGuid(), w.Actor, default);
        var key = Guid.NewGuid();
        await service.Conversations.ArchiveAsync(w.School, first.SessionId, new(first.Revision), key, w.Actor, default);
        var error = await Expect.ThrowsBusinessAsync(() =>
            service.Conversations.ArchiveAsync(
                otherSchool,
                second.SessionId,
                new(second.Revision),
                key,
                w.Actor,
                default
            )
        );
        Assert.That(error.Reason.Code, Is.EqualTo("IDEMPOTENCY_KEY_REUSED"));
        Assert.That(error.HttpStatus(), Is.EqualTo(409));
        Assert.That(
            await ChatPostgres.Scalar<long>(
                Database.Owner,
                "SELECT count(*) FROM conversation WHERE status='Archived'"
            ),
            Is.EqualTo(1)
        );
    }

    [Test]
    public async Task The_same_key_sent_to_two_schools_at_once_opens_one_conversation()
    {
        var w = new TestWorld();
        var service = Database.Service(w);
        var key = Guid.NewGuid();
        var schools = new[] { w.School, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        var outcomes = await Task.WhenAll(
            schools.Select(async school =>
            {
                try
                {
                    await service.Conversations.CreateAsync(new(school), key, w.Actor, default);
                    return "opened";
                }
                catch (VairasBaseException refusal)
                {
                    return refusal.Reason.Code;
                }
            })
        );
        Assert.That(outcomes.Count(outcome => outcome == "opened"), Is.EqualTo(1));
        Assert.That(outcomes.Count(outcome => outcome == "IDEMPOTENCY_KEY_REUSED"), Is.EqualTo(3));
        Assert.That(
            await ChatPostgres.Scalar<long>(Database.Owner, "SELECT count(*) FROM conversation"),
            Is.EqualTo(1)
        );
    }

    [TestCase("System")]
    [TestCase("assistant")]
    public async Task The_database_refuses_a_message_role_outside_the_vocabulary(string role)
    {
        var (w, _, session) = await Start();
        var error = await Expect.ThrowsAsync<PostgresException>(() =>
            ChatPostgres.Sql(
                Database.Owner,
                $"INSERT INTO chat_message(school_id,conversation_id,id,sequence_no,role,content,created_at) "
                    + $"VALUES('{w.School}','{session.SessionId}',gen_random_uuid(),1,'{role}','Synthetic',now())"
            )
        );
        Assert.That(error.SqlState, Is.EqualTo("23514"));
        Assert.That(error.ConstraintName, Is.EqualTo("message_role_known"));
    }

    private async Task<(TestWorld W, ChatServices Service, SessionDto Session)> Start()
    {
        var w = new TestWorld();
        var service = Database.Service(w);
        var session = await service.Conversations.CreateAsync(new(w.School), Guid.NewGuid(), w.Actor, default);
        return (w, service, session);
    }

    private async Task<(TestWorld W, ChatServices Service, SessionDto Session, PreviewDto Preview)> Preview()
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

    [Test]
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
        Assert.That(reply.PreviewId, Is.Not.Null);
        string Rows(string where) =>
            $"SELECT count(*) FROM tool_invocation WHERE school_id='{w.School}' AND conversation_id='{session.SessionId}' AND {where}";
        Assert.That(
            await ChatPostgres.Scalar<long>(
                Database.Owner,
                Rows("status='Rejected' AND error_code='RESOURCE_UNAVAILABLE' AND finished_at IS NOT NULL")
            ),
            Is.EqualTo(1L)
        );
        Assert.That(
            await ChatPostgres.Scalar<long>(Database.Owner, Rows("status='AwaitingConfirmation'")),
            Is.EqualTo(1L)
        );
        // The refusal at approval ends the stored attempt with the reason; it is in the school audit.
        var preview = await service.Previews.GetAsync(w.School, reply.PreviewId!.Value, w.Actor, default);
        w.Owners.PreviewHook = () => throw new ConflictException(FailureReasons.OfOwner("RESOURCE_UNAVAILABLE"));
        var error = await Expect.ThrowsBusinessAsync(() =>
            service.Previews.ApproveAsync(
                w.School,
                preview.PreviewId,
                new(preview.OperationId, preview.ArgumentsFingerprint, true),
                preview.OperationId,
                w.Actor,
                default
            )
        );
        Assert.That(error.Reason.Code, Is.EqualTo("RESOURCE_UNAVAILABLE"));
        Assert.That(
            await ChatPostgres.Scalar<long>(
                Database.Owner,
                Rows("status='Rejected' AND error_code='RESOURCE_UNAVAILABLE'")
            ),
            Is.EqualTo(2L)
        );
        Assert.That(
            await ChatPostgres.Scalar<long>(Database.Owner, Rows("status='AwaitingConfirmation'")),
            Is.EqualTo(0L)
        );
        Assert.That(
            (await service.Audit.ListAsync(w.School, 50, w.Actor, default)).Count(x => x.Outcome == "Rejected"),
            Is.EqualTo(2)
        );
        // The guard itself refuses a second confirmable preview in one run, whatever the application does.
        await using var c = new NpgsqlConnection(Database.Owner);
        await c.OpenAsync();
        await using var copy = new NpgsqlCommand(
            $"""
            INSERT INTO tool_invocation SELECT (jsonb_populate_record(i, jsonb_build_object('id', gen_random_uuid(), 'status', 'AwaitingConfirmation',
                'error_code', null, 'finished_at', null))).* FROM tool_invocation i WHERE i.school_id='{w.School}' AND i.conversation_id='{session.SessionId}' AND i.status='Rejected' LIMIT 1
            """,
            c
        );
        await Expect.ThrowsAsync<PostgresException>(() => copy.ExecuteNonQueryAsync());
    }

    [Test]
    public async Task Actual_migrations_grants_six_tables_and_restricted_runtime_are_installed()
    {
        Assert.That(
            await ChatPostgres.Scalar<long>(
                Database.Owner,
                "SELECT count(*) FROM information_schema.tables WHERE table_schema='public' AND table_name<>'__EFMigrationsHistory'"
            ),
            Is.EqualTo(6L)
        );
        Assert.That(
            await ChatPostgres.Scalar<bool>(
                Database.Runtime,
                "SELECT has_schema_privilege(current_user,'public','CREATE')"
            ),
            Is.False
        );
        Assert.That(
            await ChatPostgres.Scalar<bool>(
                Database.Runtime,
                "SELECT has_table_privilege(current_user,'ai_model_deployment','UPDATE')"
            ),
            Is.False
        );
        Assert.That(
            await ChatPostgres.Scalar<bool>(
                Database.Operator,
                "SELECT has_table_privilege(current_user,'chat_message','SELECT')"
            ),
            Is.False
        );
    }

    [Test]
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
        Assert.That(replay, Is.EqualTo(approval));
        Assert.That(approval.ExecutionAllowed, Is.False);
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
        Assert.That(evidence.Confirmed, Is.True);
        Assert.That(evidence.ExecutionAllowed, Is.False);
        Assert.That(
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
            ).Confirmed,
            Is.False
        );
        var audited = Expect.Single(await service.Audit.ListAsync(w.School, 50, w.Actor, default));
        Expect.Single(
            await service.Audit.ListAsync(
                w.School,
                50,
                w.Actor,
                default,
                new(Outcome: audited.Outcome, Tool: audited.Tool, OperationId: audited.OperationId)
            )
        );
        Assert.That(
            await service.Audit.ListAsync(w.School, 50, w.Actor, default, new(Before: audited.RequestedAt)),
            Is.Empty
        );
        // An entry requested at the very instant of the page boundary is on the next page when the boundary names a later operation.
        Expect.Single(
            await service.Audit.ListAsync(
                w.School,
                50,
                w.Actor,
                default,
                new(Before: audited.RequestedAt, BeforeOperationId: Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff"))
            )
        );
        Assert.That(
            await service.Audit.ListAsync(
                w.School,
                50,
                w.Actor,
                default,
                new(Before: audited.RequestedAt, BeforeOperationId: audited.OperationId)
            ),
            Is.Empty
        );
        Assert.That(audited.ActorUserId, Is.EqualTo(w.Actor.UserId));
        Assert.That(audited.Channel, Is.EqualTo("MCP"));
        Assert.That(audited.RequestDigest, Is.EqualTo(preview.ArgumentsFingerprint));
        Assert.That(audited.ConfirmedByUserId, Is.EqualTo(w.Actor.UserId));
        Assert.That(audited.ConfirmedAt, Is.Not.Null);
        await service.Messages.SendAsync(
            w.School,
            session.SessionId,
            new("More text"),
            Guid.NewGuid(),
            w.Actor,
            default
        );
    }

    [Test]
    public async Task RLS_blocks_unscoped_foreign_tenant_and_foreign_owner_queries()
    {
        var (w, _, session) = await Start();
        Assert.That(
            await ChatPostgres.Scalar<long>(Database.Runtime, "SELECT count(*) FROM conversation"),
            Is.EqualTo(0L)
        );
        await using var persistence = Database.Persistence();
        await using var scope = persistence.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var conversations = scope.ServiceProvider.GetRequiredService<IConversationRepository>();
        await using (await unitOfWork.BeginTransactionAsync(w.School, w.Actor.UserId, false, default))
        {
            Assert.That(await conversations.FindAsync(w.School, session.SessionId, default), Is.Not.Null);
        }

        await using (await unitOfWork.BeginTransactionAsync(w.School, Guid.NewGuid(), false, default))
        {
            Assert.That(await conversations.FindAsync(w.School, session.SessionId, default), Is.Null);
        }

        var otherSchool = Guid.NewGuid();
        await using (await unitOfWork.BeginTransactionAsync(otherSchool, w.Actor.UserId, false, default))
        {
            Assert.That(await conversations.FindAsync(otherSchool, session.SessionId, default), Is.Null);
        }
    }

    [Test]
    public async Task Native_concurrent_creation_and_message_retries_do_not_duplicate_rows()
    {
        var w = new TestWorld();
        var service = Database.Service(w);
        var key = Guid.NewGuid();
        var sessions = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => service.Conversations.CreateAsync(new(w.School), key, w.Actor, default))
        );
        Expect.All(sessions, s => Assert.That(s, Is.EqualTo(sessions[0])));
        var messageKey = Guid.NewGuid();
        var reply = await service.Messages.SendAsync(
            w.School,
            sessions[0].SessionId,
            new("One"),
            messageKey,
            w.Actor,
            default
        );
        Assert.That(
            await service.Messages.SendAsync(w.School, sessions[0].SessionId, new("One"), messageKey, w.Actor, default),
            Is.EqualTo(reply)
        );
        Assert.That(w.Model.Calls, Is.EqualTo(1));
        Assert.That(
            (await service.Conversations.HistoryAsync(w.School, sessions[0].SessionId, 0, 50, w.Actor, default)).Count,
            Is.EqualTo(2)
        );
    }

    [Test]
    public async Task Native_confirmation_race_has_one_winner_and_DB_forbids_business_dispatch()
    {
        var (w, service, session, preview) = await Preview();
        var request = new ApproveActionCommand(preview.OperationId, preview.ArgumentsFingerprint, true);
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
        Expect.All(replies, r => Assert.That(r, Is.EqualTo(replies[0])));
        var error = await Expect.ThrowsAsync<PostgresException>(() =>
            ChatPostgres.Sql(
                Database.Runtime,
                $"BEGIN; SELECT set_config('vairas.school_id','{w.School}',true),set_config('vairas.user_id','{w.Actor.UserId}',true); UPDATE tool_invocation SET status='Executing',revision=revision+1,started_at=clock_timestamp() WHERE id='{preview.PreviewId}'; COMMIT;"
            )
        );
        Assert.That(error.MessageText, Does.Contain("business dispatch disabled"));
        Assert.That(
            (await service.Previews.GetAsync(w.School, preview.PreviewId, w.Actor, default)).Status,
            Is.EqualTo("Confirmed")
        );
    }

    [Test]
    public async Task Native_message_and_confirmation_mutation_is_denied_and_membership_change_archives()
    {
        var (w, service, session, preview) = await Preview();
        var error = await Expect.ThrowsAsync<PostgresException>(() =>
            ChatPostgres.Sql(Database.Runtime, "UPDATE chat_message SET content='changed'")
        );
        Assert.That(error.SqlState, Is.EqualTo("42501"));
        w.Owners.Stamp = new string('b', 64);
        await Expect.ThrowsBusinessAsync(() =>
            service.Conversations.GetAsync(w.School, session.SessionId, w.Actor, default)
        );
        Assert.That(
            await ChatPostgres.Scalar<string>(
                Database.Owner,
                $"SELECT status::text FROM conversation WHERE id='{session.SessionId}'"
            ),
            Is.EqualTo("Archived")
        );
        Assert.That(
            await ChatPostgres.Scalar<string>(
                Database.Owner,
                $"SELECT status::text FROM tool_invocation WHERE id='{preview.PreviewId}'"
            ),
            Is.EqualTo("Cancelled")
        );
    }

    [Test]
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
            Database.Owner,
            $"SELECT id FROM assistant_run WHERE conversation_id='{session.SessionId}'"
        );
        w.Clock.AdjustTime(w.Clock.GetUtcNow().AddSeconds(61));
        Assert.That(
            (await service.Messages.GetRunAsync(w.School, session.SessionId, run, w.Actor, default)).Status,
            Is.EqualTo("Failed")
        );
        release.TrySetResult();
        await Expect.ThrowsBusinessAsync(() => first);
        Expect.Single(await service.Conversations.HistoryAsync(w.School, session.SessionId, 0, 50, w.Actor, default));
    }
}
