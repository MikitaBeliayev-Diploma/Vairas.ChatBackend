namespace Vairas.ChatBackend.Business.Tests.Services;

[Category("Unit")]
public sealed class ToolCatalogTests
{
    [TestCase("{\"url\":\"https://evil.invalid\"}")]
    [TestCase("{\"actorUserId\":\"11111111-1111-4111-8111-111111111111\"}")]
    [TestCase("[]")]
    [TestCase("{\"enrollmentId\":null}")]
    [TestCase("{\"enrollmentId\":\"bad\"}")]
    [TestCase("{}")]
    public void Tool_schemas_are_closed_and_require_valid_typed_arguments(string json)
    {
        using var value = JsonDocument.Parse(json);
        Expect.ThrowsBusiness(() =>
            ToolCatalog.Normalize("get_student_training_progress", value.RootElement, Guid.NewGuid())
        );
    }

    [Test]
    public void School_overrides_and_invalid_ranges_are_rejected()
    {
        var w = new TestWorld();
        var booking = System.Text.Json.Nodes.JsonNode.Parse(w.Booking().GetRawText())!.AsObject();
        booking["schoolId"] = Guid.NewGuid();
        Expect.ThrowsBusiness(() => ToolCatalog.Normalize("preview_lesson_booking", Wire.Element(booking), w.School));
        Expect.ThrowsBusiness(() =>
            ToolCatalog.Normalize("get_my_lessons", Wire.Element(new { from = "bad", to = "bad" }), w.School)
        );
        Expect.ThrowsBusiness(() =>
            ToolCatalog.Normalize(
                "get_my_lessons",
                Wire.Element(new { from = "2030-01-01T00:00:00Z", to = "2031-01-01T00:00:00Z" }),
                w.School
            )
        );
        Expect.ThrowsBusiness(() =>
            ToolCatalog.Normalize(
                "get_my_lessons",
                Wire.Element(
                    new
                    {
                        from = "2030-01-01T00:00:00Z",
                        to = "2030-01-02T00:00:00Z",
                        scope = "everyone",
                    }
                ),
                w.School
            )
        );
        Assert.That(
            ToolCatalog
                .Normalize(
                    "get_my_lessons",
                    Wire.Element(
                        new
                        {
                            from = "2030-01-01T00:00:00Z",
                            to = "2030-01-02T00:00:00Z",
                            scope = "school",
                        }
                    ),
                    w.School
                )
                .GetProperty("scope")
                .GetString(),
            Is.EqualTo("school")
        );
        booking = System.Text.Json.Nodes.JsonNode.Parse(w.Booking().GetRawText())!.AsObject();
        booking["endsAt"] = booking["startsAt"]!.DeepClone();
        Expect.ThrowsBusiness(() => ToolCatalog.Normalize("preview_lesson_booking", Wire.Element(booking), w.School));
        Assert.That(ToolCatalog.All.Count, Is.EqualTo(7));
        Assert.That(
            ToolCatalog.All.Any(t =>
                t.Name.StartsWith("create_", StringComparison.Ordinal)
                || t.Name.StartsWith("confirm", StringComparison.Ordinal)
            ),
            Is.False
        );
    }

    [Test]
    public void Integer_ranges_and_rescheduling_reason_are_checked()
    {
        var school = Guid.NewGuid();
        var args = Wire.Element(
            new
            {
                lessonId = Guid.NewGuid(),
                enrollmentId = Guid.NewGuid(),
                expectedVersion = 0,
                startsAt = "2030-01-01T10:00:00Z",
                endsAt = "2030-01-01T11:00:00Z",
                reason = "Move",
            }
        );
        Expect.ThrowsBusiness(() => ToolCatalog.Normalize("preview_lesson_rescheduling", args, school));
        var node = System.Text.Json.Nodes.JsonNode.Parse(args.GetRawText())!.AsObject();
        node["expectedVersion"] = 1;
        node["reason"] = new string('x', 501);
        Expect.ThrowsBusiness(() => ToolCatalog.Normalize("preview_lesson_rescheduling", Wire.Element(node), school));
        node["reason"] = "Move";
        node["expectedVersion"] = "one";
        Expect.ThrowsBusiness(() => ToolCatalog.Normalize("preview_lesson_rescheduling", Wire.Element(node), school));
    }

    [Test]
    public void Lesson_previews_accept_a_practical_or_a_theory_shape_but_never_a_mix()
    {
        var school = Guid.NewGuid();
        var id = Guid.NewGuid().ToString("D");
        var theory = new Dictionary<string, object>
        {
            ["branchId"] = id,
            ["groupId"] = id,
            ["teacherId"] = id,
            ["category"] = "B",
            ["startsAt"] = "2030-01-07T08:00:00Z",
            ["endsAt"] = "2030-01-07T08:45:00Z",
        };
        Assert.That(
            ToolCatalog
                .Normalize("preview_lesson_booking", Wire.Element(theory), school)
                .GetProperty("groupId")
                .GetString(),
            Is.EqualTo(id)
        );
        // A group lesson has no single learner and no vehicle.
        Expect.ThrowsBusiness(() =>
            ToolCatalog.Normalize(
                "preview_lesson_booking",
                Wire.Element(new Dictionary<string, object>(theory) { ["vehicleId"] = id }),
                school
            )
        );
        // A practical lesson needs the learner, the enrollment and the vehicle together.
        var partial = new Dictionary<string, object>(theory) { ["enrollmentId"] = id };
        partial.Remove("groupId");
        Expect.ThrowsBusiness(() => ToolCatalog.Normalize("preview_lesson_booking", Wire.Element(partial), school));
        var move = new Dictionary<string, object>
        {
            ["lessonId"] = id,
            ["expectedVersion"] = 1,
            ["startsAt"] = "2030-01-07T10:00:00Z",
            ["endsAt"] = "2030-01-07T10:45:00Z",
            ["reason"] = "Agreed",
        };
        Expect.ThrowsBusiness(() => ToolCatalog.Normalize("preview_lesson_rescheduling", Wire.Element(move), school));
        Assert.That(
            ToolCatalog
                .Normalize(
                    "preview_lesson_rescheduling",
                    Wire.Element(new Dictionary<string, object>(move) { ["groupId"] = id }),
                    school
                )
                .GetProperty("groupId")
                .GetString(),
            Is.EqualTo(id)
        );
        Expect.ThrowsBusiness(() =>
            ToolCatalog.Normalize(
                "preview_lesson_rescheduling",
                Wire.Element(new Dictionary<string, object>(move) { ["groupId"] = id, ["enrollmentId"] = id }),
                school
            )
        );
    }
}
