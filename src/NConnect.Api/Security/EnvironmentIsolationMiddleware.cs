using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Middleware;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NConnect.Api.Data;
namespace NConnect.Api.Security;

public sealed class EnvironmentIsolationMiddleware : IFunctionsWorkerMiddleware
{
    public async Task Invoke(FunctionContext context, FunctionExecutionDelegate next)
    {
        var policy = context.InstanceServices.GetRequiredService<EnvironmentPolicy>(); policy.Validate();
        var db = context.InstanceServices.GetRequiredService<NConnectDbContext>();
        var stamp = await db.EnvironmentStamps.AsNoTracking().SingleAsync(x => x.Id == 1);
        if (!policy.Matches(stamp.Name) || !policy.MatchesInstance(stamp.InstanceId)) throw new InvalidOperationException("Database environment does not match this API. Request refused.");
        await next(context);
    }
}
