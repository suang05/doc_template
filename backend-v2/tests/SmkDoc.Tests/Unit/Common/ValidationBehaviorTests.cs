using FluentValidation;
using SmkDoc.Application.Common.Behaviors;
using Xunit;
using AppValidationException = SmkDoc.Application.Common.Exceptions.ValidationException;

namespace SmkDoc.Tests.Unit.Common;

public sealed class ValidationBehaviorTests
{
    [Fact]
    public async Task Handle_WhenAllValidatorsPass_InvokesNextDelegate()
    {
        var behavior = new ValidationBehavior<SampleRequest, string>([new SampleRequestValidator()]);

        var result = await behavior.Handle(
            new SampleRequest("valid-slug", 10),
            () => Task.FromResult("ok"),
            CancellationToken.None);

        Assert.Equal("ok", result);
    }

    [Fact]
    public async Task Handle_WhenValidatorsFail_ThrowsValidationExceptionWithJsonPointers()
    {
        var behavior = new ValidationBehavior<SampleRequest, string>([new SampleRequestValidator()]);

        var ex = await Assert.ThrowsAsync<AppValidationException>(() =>
            behavior.Handle(
                new SampleRequest(string.Empty, 0),
                () => Task.FromResult("never"),
                CancellationToken.None));

        Assert.Equal(2, ex.Errors.Count);
        Assert.Contains(ex.Errors, e => e.JsonPointer == "/slug");
        Assert.Contains(ex.Errors, e => e.JsonPointer == "/count");
    }

    private sealed record SampleRequest(string Slug, int Count);

    private sealed class SampleRequestValidator : AbstractValidator<SampleRequest>
    {
        public SampleRequestValidator()
        {
            RuleFor(x => x.Slug).NotEmpty();
            RuleFor(x => x.Count).GreaterThan(0);
        }
    }
}
