using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Vairas.ChatBackend.Business;
using Vairas.ChatBackend.Configuration.Options;
using Vairas.ChatBackend.Persistence;

namespace Vairas.ChatBackend.Configuration;

public static class ConfigureDatabase
{
    public static IServiceCollection AddChatDatabase(this IServiceCollection services)
    {
        services.AddPersistence(provider => provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.Chat);
        return services;
    }
}
