namespace Vairas.ChatBackend.Business.Services;

public static class Wire
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    public static JsonElement Element<T>(T value)
    {
        return JsonSerializer.SerializeToElement(value, Json);
    }

    public static T Read<T>(JsonElement value)
    {
        return value.Deserialize<T>(Json) ?? throw new BadRequestException(FailureReasons.ValidationFailed);
    }

    public static T Read<T>(string value)
    {
        return JsonSerializer.Deserialize<T>(value, Json)
            ?? throw new BadRequestException(FailureReasons.ValidationFailed);
    }
}
