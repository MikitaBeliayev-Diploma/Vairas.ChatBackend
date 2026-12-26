namespace Vairas.ChatBackend.Domain.Tests.Entities;

[Category("Unit")]
public sealed class ConversationTests
{
    private static readonly DateTimeOffset Created = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);

    [Test]
    public void A_new_conversation_shows_actions_without_carrying_them_out()
    {
        var conversation = new Conversation();

        Assert.Multiple(() =>
        {
            Assert.That(conversation.ExecutionProfile, Is.EqualTo("PreviewOnlyV1"));
            Assert.That(conversation.Revision, Is.EqualTo(1));
            Assert.That(conversation.IsOpen, Is.True);
        });
    }

    [Test]
    public void Archiving_closes_the_conversation_and_raises_its_revision()
    {
        var conversation = Open();

        conversation.Archive(Created.AddMinutes(5));

        Assert.Multiple(() =>
        {
            Assert.That(conversation.Status, Is.EqualTo(ConversationStatus.Archived));
            Assert.That(conversation.IsOpen, Is.False);
            Assert.That(conversation.ArchivedAt, Is.EqualTo(Created.AddMinutes(5)));
            Assert.That(conversation.Revision, Is.EqualTo(2));
        });
    }

    [Test]
    public void A_clock_that_stepped_back_does_not_archive_a_conversation_before_it_was_created()
    {
        var conversation = Open();

        conversation.Archive(Created.AddSeconds(-2));

        Assert.That(conversation.ArchivedAt, Is.EqualTo(Created));
    }

    [Test]
    public void The_request_that_archived_the_conversation_is_recognised_when_it_is_repeated()
    {
        var conversation = Open();
        var request = Guid.NewGuid();

        conversation.RememberArchiveRequest(request, 1);

        Assert.Multiple(() =>
        {
            Assert.That(conversation.WasArchivedBy(request, 1), Is.True);
            Assert.That(conversation.WasArchivedBy(request, 2), Is.False);
            Assert.That(conversation.WasArchivedBy(Guid.NewGuid(), 1), Is.False);
        });
    }

    [Test]
    public void A_conversation_nobody_archived_matches_no_archive_request()
    {
        var conversation = Open();

        Assert.That(conversation.WasArchivedBy(Guid.NewGuid(), 1), Is.False);
    }

    private static Conversation Open()
    {
        return new Conversation
        {
            Id = Guid.NewGuid(),
            Status = ConversationStatus.Open,
            CreatedAt = Created,
        };
    }
}
