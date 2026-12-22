using FluentAssertions;
using KeeperData.Application.Commands.Delegations;
using KeeperData.Application.Services.Delegations;
using KeeperData.Core.Documents;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;
using Moq;

namespace KeeperData.Application.Tests.Unit.Commands.Delegations;

public class ChangeDelegationRoleCommandTests
{
    private const string AccountId = "account-id";
    private const string BusinessId = "C1000001";
    private const string DelegationId = "delegation-id";
    private const string First = "12/345/0001";
    private const string Second = "12/345/0002";
    private const string Third = "12/345/0003";

    private readonly CancellationToken _token = CancellationToken.None;
    private readonly Mock<IDelegationsRepository> _delegations = new();
    private readonly Mock<IUserAccountsRepository> _userAccounts = new();
    private readonly List<DelegationDocument> _actorDelegations = [];
    private readonly ChangeDelegationRoleCommandHandler _sut;
    private (string Role, List<string>? Some, DelegationAuditEntry Audit)? _written;

    private readonly UserAccountDocument _actor = new()
    {
        Id = AccountId,
        Email = "jane@example.com",
        DisplayName = "Jane Farmer",
        CphAssociations = [Holds(First), Holds(Second)]
    };

    private readonly DelegationDocument _delegation = Delegation(DelegationId, "tom-account", "delegate", First, Second, Third);

    public ChangeDelegationRoleCommandTests()
    {
        _userAccounts.Setup(x => x.GetByIdAsync(AccountId, _token)).ReturnsAsync(_actor);
        _delegations.Setup(x => x.GetByIdAsync(DelegationId, _token)).ReturnsAsync(_delegation);
        _delegations.Setup(x => x.FindActiveAsync(AccountId, BusinessId, _token)).ReturnsAsync(() => [.. _actorDelegations]);
        _delegations
            .Setup(x => x.TryChangeRolesAsync(_delegation, It.IsAny<string>(), It.IsAny<List<string>?>(), It.IsAny<DelegationAuditEntry>(), _token))
            .Callback<DelegationDocument, string, List<string>?, DelegationAuditEntry, CancellationToken>((_, role, some, audit, _) => _written = (role, some, audit))
            .ReturnsAsync(true);

        _sut = new ChangeDelegationRoleCommandHandler(
            _delegations.Object,
            _userAccounts.Object,
            new AppointmentService(_delegations.Object, Mock.Of<IGenericRepository<AppointmentRejectionDocument>>()));
    }

