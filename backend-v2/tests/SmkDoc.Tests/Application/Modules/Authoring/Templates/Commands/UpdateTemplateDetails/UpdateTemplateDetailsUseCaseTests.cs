using SmkDoc.Application.Common.Behaviors;
using SmkDoc.Application.Modules.Authoring.Templates.Commands.UpdateTemplateDetails;
using SmkDoc.Application.Modules.Authoring.Templates.DTOs;
using SmkDoc.Domain.Entities;
using SmkDoc.Domain.ValueObjects.Ids;
using SmkDoc.Tests.Common.Builders;
using ValidationException = SmkDoc.Application.Common.Exceptions.ValidationException;

namespace SmkDoc.Tests.Application.Modules.Authoring.Templates.Commands.UpdateTemplateDetails;

public sealed class UpdateTemplateDetailsUseCaseTests
{
    private readonly ITemplateRepository _templateRepo = Substitute.For<ITemplateRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly FakeTimeProvider _timeProvider = TestConstants.CreateFakeClock();

    public UpdateTemplateDetailsUseCaseTests()
    {
        _unitOfWork.CommitAsync(Arg.Any<CancellationToken>()).Returns(1);
    }

    private UpdateTemplateDetailsUseCase CreateSut() => new(
        _templateRepo,
        _unitOfWork,
        _timeProvider);

    [Fact]
    public async Task ExecuteAsync_WhenCommandIsInvalid_ShouldFailFastWithoutTouchingDb()
    {
        // Arrange
        var invalidCommand = new UpdateTemplateDetailsCommand(Guid.Empty, "", null);
        var pipeline = new ValidatingUseCaseDecorator<UpdateTemplateDetailsCommand, TemplateResultDto>(
            CreateSut(),
            [new UpdateTemplateDetailsCommandValidator()]);

        // Act
        var act = () => pipeline.ExecuteAsync(invalidCommand, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<ValidationException>();
        await _templateRepo.DidNotReceive().GetByIdAsync(Arg.Any<TemplateId>(), Arg.Any<CancellationToken>());
        await _unitOfWork.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_WhenTemplateNotFound_ShouldThrowNotFoundException()
    {
        // Arrange
        var templateId = Guid.NewGuid();
        _templateRepo.GetByIdAsync(new TemplateId(templateId), Arg.Any<CancellationToken>())
            .Returns((Template?)null);

        var command = new UpdateTemplateDetailsCommand(templateId, "New Name", "New Category");

        // Act
        var act = () => CreateSut().ExecuteAsync(command, CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<NotFoundException>();
        _templateRepo.DidNotReceive().Update(Arg.Any<Template>());
        await _unitOfWork.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_WhenValid_ShouldUpdateDetailsAndCommit()
    {
        // Arrange
        var templateId = Guid.NewGuid();
        Template template = TemplateBuilder.ATemplate()
            .WithId(templateId)
            .WithName("Old Name")
            .WithSlug("slug");

        _templateRepo.GetByIdAsync(new TemplateId(templateId), Arg.Any<CancellationToken>())
            .Returns(template);

        var command = new UpdateTemplateDetailsCommand(templateId, "Updated Name", "Updated Category", template.Version);

        // Act
        TemplateResultDto result = await CreateSut().ExecuteAsync(command, CancellationToken.None);

        // Assert
        template.Name.Value.Should().Be("Updated Name");
        template.Category.Should().Be("Updated Category");
        result.Name.Should().Be("Updated Name");
        result.Category.Should().Be("Updated Category");

        _templateRepo.Received(1).Update(template);
        await _unitOfWork.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_WhenIsActiveTrue_ShouldReactivateDeactivatedTemplate()
    {
        // Arrange
        var templateId = Guid.NewGuid();
        Template template = TemplateBuilder.ATemplate()
            .WithId(templateId)
            .WithName("Old Name")
            .WithSlug("slug")
            .AsInactive();

        _templateRepo.GetByIdAsync(new TemplateId(templateId), Arg.Any<CancellationToken>())
            .Returns(template);

        var command = new UpdateTemplateDetailsCommand(
            templateId,
            "Reactivated Name",
            "contract",
            template.Version,
            IsActive: true);

        // Act
        TemplateResultDto result = await CreateSut().ExecuteAsync(command, CancellationToken.None);

        // Assert
        template.IsActive.Should().BeTrue();
        result.IsActive.Should().BeTrue();
        _templateRepo.Received(1).Update(template);
        await _unitOfWork.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }
}
