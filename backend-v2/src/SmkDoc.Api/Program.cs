using System.Diagnostics.CodeAnalysis;
using Scalar.AspNetCore;
using SmkDoc.Api.Extensions;
using SmkDoc.Application;
using SmkDoc.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddApplicationServices()
    .AddInfrastructureKernel(builder.Configuration)
    .AddPresentationKernel();

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.MapControllers();

await app.RunAsync();

[ExcludeFromCodeCoverage]
public partial class Program
{
    protected Program()
    {
    }
}
