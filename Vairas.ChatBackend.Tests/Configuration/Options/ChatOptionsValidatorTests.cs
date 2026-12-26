namespace Vairas.ChatBackend.Tests.Configuration.Options;

[Category("Unit")]
public sealed class ChatOptionsValidatorTests
{
    [Test]
    public void A_time_zone_the_host_does_not_know_stops_start_up_instead_of_guessing()
    {
        var validator = new ChatOptionsValidator();
        Assert.That(validator.Validate(null, new()).Succeeded, Is.True);
        Assert.That(new ChatOptions().TimeZone, Is.EqualTo("Europe/Vilnius"));
        Assert.That(validator.Validate(null, new() { TimeZone = "America/New_York" }).Succeeded, Is.True);
        foreach (var unknown in new[] { "", " ", "Europe/Atlantis", "FLE Standard Time", "+02:00" })
        {
            Assert.That(
                validator.Validate(null, new() { TimeZone = unknown }).FailureMessage,
                Does.Contain("Chat:TimeZone")
            );
        }

        Assert.That(validator.Validate(null, new() { MaxToolCalls = 5 }).FailureMessage, Does.Contain("Chat limits"));
        Assert.That(
            Expect.ThrowsBusiness(() => SchoolTime.Zone("Europe/Atlantis")).Reason.Code,
            Is.EqualTo("SCHOOL_TIME_ZONE_INVALID")
        );
    }
}
