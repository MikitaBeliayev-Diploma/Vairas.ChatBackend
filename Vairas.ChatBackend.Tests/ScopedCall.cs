using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.Extensions.DependencyInjection;

namespace Vairas.ChatBackend.Tests;

/// <summary>
/// Stands in for a scoped service: each call creates a dependency scope, resolves the service in it, makes the call
/// and disposes the scope when the returned task has finished.
/// </summary>
public class ScopedCall<TService> : DispatchProxy
    where TService : class
{
    private static readonly MethodInfo WithResult = typeof(ScopedCall<TService>).GetMethod(
        nameof(AwaitResultAsync),
        BindingFlags.NonPublic | BindingFlags.Static
    )!;

    private IServiceProvider provider = null!;

    public static TService To(IServiceProvider provider)
    {
        var proxy = Create<TService, ScopedCall<TService>>();
        ((ScopedCall<TService>)(object)proxy).provider = provider;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        var scope = provider.CreateAsyncScope();
        object? result;
        try
        {
            result = targetMethod!.Invoke(scope.ServiceProvider.GetRequiredService<TService>(), args);
        }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            scope.Dispose();
            ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
            throw;
        }

        if (result is not Task task)
        {
            scope.Dispose();
            return result;
        }

        var returnType = targetMethod.ReturnType;
        return returnType.IsGenericType
            ? WithResult.MakeGenericMethod(returnType.GetGenericArguments()[0]).Invoke(null, [task, scope])
            : AwaitAsync(task, scope);
    }

    private static async Task AwaitAsync(Task task, AsyncServiceScope scope)
    {
        await using (scope)
        {
            await task;
        }
    }

    private static async Task<TResult> AwaitResultAsync<TResult>(Task<TResult> task, AsyncServiceScope scope)
    {
        await using (scope)
        {
            return await task;
        }
    }
}
