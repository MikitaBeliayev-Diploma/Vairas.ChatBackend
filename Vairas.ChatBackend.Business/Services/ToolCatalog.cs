namespace Vairas.ChatBackend.Business.Services;

public static class ToolCatalog
{
    private static JsonElement Schema(string[] required, params (string Name, string Type)[] fields)
    {
        return Wire.Element(
            new
            {
                type = "object",
                additionalProperties = false,
                required,
                properties = fields.ToDictionary(
                    p => p.Name,
                    p => p.Type == "integer" ? (object)new { type = "integer" } : new { type = "string" }
                ),
            }
        );
    }

    /// <summary>
    /// Said in the description of every tool that takes a date-time. The model writes the clock time of the school and
    /// <see cref="Normalize"/> turns it into the UTC instant the owning service takes, so the model converts nothing.
    /// The input schemas stay as they are: they are compared with the schemas of the MCP server.
    /// </summary>
    private const string Clock =
        " Date-times are the school's clock time written as YYYY-MM-DDTHH:MM:SS, without \"Z\" and without an offset; the server converts them.";
    public static readonly IReadOnlyList<ToolDefinition> All =
    [
        new(
            "get_my_enrollments",
            "Read enrollments in the selected school: my own by default, or with scope \"school\" those I may see as staff (an administrator all, a teacher those of the assigned groups).",
            Schema([], ("scope", "string")),
            false
        ),
        new(
            "get_my_lessons",
            "Read lessons between from and to, a window of at most 31 days: my own by default, or every lesson of the selected school with scope \"school\" (administrators only)."
                + Clock,
            Schema(["from", "to"], ("from", "string"), ("to", "string"), ("scope", "string")),
            false
        ),
        new(
            "get_student_training_progress",
            "Read owner-authorized training progress. Unknown values remain unknown.",
            Schema(["enrollmentId"], ("enrollmentId", "string")),
            false
        ),
        new(
            "find_available_lessons",
            "Read provisional slots between from and to. Never holds a reservation." + Clock,
            Schema(
                ["branchId", "teacherId", "category", "from", "to", "durationMinutes"],
                ("schoolId", "string"),
                ("branchId", "string"),
                ("teacherId", "string"),
                ("category", "string"),
                ("from", "string"),
                ("to", "string"),
                ("durationMinutes", "integer"),
                ("enrollmentId", "string"),
                ("studentId", "string"),
                ("vehicleId", "string")
            ),
            false
        ),
        new(
            "get_school_resources",
            "Read the selected school's branches, groups, people (names with their studentId and teacherId) and vehicles, so names such as an instructor, a learner, a group or a registration number can be turned into the identifiers other tools need. Parts the caller may not see are listed in \"unavailable\".",
            Schema([]),
            false
        ),
        new(
            "preview_lesson_booking",
            "Prepare an exact advisory booking preview. A practical lesson needs enrollmentId, studentId and vehicleId; a theory lesson needs groupId instead. Only users with the owner's booking permission can use it."
                + Clock,
            Schema(
                ["branchId", "teacherId", "category", "startsAt", "endsAt"],
                ("schoolId", "string"),
                ("branchId", "string"),
                ("enrollmentId", "string"),
                ("studentId", "string"),
                ("groupId", "string"),
                ("teacherId", "string"),
                ("vehicleId", "string"),
                ("category", "string"),
                ("startsAt", "string"),
                ("endsAt", "string")
            ),
            true
        ),
        new(
            "preview_lesson_rescheduling",
            "Prepare an exact advisory move preview of a practical lesson (enrollmentId) or a theory lesson (groupId). No lesson is moved."
                + Clock,
            Schema(
                ["lessonId", "expectedVersion", "startsAt", "endsAt", "reason"],
                ("schoolId", "string"),
                ("lessonId", "string"),
                ("enrollmentId", "string"),
                ("groupId", "string"),
                ("expectedVersion", "integer"),
                ("startsAt", "string"),
                ("endsAt", "string"),
                ("reason", "string")
            ),
            true
        ),
    ];

    /// <summary>The service that owns the facts a reading tool returns.</summary>
    public static string TargetContext(string name)
    {
        return name switch
        {
            ToolNames.GetStudentTrainingProgress => TargetContexts.LearningTracking,
            ToolNames.GetMyEnrollments or ToolNames.GetSchoolResources => TargetContexts.SchoolManagement,
            _ => TargetContexts.Scheduling,
        };
    }

    public static ToolDefinition Definition(string name)
    {
        return All.SingleOrDefault(t => t.Name == name) ?? throw new BadRequestException(FailureReasons.ToolNotAllowed);
    }

