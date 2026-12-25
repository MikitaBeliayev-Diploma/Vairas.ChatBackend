using System.Text.Json;
using System.Text.Json.Serialization;
using Vairas.ChatBackend.Domain;

namespace Vairas.ChatBackend.Business;

public sealed class ChatOptions
{
    public int RunSeconds { get; set; } = 60;
    public int ModelSeconds { get; set; } = 20;
    public int PreviewSeconds { get; set; } = 300;
    public int MaxToolCalls { get; set; } = 4;
    public bool EmergencyDisabled { get; set; }
    public bool RecoveryWorkerEnabled { get; set; } = true;

    /// <summary>Execution of actions a person confirmed in the assistant (AC-049). On by default; set false to switch the capability off.</summary>
    public bool ConfirmedLessonActionsEnabled { get; set; } = true;

    /// <summary>
    /// IANA time zone of the school's wall clock. A time a person gives without naming a zone is read in this zone, and
    /// the assistant answers in it. It is the zone Scheduling applies its rules in (<c>SchedulingRuleEngine.TimeZoneId</c>)
    /// and the web UI shows times in; schools have no time zone of their own yet.
    /// </summary>
    public string TimeZone { get; set; } = "Europe/Vilnius";
}
