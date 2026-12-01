using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Hosting;
using SmkDoc.Application;
using SmkDoc.Infrastructure;

namespace SmkDoc.Worker;

[ExcludeFromCodeCoverage]
public static class Program
{
    public static async Task Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);

        builder.Services
            .AddApplicationServices()
            .AddInfrastructureKernel(builder.Configuration);

        using var host = builder.Build();
        await host.RunAsync();
    }
}
