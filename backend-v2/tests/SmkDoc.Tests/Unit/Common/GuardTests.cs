using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using Xunit;

namespace SmkDoc.Tests.Unit.Common;

public sealed class GuardTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NotNullOrWhiteSpace_WhenBlank_ThrowsDomainValidationException(string? input)
    {
        var ex = Assert.Throws<DomainValidationException>(() => Guard.NotNullOrWhiteSpace(input, 50));
        Assert.Equal(ErrorCodes.ValidationFailed, ex.ErrorCode);
        Assert.Single(ex.Errors);
    }

    [Fact]
    public void NotNullOrWhiteSpace_WhenExceedsMaxLength_ThrowsMaxLengthError()
    {
        var ex = Assert.Throws<DomainValidationException>(() => Guard.NotNullOrWhiteSpace("abcdef", 5));
        Assert.Equal("MAX_LENGTH", ex.Errors[0].Code);
    }

    [Fact]
    public void NotNullOrWhiteSpace_WhenValid_ReturnsTrimmedValue()
    {
        var result = Guard.NotNullOrWhiteSpace("  hello  ", 10);
        Assert.Equal("hello", result);
    }

    [Fact]
    public void NotEmpty_WhenEmptyGuid_ThrowsDomainValidationException()
    {
        Assert.Throws<DomainValidationException>(() => Guard.NotEmpty(Guid.Empty));
    }

    [Theory]
    [InlineData(0, 1, 10)]
    [InlineData(11, 1, 10)]
    public void InRange_WhenOutOfBounds_ThrowsOutOfRangeError(int value, int min, int max)
    {
        var ex = Assert.Throws<DomainValidationException>(() => Guard.InRange(value, min, max));
        Assert.Equal("OUT_OF_RANGE", ex.Errors[0].Code);
    }
}
