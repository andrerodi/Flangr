using AndRod.Flangr.Application.Behaviors;
using AndRod.Flangr.Application.Security;
using AndRod.Flangr.Domain.Security;
using Ardalis.Result;
using Mediator;
using NSubstitute;

namespace AndRod.Flangr.Application.Tests.Behaviors;

public class AuthorizationBehaviorTests
{
    [RequiresRole(Role.Engineer)]
    public sealed record EngineerPing : ICommand<Result>, ICommand<Result<int>>, ICommand<string>;

    [AnonymousAllowed]
    public sealed record OpenPing : ICommand<Result>;

    public sealed record UnmarkedPing : ICommand<Result>;

    private static readonly CurrentUser Viewer = new("v", "viewer", "Viewer", SignInMethod.Local, Role.Viewer);
    private static readonly CurrentUser Admin = new("a", "admin", "Admin", SignInMethod.Local, Role.Admin);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ICurrentUser Accessor(CurrentUser? user)
    {
        ICurrentUser accessor = Substitute.For<ICurrentUser>();
        accessor.User.Returns(user);
        return accessor;
    }

    private sealed class Counter
    {
        public int Calls { get; private set; }

        public MessageHandlerDelegate<TMessage, TResponse> Next<TMessage, TResponse>(TResponse response)
            where TMessage : notnull, IMessage =>
            (_, _) =>
            {
                Calls++;
                return new(response);
            };
    }

    [Fact]
    public async Task Handle_NoUser_ReturnsUnauthorized_AndDoesNotCallNext()
    {
        Counter counter = new();

        Result result = await new AuthorizationBehavior<EngineerPing, Result>(Accessor(null)).Handle(
            new(),
            counter.Next<EngineerPing, Result>(Result.Success()),
            Ct
        );
        Result<int> generic = await new AuthorizationBehavior<EngineerPing, Result<int>>(Accessor(null)).Handle(
            new(),
            counter.Next<EngineerPing, Result<int>>(Result.Success(1)),
            Ct
        );

        Assert.Equal(ResultStatus.Unauthorized, result.Status);
        Assert.Equal(ResultStatus.Unauthorized, generic.Status);
        Assert.Equal(0, counter.Calls);
    }

    [Fact]
    public async Task Handle_RoleTooLow_ReturnsForbidden()
    {
        Counter counter = new();

        Result result = await new AuthorizationBehavior<EngineerPing, Result>(Accessor(Viewer)).Handle(
            new(),
            counter.Next<EngineerPing, Result>(Result.Success()),
            Ct
        );
        Result<int> generic = await new AuthorizationBehavior<EngineerPing, Result<int>>(Accessor(Viewer)).Handle(
            new(),
            counter.Next<EngineerPing, Result<int>>(Result.Success(1)),
            Ct
        );

        Assert.Equal(ResultStatus.Forbidden, result.Status);
        Assert.Equal(ResultStatus.Forbidden, generic.Status);
        Assert.Equal(0, counter.Calls);
    }

    [Fact]
    public async Task Handle_RoleHighEnough_CallsNext()
    {
        Counter counter = new();

        Result result = await new AuthorizationBehavior<EngineerPing, Result>(Accessor(Admin)).Handle(
            new(),
            counter.Next<EngineerPing, Result>(Result.Success()),
            Ct
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(1, counter.Calls);
    }

    [Fact]
    public async Task Handle_SystemUser_CallsNext()
    {
        Counter counter = new();

        Result result = await new AuthorizationBehavior<EngineerPing, Result>(Accessor(CurrentUser.System)).Handle(
            new(),
            counter.Next<EngineerPing, Result>(Result.Success()),
            Ct
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(1, counter.Calls);
    }

    [Fact]
    public async Task Handle_AnonymousAllowed_CallsNextWithoutUser()
    {
        Counter counter = new();

        Result result = await new AuthorizationBehavior<OpenPing, Result>(Accessor(null)).Handle(
            new(),
            counter.Next<OpenPing, Result>(Result.Success()),
            Ct
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(1, counter.Calls);
    }

    [Fact]
    public async Task Handle_NoAttribute_ReturnsForbidden()
    {
        Counter counter = new();

        Result result = await new AuthorizationBehavior<UnmarkedPing, Result>(Accessor(Admin)).Handle(
            new(),
            counter.Next<UnmarkedPing, Result>(Result.Success()),
            Ct
        );

        Assert.Equal(ResultStatus.Forbidden, result.Status);
        Assert.Equal(0, counter.Calls);
    }

    [Fact]
    public async Task Handle_NonResultResponse_ThrowsUnauthorizedAccessException()
    {
        AuthorizationBehavior<EngineerPing, string> behavior = new(Accessor(Viewer));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
            await behavior.Handle(new(), (_, _) => new("x"), Ct)
        );
    }

    [Fact]
    public async Task Handle_SystemMethodWithLowRole_ReturnsForbidden()
    {
        Counter counter = new();
        CurrentUser fake = new("x", "x", "X", SignInMethod.System, Role.Viewer);

        Result result = await new AuthorizationBehavior<EngineerPing, Result>(Accessor(fake)).Handle(
            new(),
            counter.Next<EngineerPing, Result>(Result.Success()),
            Ct
        );

        Assert.Equal(ResultStatus.Forbidden, result.Status);
        Assert.Equal(0, counter.Calls);
    }
}
