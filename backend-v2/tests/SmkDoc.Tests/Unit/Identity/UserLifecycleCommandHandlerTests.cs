using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Application.Features.Identity.ActivateManagementUser;
using SmkDoc.Application.Features.Identity.DeactivateManagementUser;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Identity;
using Xunit;

namespace SmkDoc.Tests.Unit.Identity;

public sealed class UserLifecycleCommandHandlerTests
{
    private static readonly DateTimeOffset FixedTime = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task DeactivateManagementUser_WhenTargetIsSelf_ThrowsConflictWithoutMutating()
    {
        var selfId = Guid.CreateVersion7();
        var repo = Substitute.For<IUserRepository>();
        var statusReader = Substitute.For<IUserStatusReader>();
        var refreshTokens = Substitute.For<IRefreshTokenStore>();
        var uow = Substitute.For<IUnitOfWork>();

        var handler = new DeactivateManagementUserCommandHandler(
            repo, statusReader, refreshTokens, uow, new FakeTimeProvider(FixedTime));

        await Assert.ThrowsAsync<ConflictException>(() =>
            handler.Handle(new DeactivateManagementUserCommand(selfId, selfId), CancellationToken.None));

        await uow.DidNotReceiveWithAnyArgs().CommitAsync(default);
        await refreshTokens.DidNotReceiveWithAnyArgs().RevokeAllForUserAsync(default, default, default);
        await statusReader.DidNotReceiveWithAnyArgs().InvalidateAsync(default, default);
    }

    [Fact]
    public async Task DeactivateManagementUser_ValidTarget_DeactivatesRevokesTokensAndInvalidatesCache()
    {
        var actorId = Guid.CreateVersion7();
        var user = User.Create(
            EmailAddress.Create("target@example.com"),
            "hashed-password-placeholder",
            "Target User",
            SystemRole.User,
            FixedTime.AddDays(-1));

        var repo = Substitute.For<IUserRepository>();
        repo.FindByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        var statusReader = Substitute.For<IUserStatusReader>();
        var refreshTokens = Substitute.For<IRefreshTokenStore>();
        var uow = Substitute.For<IUnitOfWork>();

        var handler = new DeactivateManagementUserCommandHandler(
            repo, statusReader, refreshTokens, uow, new FakeTimeProvider(FixedTime));

        var dto = await handler.Handle(new DeactivateManagementUserCommand(user.Id.Value, actorId), CancellationToken.None);

        Assert.False(dto.IsActive);
        Assert.False(user.IsActive);
        await uow.Received(1).CommitAsync(Arg.Any<CancellationToken>());
        await refreshTokens.Received(1).RevokeAllForUserAsync(user.Id.Value, FixedTime, CancellationToken.None);
        await statusReader.Received(1).InvalidateAsync(user.Id.Value, CancellationToken.None);
    }

    [Fact]
    public async Task DeactivateManagementUser_WhenAlreadyInactive_Throws409Conflict()
    {
        var user = User.Create(
            EmailAddress.Create("already-inactive@example.com"),
            "hashed-password-placeholder",
            "Already Inactive",
            SystemRole.User,
            FixedTime.AddDays(-2));
        user.Deactivate(FixedTime.AddDays(-1));

        var repo = Substitute.For<IUserRepository>();
        repo.FindByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        var statusReader = Substitute.For<IUserStatusReader>();
        var refreshTokens = Substitute.For<IRefreshTokenStore>();
        var uow = Substitute.For<IUnitOfWork>();

        var handler = new DeactivateManagementUserCommandHandler(
            repo, statusReader, refreshTokens, uow, new FakeTimeProvider(FixedTime));

        var ex = await Assert.ThrowsAsync<BusinessRuleViolationException>(() =>
            handler.Handle(new DeactivateManagementUserCommand(user.Id.Value, Guid.CreateVersion7()), CancellationToken.None));

        Assert.Equal(ErrorCodes.ResourceConflict, ex.ErrorCode);
        await uow.DidNotReceiveWithAnyArgs().CommitAsync(default);
    }

    [Fact]
    public async Task ActivateManagementUser_DeactivatedUser_ReactivatesAndInvalidatesCache()
    {
        var user = User.Create(
            EmailAddress.Create("inactive@example.com"),
            "hashed-password-placeholder",
            "Inactive User",
            SystemRole.User,
            FixedTime.AddDays(-2));
        user.Deactivate(FixedTime.AddDays(-1));

        var repo = Substitute.For<IUserRepository>();
        repo.FindByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        var statusReader = Substitute.For<IUserStatusReader>();
        var uow = Substitute.For<IUnitOfWork>();

        var handler = new ActivateManagementUserCommandHandler(
            repo, statusReader, uow, new FakeTimeProvider(FixedTime));

        var dto = await handler.Handle(new ActivateManagementUserCommand(user.Id.Value), CancellationToken.None);

        Assert.True(dto.IsActive);
        Assert.True(user.IsActive);
        await uow.Received(1).CommitAsync(Arg.Any<CancellationToken>());
        await statusReader.Received(1).InvalidateAsync(user.Id.Value, CancellationToken.None);
    }

    [Fact]
    public async Task ActivateManagementUser_WhenAlreadyActive_Throws409Conflict()
    {
        var user = User.Create(
            EmailAddress.Create("already-active@example.com"),
            "hashed-password-placeholder",
            "Already Active",
            SystemRole.User,
            FixedTime.AddDays(-1));

        var repo = Substitute.For<IUserRepository>();
        repo.FindByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        var statusReader = Substitute.For<IUserStatusReader>();
        var uow = Substitute.For<IUnitOfWork>();

        var handler = new ActivateManagementUserCommandHandler(
            repo, statusReader, uow, new FakeTimeProvider(FixedTime));

        var ex = await Assert.ThrowsAsync<BusinessRuleViolationException>(() =>
            handler.Handle(new ActivateManagementUserCommand(user.Id.Value), CancellationToken.None));

        Assert.Equal(ErrorCodes.ResourceConflict, ex.ErrorCode);
        await uow.DidNotReceiveWithAnyArgs().CommitAsync(default);
    }
}
