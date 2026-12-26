namespace Vairas.ChatBackend.Business.Services;

/// <summary>
/// The answer given when the model provider's content filter blocked a request. The model produced nothing usable, so
/// the text is fixed and only its language follows the user's message (Russian, Lithuanian, otherwise English).
/// </summary>
public static class ContentRefusal
{
    public const string English =
        "I can't help with that request. I can show your lessons, enrollments or training progress, or prepare a lesson change for you to confirm.";
    public const string Russian =
        "Я не могу помочь с этим запросом. Я могу показать ваши занятия, зачисления или прогресс обучения либо подготовить изменение занятия, которое вы подтвердите.";
    public const string Lithuanian =
        "Negaliu padėti su šiuo prašymu. Galiu parodyti jūsų pamokas, mokymosi programas ar pažangą arba paruošti pamokos pakeitimą, kurį patvirtinsite.";

    public static string For(string? message)
    {
        if (string.IsNullOrEmpty(message))
        {
            return English;
        }

        if (message.Any(c => c is >= 'А' and <= 'я' or 'Ё' or 'ё'))
        {
            return Russian;
        }

        if (message.Any(c => "ąčęėįšųūžĄČĘĖĮŠŲŪŽ".Contains(c)))
        {
            return Lithuanian;
        }

        return English;
    }
}
