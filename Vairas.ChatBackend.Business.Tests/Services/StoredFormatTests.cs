namespace Vairas.ChatBackend.Business.Tests.Services;

/// <summary>
/// What the service writes into <c>tool_invocation</c> is read back later: the digest of a prepared action is the
/// fingerprint a person confirms, and rows written by an earlier version stay in the database. These tests fix the
/// exact text of every stored document.
/// </summary>
[Category("Unit")]
public sealed class StoredFormatTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);

    private static readonly Guid Branch = Guid.Parse("11111111-1111-4111-8111-111111111111");

    private static readonly Guid Enrollment = Guid.Parse("22222222-2222-4222-8222-222222222222");

    private static readonly Guid Student = Guid.Parse("33333333-3333-4333-8333-333333333333");

    private static readonly Guid Teacher = Guid.Parse("44444444-4444-4444-8444-444444444444");

    private static readonly Guid Vehicle = Guid.Parse("55555555-5555-4555-8555-555555555555");

    [Test]
    public async Task A_prepared_action_is_stored_as_the_exact_consent_document_and_its_digest()
    {
        var w = new TestWorld();
        w.Clock.AdjustTime(Now);
        var session = await w.Session();
        var row = await PrepareAsync(w, w.Service, session.SessionId);
        var expected =
            $"{{\"actorIdentityId\":\"{w.Actor.IdentityId:D}\",\"actorUserId\":\"{w.Actor.UserId:D}\","
            + $"\"arguments\":{Arguments(w)},\"conversationId\":\"{session.SessionId:D}\","
            + $"\"displayedPreview\":{{\"notice\":\"Synthetic owner preview\",\"schoolId\":\"{w.School:D}\"}},"
            + "\"expiresAt\":\"2026-12-28T09:05:00+00:00\",\"kind\":\"Booking\","
            + $"\"operationId\":\"{row.OperationId:D}\",\"ownerPreviewVersion\":\"scheduling-preview/1\","
            + $"\"schema\":\"vairas-chat-preview-consent/1\",\"schoolId\":\"{w.School:D}\","
            + "\"sourceRevisions\":{\"revision\":1},\"targetContext\":\"Scheduling\","
            + $"\"toolContractVersion\":\"chat-tools/1\",\"toolInvocationId\":\"{row.Id:D}\","
            + "\"toolName\":\"preview_lesson_booking\"}";
        Assert.That(row.Preview, Is.EqualTo(expected));
        Assert.That(row.ActionDigest, Is.EqualTo(Sha256(expected)));
        Assert.That(row.CanonicalArguments, Is.EqualTo(Arguments(w)));
        Assert.That(row.ExpectedSourceRevisions, Is.EqualTo("{\"revision\":1}"));
        Assert.That(row.ExpiresAt, Is.EqualTo(Now.AddSeconds(300)));
        Assert.That(row.Status, Is.EqualTo(InvocationStatus.AwaitingConfirmation));
        Assert.That(row.ToolContractVersion, Is.EqualTo("chat-tools/1"));
        Assert.That(row.TargetContext, Is.EqualTo("Scheduling"));
    }

    [Test]
    public async Task An_executable_action_is_stored_with_the_session_the_profile_and_the_command_digest()
    {
        var w = new TestWorld();
        w.Clock.AdjustTime(Now);
        w.Settings.Current.ConfirmedLessonActionsEnabled = true;
        var dispatcher = new LessonDispatcherFixture();
        var service = w.WithDispatcher(dispatcher);
        var session = await service.Conversations.CreateAsync(
            new(w.School, LessonActions.Profile),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        var row = await PrepareAsync(w, service, session.SessionId);
        var command = LessonActions.Digest(
            "Booking",
            JsonSerializer.Deserialize<JsonElement>(Arguments(w)),
            JsonSerializer.Deserialize<JsonElement>("{\"revision\":1}")
        );
        var expected =
            $"{{\"actorIdentityId\":\"{w.Actor.IdentityId:D}\",\"actorSessionId\":\"{w.Actor.SessionId:D}\","
            + $"\"actorUserId\":\"{w.Actor.UserId:D}\",\"arguments\":{Arguments(w)},"
            + $"\"commandDigest\":\"{command}\",\"conversationId\":\"{session.SessionId:D}\","
            + $"\"displayedPreview\":{{\"notice\":\"Synthetic owner preview\",\"schoolId\":\"{w.School:D}\"}},"
            + "\"executionProfile\":\"ConfirmedLessonActionsV1\",\"expiresAt\":\"2026-12-28T09:05:00+00:00\","
            + $"\"kind\":\"Booking\",\"operationId\":\"{row.OperationId:D}\","
            + "\"ownerPreviewVersion\":\"scheduling-preview/1\","
            + $"\"schema\":\"vairas-chat-confirmed-lesson-action/1\",\"schoolId\":\"{w.School:D}\","
            + "\"sourceRevisions\":{\"revision\":1},\"targetContext\":\"Scheduling\","
            + $"\"toolContractVersion\":\"chat-tools/1\",\"toolInvocationId\":\"{row.Id:D}\","
            + "\"toolName\":\"preview_lesson_booking\"}";
        Assert.That(row.Preview, Is.EqualTo(expected));
        Assert.That(row.ActionDigest, Is.EqualTo(Sha256(expected)));

        var receipt = await service.Executions.ExecuteAsync(
            w.School,
            row.Id,
            new(row.OperationId, row.ActionDigest!, true),
            row.OperationId,
            w.Actor,
            default
        );
        var stored = Expect.Single(w.Database.Rows<ToolInvocation>());
        Assert.That(stored.ResultSummary, Is.EqualTo(JsonSerializer.Serialize(dispatcher.Receipt, LessonActions.Json)));
        Assert.That(stored.ResultReference, Is.EqualTo(dispatcher.Receipt!.LessonId!.Value.ToString("D")));
        Assert.That(receipt, Is.EqualTo(dispatcher.Receipt));
        Assert.That(stored.ErrorCode, Is.EqualTo("COMMITTED"));
    }

    [Test]
    public async Task A_refused_action_is_stored_as_the_exact_refusal_document_and_its_digest()
    {
        var w = new TestWorld();
        w.Clock.AdjustTime(Now);
        var session = await w.Session();
        w.Owners.PreviewRefusal = new ConflictException(FailureReasons.OfOwner("RESOURCE_UNAVAILABLE"));
        w.Model.Turns.Enqueue(new(null, [new("call", "preview_lesson_booking", Booking(w))]));
        w.Model.Turns.Enqueue(new("That time is not available.", []));
        await w.Service.Messages.SendAsync(
            w.School,
            session.SessionId,
            new("Book a lesson"),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        var row = Expect.Single(w.Database.Rows<ToolInvocation>());
        var expected =
            $"{{\"actorIdentityId\":\"{w.Actor.IdentityId:D}\",\"actorUserId\":\"{w.Actor.UserId:D}\","
            + $"\"arguments\":{Arguments(w)},\"conversationId\":\"{session.SessionId:D}\","
            + "\"refusalCode\":\"RESOURCE_UNAVAILABLE\",\"schema\":\"vairas-chat-preview-refused/1\","
            + $"\"schoolId\":\"{w.School:D}\",\"targetContext\":\"Scheduling\","
            + $"\"toolContractVersion\":\"chat-tools/1\",\"toolInvocationId\":\"{row.Id:D}\","
            + "\"toolName\":\"preview_lesson_booking\"}";
        Assert.That(row.Preview, Is.EqualTo(expected));
        Assert.That(row.ActionDigest, Is.EqualTo(Sha256(expected)));
        Assert.That(row.CanonicalArguments, Is.EqualTo(Arguments(w)));
        Assert.That(row.ExpectedSourceRevisions, Is.EqualTo("{}"));
        Assert.That(row.ErrorCode, Is.EqualTo("RESOURCE_UNAVAILABLE"));
        Assert.That(row.Status, Is.EqualTo(InvocationStatus.Rejected));
        Assert.That(row.ExpiresAt, Is.EqualTo(Now.AddSeconds(300)));
    }

    [Test]
    public async Task A_read_is_stored_with_its_canonical_arguments_and_the_service_that_owns_the_facts()
    {
        var w = new TestWorld();
        w.Clock.AdjustTime(Now);
        var session = await w.Session();
        w.Model.Turns.Enqueue(
            new(null, [new("call", "get_student_training_progress", Wire.Element(new { enrollmentId = Enrollment }))])
        );
        await w.Service.Messages.SendAsync(
            w.School,
            session.SessionId,
            new("My progress"),
            Guid.NewGuid(),
            w.Actor,
            default
        );
        var row = Expect.Single(w.Database.Rows<ToolInvocation>());
        Assert.That(row.CanonicalArguments, Is.EqualTo($"{{\"enrollmentId\":\"{Enrollment:D}\"}}"));
        Assert.That(row.TargetContext, Is.EqualTo("LearningTracking"));
        Assert.That(row.Effect, Is.EqualTo(ToolEffect.Read));
        Assert.That(row.Status, Is.EqualTo(InvocationStatus.Succeeded));
        Assert.That(row.Preview, Is.Null);
        Assert.That(row.ActionDigest, Is.Null);
        Assert.That(row.ResultSummary, Is.Null);
    }

    private static async Task<ToolInvocation> PrepareAsync(TestWorld w, ChatServices service, Guid session)
    {
        w.Model.Turns.Enqueue(new(null, [new("call", "preview_lesson_booking", Booking(w))]));
        await service.Messages.SendAsync(w.School, session, new("Prepare a booking"), Guid.NewGuid(), w.Actor, default);
        return Expect.Single(w.Database.Rows<ToolInvocation>());
    }

    private static JsonElement Booking(TestWorld w)
    {
        return Wire.Element(
            new
            {
                schoolId = w.School,
                branchId = Branch,
                enrollmentId = Enrollment,
                studentId = Student,
                teacherId = Teacher,
                vehicleId = Vehicle,
                category = "B",
                startsAt = "2026-12-29T09:00:00Z",
                endsAt = "2026-12-29T09:45:00Z",
            }
        );
    }

    /// <summary>The arguments of <see cref="Booking"/> in the one exact form they are stored and hashed in.</summary>
    private static string Arguments(TestWorld w)
    {
        return $"{{\"branchId\":\"{Branch:D}\",\"category\":\"B\",\"endsAt\":\"2026-12-29T09:45:00.0000000+00:00\","
            + $"\"enrollmentId\":\"{Enrollment:D}\",\"schoolId\":\"{w.School:D}\","
            + $"\"startsAt\":\"2026-12-29T09:00:00.0000000+00:00\",\"studentId\":\"{Student:D}\","
            + $"\"teacherId\":\"{Teacher:D}\",\"vehicleId\":\"{Vehicle:D}\"}}";
    }

    private static string Sha256(string text)
    {
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