    [Fact]
    public async Task GivenACphHolder_WhenPromotingOnOneHolding_ThenTheOthersAreUnaffectedAndItIsAudited()
    {
        var result = await _sut.Handle(Command(First), _token);

        result.Role.Should().Be("delegate");
        result.CphNumbers.Should().Equal(First, Second, Third);
        result.KeeperAdministratorCphNumbers.Should().Equal(First);
        _written!.Value.Role.Should().Be("delegate");
        _written.Value.Some.Should().Equal(First);
        _written.Value.Audit.Should().BeEquivalentTo(new
        {
            Action = "promoted-to-keeper-administrator",
            ActorAccountId = AccountId,
            ActorName = "Jane Farmer",
            RecipientEmail = "tom@example.com",
            BusinessId,
            Role = "keeper-administrator",
            CphNumbers = new[] { First },
            Outcome = "active"
        });
        _written.Value.Audit.Date.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task GivenAPartlyPromotedDelegate_WhenPromotingAgain_ThenOnlyTheNewHoldingIsAudited()
    {
        _delegation.KeeperAdministratorCphNumbers = [First];

        var result = await _sut.Handle(Command(First, Second, Second), _token);

        result.KeeperAdministratorCphNumbers.Should().Equal(First, Second);
        _written!.Value.Audit.CphNumbers.Should().Equal(Second);
    }

    [Fact]
    public async Task GivenEveryHolding_WhenPromoting_ThenTheRoleItselfChanges()
    {
        _delegation.CphNumbers = [First, Second];

        var result = await _sut.Handle(Command(First, Second), _token);

        result.Role.Should().Be("keeper-administrator");
        result.KeeperAdministratorCphNumbers.Should().Equal(First, Second);
        _written!.Value.Role.Should().Be("keeper-administrator");
        _written.Value.Some.Should().BeNull();
    }

    [Theory]
    [InlineData("delegate")]
    [InlineData("keeper-administrator")]
    public async Task GivenTheyAlreadyAdministerIt_WhenPromoting_ThenNothingIsWritten(string role)
    {
        _delegation.Role = role;
        _delegation.KeeperAdministratorCphNumbers = role == "delegate" ? [First] : null;

        (await _sut.Handle(Command(First), _token)).KeeperAdministratorCphNumbers.Should().Contain(First);

        _written.Should().BeNull();
    }

    [Fact]
    public async Task GivenAKeeperAdministratorOnEveryHolding_WhenDemotingOnOne_ThenTheyKeepTheRestAndItIsAudited()
    {
        _delegation.Role = "keeper-administrator";

        var result = await _sut.Handle(Demote(First), _token);

        result.Role.Should().Be("delegate");
        result.CphNumbers.Should().Equal(First, Second, Third);
        result.KeeperAdministratorCphNumbers.Should().Equal(Second, Third);
        _written!.Value.Role.Should().Be("delegate");
        _written.Value.Some.Should().Equal(Second, Third);
        _written.Value.Audit.Should().BeEquivalentTo(new
        {
            Action = "demoted-to-delegate",
            ActorAccountId = AccountId,
            ActorName = "Jane Farmer",
            RecipientEmail = "tom@example.com",
            BusinessId,
            Role = "delegate",
            CphNumbers = new[] { First },
            Outcome = "active"
        });
    }

    [Theory]
    [InlineData("delegate")]
    [InlineData("keeper-administrator")]
    public async Task GivenTheLastHoldingTheyAdminister_WhenDemoting_ThenTheyAreOnlyADelegate(string role)
    {
        _delegation.Role = role;
        _delegation.CphNumbers = role == "delegate" ? [First, Second] : [First];
        _delegation.KeeperAdministratorCphNumbers = role == "delegate" ? [First] : null;

        var result = await _sut.Handle(Demote(First), _token);

        result.Role.Should().Be("delegate");
        result.CphNumbers.Should().Contain(First);
        result.KeeperAdministratorCphNumbers.Should().BeEmpty();
        _written!.Value.Some.Should().BeNull();
    }

    [Fact]
    public async Task GivenTheyAreAlreadyADelegate_WhenDemoting_ThenNothingIsWritten()
    {
        (await _sut.Handle(Demote(First), _token)).Role.Should().Be("delegate");

        _written.Should().BeNull();
    }

    [Fact]
    public async Task GivenAnActorWhoDoesNotAdministerIt_WhenDemoting_ThenItIsForbidden()
    {
        _delegation.Role = "keeper-administrator";

        await Refused<ForbiddenException>(Demote(Third));
    }

    [Fact]
    public async Task GivenTheirOwnDelegation_WhenDemoting_ThenItIsRefused()
    {
        _delegation.Role = "keeper-administrator";
        _delegation.DelegateAccountId = AccountId;

        await Refused<DomainException>(Demote(First));
    }

    [Fact]
    public async Task GivenAKeeperAdministratorOnSomeHoldings_WhenPromoting_ThenOnlyThoseAreAllowed()
    {
        _actor.CphAssociations = [];
        var own = Delegation("own", AccountId, "delegate", First, Second);
        own.KeeperAdministratorCphNumbers = [First];
        _actorDelegations.Add(own);

        (await _sut.Handle(Command(First), _token)).KeeperAdministratorCphNumbers.Should().Equal(First);

        _written = null;
        await Refused<ForbiddenException>(Command(Second));
        await Refused<ForbiddenException>(Command(First, Second));
    }

    [Fact]
    public async Task GivenADelegate_WhenPromoting_ThenItIsForbidden()
    {
        _actor.CphAssociations = [];
        _actorDelegations.Add(Delegation("own", AccountId, "delegate", First));

        await Refused<ForbiddenException>(Command(First));
    }

    [Fact]
    public async Task GivenAnUnknownActor_WhenPromoting_ThenItIsForbidden() =>
        await Refused<ForbiddenException>(Command(First) with { ActorAccountId = "unknown" });

    [Fact]
    public async Task GivenAnUnknownDelegation_WhenPromoting_ThenItIsNotFound() =>
        await Refused<NotFoundException>(Command(First) with { DelegationId = "unknown" });

    [Theory]
    [InlineData(AccountId, "other@example.com")]
    [InlineData("other", "JANE@example.com")]
    public async Task GivenTheirOwnDelegation_WhenPromoting_ThenItIsRefused(string accountId, string email)
    {
        _delegation.DelegateAccountId = accountId;
        _delegation.DelegateEmail = email;

        await Refused<DomainException>(Command(First));
    }

    [Theory]
    [InlineData("invited")]
    [InlineData("expired")]
    [InlineData("declined")]
    public async Task GivenADelegationWhichIsNotActive_WhenPromoting_ThenItConflicts(string status)
    {
        _delegation.Status = status;

        await Refused<ConflictException>(Command(First));
    }

    [Fact]
    public async Task GivenAHoldingOutsideTheDelegation_WhenPromoting_ThenItConflicts()
    {
        _delegation.CphNumbers = [First];

        await Refused<ConflictException>(Command(First, Second));
    }

    [Fact]
    public async Task GivenAChangeSinceItWasRead_WhenPromoting_ThenItConflicts()
    {
        _delegations
            .Setup(x => x.TryChangeRolesAsync(_delegation, It.IsAny<string>(), It.IsAny<List<string>?>(), It.IsAny<DelegationAuditEntry>(), _token))
            .ReturnsAsync(false);

        await Refused<ConflictException>(Command(First));
    }

    [Theory]
    [InlineData("", "a", First, "keeper-administrator")]
    [InlineData("d", "", First, "keeper-administrator")]
    [InlineData("d", "a", "not-a-cph", "keeper-administrator")]
    [InlineData("d", "a", First, "cph-holder")]
    public void GivenAnInvalidCommand_ThenItFailsValidation(string delegation, string actor, string cph, string role) =>
        new ChangeDelegationRoleCommandValidator().Validate(new ChangeDelegationRoleCommand(delegation, actor, [cph], role))
            .IsValid.Should().BeFalse();

    [Fact]
    public void GivenNoHoldings_ThenItFailsValidation() =>
        new ChangeDelegationRoleCommandValidator().Validate(Command()).IsValid.Should().BeFalse();

    [Fact]
    public void GivenAValidCommand_ThenItPassesValidation()
    {
        var validator = new ChangeDelegationRoleCommandValidator();

        validator.Validate(Command(First, Second)).IsValid.Should().BeTrue();
        validator.Validate(Demote(First)).IsValid.Should().BeTrue();
        validator.Validate(Demote(First, Second)).IsValid.Should().BeFalse("each holding is a separate change");
    }

    private async Task Refused<TException>(ChangeDelegationRoleCommand command) where TException : Exception
    {
        var act = () => _sut.Handle(command, _token);

        await act.Should().ThrowAsync<TException>();
        _written.Should().BeNull();
    }

    private static ChangeDelegationRoleCommand Command(params string[] cphNumbers) =>
        new(DelegationId, AccountId, cphNumbers, "keeper-administrator");

    private static ChangeDelegationRoleCommand Demote(params string[] cphNumbers) =>
        Command(cphNumbers) with { Role = "delegate" };

    private static CphAssociationDocument Holds(string cph) =>
        new() { IdentifierId = cph, CphNumber = cph, Role = "holder", PartyId = BusinessId };

    private static DelegationDocument Delegation(string id, string accountId, string role, params string[] cphNumbers) => new()
    {
        Id = id,
        BusinessId = BusinessId,
        DelegatorAccountId = "holder",
        DelegateName = "Tom Brown",
        DelegateEmail = id == "own" ? "jane@example.com" : "tom@example.com",
        DelegateAccountId = accountId,
        Role = role,
        Status = "active",
        CphNumbers = [.. cphNumbers]
    };
}