    /// <summary>
    /// Checks the arguments of a tool call and writes them in one exact form: identifiers as lower-case GUIDs, date-times
    /// as UTC instants. A date-time without "Z" or an offset is the clock time of <paramref name="zone"/>, the school's
    /// time zone; without a zone it is read as UTC, which is how already normalized arguments are written.
    /// </summary>
    public static JsonElement Normalize(string name, JsonElement value, Guid school, TimeZoneInfo? zone = null)
    {
        var definition = Definition(name);
        if (value.ValueKind != JsonValueKind.Object)
        {
            throw new BadRequestException(FailureReasons.InvalidToolArguments);
        }

        _ = CanonicalJson.Serialize(value);
        var allowed = definition.Schema.GetProperty("properties");
        foreach (var property in value.EnumerateObject())
        {
            if (!allowed.TryGetProperty(property.Name, out var schema))
            {
                throw new BadRequestException(FailureReasons.InvalidToolArguments);
            }

            var type = schema.GetProperty("type").GetString();
            if (
                type == "string" && property.Value.ValueKind != JsonValueKind.String
                || type == "integer"
                    && (property.Value.ValueKind != JsonValueKind.Number || !property.Value.TryGetInt32(out _))
            )
            {
                throw new BadRequestException(FailureReasons.InvalidToolArguments);
            }
        }
        foreach (var required in definition.Schema.GetProperty("required").EnumerateArray())
        {
            if (!value.TryGetProperty(required.GetString()!, out _))
            {
                throw new BadRequestException(FailureReasons.MissingToolArgument);
            }
        }

        var normalized = JsonNode.Parse(value.GetRawText())!.AsObject();
        foreach (var property in value.EnumerateObject())
        {
            if (property.Name.EndsWith("Id", StringComparison.Ordinal))
            {
                if (!Guid.TryParse(property.Value.GetString(), out var id) || id == Guid.Empty)
                {
                    throw new BadRequestException(FailureReasons.InvalidToolArguments);
                }

                if (property.Name == "schoolId" && id != school)
                {
                    throw new NotFoundException(FailureReasons.ResourceNotAvailable);
                }

                normalized[property.Name] = id.ToString("D");
            }
            if (property.Name is "from" or "to" or "startsAt" or "endsAt")
            {
                var time = SchoolTime.Instant(
                    zone ?? TimeZoneInfo.Utc,
                    property.Value.GetString()!,
                    exact: property.Name is "startsAt" or "endsAt"
                );
                normalized[property.Name] = StoredTime.Truncate(time).ToString("O", CultureInfo.InvariantCulture);
            }
        }
        if (
            normalized["reason"] is JsonNode reason
            && (string.IsNullOrWhiteSpace(reason.GetValue<string>()) || reason.GetValue<string>().Length > 500)
        )
        {
            throw new BadRequestException(FailureReasons.InvalidToolArguments);
        }

        if (normalized["scope"] is JsonNode scope && scope.GetValue<string>() is not ("mine" or "school"))
        {
            throw new BadRequestException(FailureReasons.InvalidToolArguments);
        }
        // A lesson is either practical (one learner, one vehicle) or theory (one group): the two shapes never mix.
        if (
            name == "preview_lesson_booking"
            && !(
                normalized["groupId"] is null
                    ? normalized["enrollmentId"] is not null
                        && normalized["studentId"] is not null
                        && normalized["vehicleId"] is not null
                    : normalized["enrollmentId"] is null
                        && normalized["studentId"] is null
                        && normalized["vehicleId"] is null
            )
        )
        {
            throw new BadRequestException(FailureReasons.MissingToolArgument);
        }

        if (
            name == "preview_lesson_rescheduling"
            && (normalized["groupId"] is null) == (normalized["enrollmentId"] is null)
        )
        {
            throw new BadRequestException(FailureReasons.MissingToolArgument);
        }

        if (normalized["expectedVersion"] is JsonNode version && version.GetValue<int>() < 1)
        {
            throw new BadRequestException(FailureReasons.InvalidToolArguments);
        }

        if (normalized["durationMinutes"] is JsonNode duration && duration.GetValue<int>() is < 1 or > 1440)
        {
            throw new BadRequestException(FailureReasons.InvalidToolArguments);
        }

        if (
            normalized["category"] is JsonNode category
            && (string.IsNullOrWhiteSpace(category.GetValue<string>()) || category.GetValue<string>().Length > 8)
        )
        {
            throw new BadRequestException(FailureReasons.InvalidToolArguments);
        }

        if (normalized["from"] is not null && normalized["to"] is not null)
        {
            var from = DateTimeOffset.Parse(normalized["from"]!.GetValue<string>(), CultureInfo.InvariantCulture);
            var to = DateTimeOffset.Parse(normalized["to"]!.GetValue<string>(), CultureInfo.InvariantCulture);
            if (to <= from || to - from > TimeSpan.FromDays(31))
            {
                throw new BadRequestException(FailureReasons.QueryWindowExceeded);
            }
        }
        if (
            normalized["startsAt"] is not null
            && normalized["endsAt"] is not null
            && DateTimeOffset.Parse(normalized["endsAt"]!.GetValue<string>(), CultureInfo.InvariantCulture)
                <= DateTimeOffset.Parse(normalized["startsAt"]!.GetValue<string>(), CultureInfo.InvariantCulture)
        )
        {
            throw new BadRequestException(FailureReasons.InvalidToolArguments);
        }

        return JsonSerializer.SerializeToElement(normalized);
    }
}
