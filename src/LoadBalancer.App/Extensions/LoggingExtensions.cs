using Microsoft.Extensions.Hosting;
using Serilog;

namespace LoadBalancer.App.Extensions;

public static class LoggingExtensions
{
    public static IHostBuilder UseSerilogLogging(this IHostBuilder builder)
    {
        return builder.UseSerilog((context, services, cfg) => cfg
            .ReadFrom.Configuration(context.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .WriteTo.Console()
        );
    }
}
