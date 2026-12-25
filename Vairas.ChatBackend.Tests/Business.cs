using Vairas.ChatBackend.Domain;
using Xunit;

namespace Vairas.ChatBackend.Tests;

/// <summary>Assertions on application errors by category; the HTTP status is derived exactly as the API layer maps it.</summary>
internal static class Business
{
    public static async Task<VairasBaseException> ThrowsBusinessAsync(Func<Task> action) =>
        await Assert.ThrowsAnyAsync<VairasBaseException>(action);

    public static VairasBaseException ThrowsBusiness(Action action) => Assert.ThrowsAny<VairasBaseException>(action);

    public static int HttpStatus(this VairasBaseException exception) =>
        exception switch
        {
            BadRequestException => 400,
            UnauthorizedException => 401,
            ForbiddenException => 403,
            NotFoundException => 404,
            ConflictException => 409,
            UnprocessableEntityException => 422,
            ServiceUnavailableException => 503,
            _ => 500,
        };
}
