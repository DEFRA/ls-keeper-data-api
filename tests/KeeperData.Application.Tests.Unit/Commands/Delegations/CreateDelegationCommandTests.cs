using KeeperData.Application.Services.Delegations;
using FluentAssertions;
using KeeperData.Application.Commands.Delegations;
using KeeperData.Core.Documents;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Core.Clusters;
using MongoDB.Driver.Core.Connections;
using MongoDB.Driver.Core.Servers;
using Moq;
using System.Net;
using System.Reflection;

namespace KeeperData.Application.Tests.Unit.Commands.Delegations;

public class CreateDelegationCommandTests
{
    private const string AccountId = "account-id";
    private const string BusinessId = "C1000001";
    private const string Email = "Tom.Brown@example.com";
    private const string Cph = "12/345/0001";

    private readonly CancellationToken _token = CancellationToken.None;
    private readonly Mock<IDelegationsRepository> _delegations = new();
    private readonly Mock<IUserAccountsRepository> _userAccounts = new();
    private readonly Mock<IGenericRepository<AppointmentRejectionDocument>> _rejections = new();
    private readonly List<DelegationDocument> _keeperAdministrators = [];
    private readonly CreateDelegationCommandHandler _sut;
    private DelegationDocument? _added;
    private AppointmentRejectionDocument? _rejected;

    private readonly UserAccountDocument _delegator = new()
    {
        Id = AccountId,
        Email = "jane@example.com",
        DisplayName = "Jane Farmer",
        CphAssociations =
        [
            Association(Cph, "holder", BusinessId),
            Association("12/345/0002", "owner", BusinessId),
            Association("55/666/0001", "holder", "C2000002")
        ]
    };

    public CreateDelegationCommandTests()
    {
        _userAccounts.Setup(x => x.GetByIdAsync(AccountId, _token)).ReturnsAsync(_delegator);
        _delegations
            .Setup(x => x.AddAsync(It.IsAny<DelegationDocument>(), _token))
            .Callback<DelegationDocument, CancellationToken>((d, _) => _added = d)
            .Returns(Task.CompletedTask);

        _delegations.Setup(x => x.TryExpireAsync(It.IsAny<DelegationDocument>(), It.IsAny<DateTime>(), _token)).ReturnsAsync(true);

        _delegations
            .Setup(x => x.FindActiveAsync(It.IsAny<string>(), BusinessId, "keeper-administrator", _token))
            .ReturnsAsync((string accountId, string _, string _, CancellationToken _) =>
                _keeperAdministrators.Where(x => x.DelegateAccountId == accountId).ToList());
        _delegations
            .Setup(x => x.FindActiveAsync(It.IsAny<string>(), It.Is<string>(b => b != BusinessId), It.IsAny<string>(), _token))
            .ReturnsAsync([]);
        _rejections
            .Setup(x => x.AddAsync(It.IsAny<AppointmentRejectionDocument>(), _token))
            .Callback<AppointmentRejectionDocument, CancellationToken>((d, _) => _rejected = d)
            .Returns(Task.CompletedTask);

        _sut = new CreateDelegationCommandHandler(
            _delegations.Object,
            _userAccounts.Object,
            new AppointmentService(_delegations.Object, _rejections.Object));
    }

    [Fact]
    public async Task GivenACphHolder_WhenInviting_ThenAPendingDelegationIsCreatedWithAnAuditEntry()
    {
        var result = await _sut.Handle(Command() with { CphNumbers = [Cph, Cph] }, _token);

        result.Status.Should().Be("invited");
        result.Role.Should().Be("delegate");
        result.DelegateEmail.Should().Be("tom.brown@example.com");
        result.CphNumbers.Should().Equal(Cph);
        result.InvitationExpiresDate.Should().Be(result.CreatedDate.AddDays(7));

        _added!.LiveKey.Should().Be("C1000001|tom.brown@example.com");
        var entry = _added.AuditTrail.Should().ContainSingle().Subject;
        entry.Action.Should().Be("invitation-created");
        entry.ActorAccountId.Should().Be(AccountId);
        entry.ActorName.Should().Be("Jane Farmer");
        entry.RecipientEmail.Should().Be("tom.brown@example.com");
        entry.BusinessId.Should().Be(BusinessId);
        entry.Role.Should().Be("delegate");
        entry.CphNumbers.Should().Equal(Cph);
        entry.Outcome.Should().Be("invited");
        entry.Date.Should().Be(result.CreatedDate);
    }

    [Theory]
    [InlineData("12/345/0002")] // owner, not holder
    [InlineData("55/666/0001")] // holder for another business
    [InlineData("99/999/9999")] // not associated
    public async Task GivenAHoldingTheyDoNotHoldForTheBusiness_WhenInviting_ThenItIsForbidden(string cph)
    {
        var act = () => _sut.Handle(Command() with { CphNumbers = [Cph, cph] }, _token);

        await act.Should().ThrowAsync<ForbiddenException>();
        _added.Should().BeNull();
    }

    [Fact]
    public async Task GivenAnUnknownDelegator_WhenInviting_ThenItIsForbidden()
    {
        var act = () => _sut.Handle(Command() with { DelegatorAccountId = "unknown" }, _token);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task GivenADeletedDelegator_WhenInviting_ThenItIsForbidden()
    {
        _delegator.Deleted = true;

        var act = () => _sut.Handle(Command(), _token);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task GivenTheirOwnEmail_WhenInviting_ThenItIsRejected()
    {
        var act = () => _sut.Handle(Command() with { DelegateEmail = "JANE@example.com" }, _token);

        (await act.Should().ThrowAsync<DomainException>()).WithMessage("You cannot appoint yourself.");
        _added.Should().BeNull();
        _rejected!.Reason.Should().Be("self");
        _rejected.Outcome.Should().Be("rejected");
        _rejected.ActorAccountId.Should().Be(AccountId);
        _rejected.RecipientEmail.Should().Be("jane@example.com");
    }

    [Theory]
    [InlineData("invited", 1)]
    [InlineData("active", -1)]
    public async Task GivenALiveDelegation_WhenInvitingAgain_ThenItConflicts(string status, int expiresInDays)
    {
        SetupExisting(status, expiresInDays);

        var act = () => _sut.Handle(Command(), _token);

        await act.Should().ThrowAsync<ConflictException>();
        _added.Should().BeNull();
        _rejected.Should().BeEquivalentTo(new
        {
            ActorAccountId = AccountId,
            ActorName = "Jane Farmer",
            RecipientName = "Tom Brown",
            RecipientEmail = "tom.brown@example.com",
            BusinessId,
            Role = "delegate",
            CphNumbers = new[] { Cph },
            Reason = "existing",
            Outcome = "rejected"
        });
    }

    [Fact]
    public async Task GivenACphHolder_WhenAppointingAKeeperAdministrator_ThenTheInvitationIsForThatRole()
    {
        var result = await _sut.Handle(Command() with { Role = "keeper-administrator" }, _token);

        result.Role.Should().Be("keeper-administrator");
        _added!.AuditTrail.Should().ContainSingle().Which.Role.Should().Be("keeper-administrator");
    }

    [Fact]
    public async Task GivenAnActiveKeeperAdministrator_WhenInvitingOnTheirHoldings_ThenTheInvitationIsCreated()
    {
        _delegator.CphAssociations = [];
        KeeperAdministrator("active", "12/345/0007");

        var result = await _sut.Handle(Command() with { CphNumbers = ["12/345/0007"], Role = "keeper-administrator" }, _token);

        result.Status.Should().Be("invited");
        _added!.DelegatorAccountId.Should().Be(AccountId);
    }

    [Fact]
    public async Task GivenAKeeperAdministrator_WhenInvitingOnAHoldingTheyWereNotGiven_ThenItIsForbidden()
    {
        _delegator.CphAssociations = [];
        KeeperAdministrator("active", "12/345/0007");

        var act = () => _sut.Handle(Command() with { CphNumbers = ["12/345/0007", "12/345/0008"] }, _token);

        await act.Should().ThrowAsync<ForbiddenException>();
        _added.Should().BeNull();
    }

    [Fact]
    public async Task GivenADelegate_WhenInviting_ThenItIsForbidden()
    {
        // Only active keeper administrator appointments are looked up: a delegate administers nothing.
        _delegator.CphAssociations = [];

        var act = () => _sut.Handle(Command() with { CphNumbers = ["12/345/0007"] }, _token);

        await act.Should().ThrowAsync<ForbiddenException>();
        _rejected.Should().BeNull();
    }

    [Fact]
    public async Task GivenAnExpiredInvitation_WhenInvitingAgain_ThenTheOldOneIsClosedAndANewOneCreated()
    {
        var existing = SetupExisting("invited", -1);

        await _sut.Handle(Command(), _token);

        existing.Status.Should().Be("expired");
        existing.LiveKey.Should().BeNull();
        existing.AuditTrail.Should().ContainSingle(e => e.Action == "invitation-expired" && e.Outcome == "expired");
        _delegations.Verify(x => x.TryExpireAsync(existing, It.IsAny<DateTime>(), _token), Times.Once);
        _added.Should().NotBeNull();
    }

    [Fact]
    public async Task GivenAnotherInvitationIsSavedFirst_WhenInviting_ThenItConflicts()
    {
        SetupAddFailure(ServerErrorCategory.DuplicateKey);

        var act = () => _sut.Handle(Command(), _token);

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task GivenAnyOtherWriteFailure_WhenInviting_ThenItIsNotReportedAsAConflict()
    {
        SetupAddFailure(ServerErrorCategory.Uncategorized);

        var act = () => _sut.Handle(Command(), _token);

        await act.Should().ThrowAsync<MongoWriteException>();
    }

    [Fact]
    public void GivenAValidCommand_ThenItPassesValidation() =>
        new CreateDelegationCommandValidator().Validate(Command()).IsValid.Should().BeTrue();

    public static TheoryData<CreateDelegationCommand> InvalidCommands =>
    [
        Command() with { DelegatorAccountId = "" },
        Command() with { BusinessId = "" },
        Command() with { DelegateName = "" },
        Command() with { DelegateEmail = "not-an-email" },
        Command() with { CphNumbers = [] },
        Command() with { CphNumbers = ["123"] },
        Command() with { Role = "cph-holder" },
        Command() with { Role = "" }
    ];

    [Theory]
    [MemberData(nameof(InvalidCommands))]
    public void GivenAnInvalidCommand_ThenItFailsValidation(CreateDelegationCommand command) =>
        new CreateDelegationCommandValidator().Validate(command).IsValid.Should().BeFalse();

    private static CreateDelegationCommand Command() => new(AccountId, BusinessId, "Tom Brown", Email, [Cph]);

    private void KeeperAdministrator(string status, params string[] cphNumbers) =>
        _keeperAdministrators.Add(new DelegationDocument
        {
            Id = Guid.NewGuid().ToString(),
            BusinessId = BusinessId,
            DelegatorAccountId = "someone-else",
            DelegateName = "Jane Farmer",
            DelegateEmail = "jane@example.com",
            DelegateAccountId = AccountId,
            Role = "keeper-administrator",
            Status = status,
            CphNumbers = [.. cphNumbers]
        });

    private static CphAssociationDocument Association(string cph, string role, string partyId) =>
        new() { IdentifierId = cph, CphNumber = cph, Role = role, PartyId = partyId };

    private void SetupAddFailure(ServerErrorCategory category)
    {
        // The driver has no public way to make a WriteError.
        var error = (WriteError)Activator.CreateInstance(
            typeof(WriteError),
            BindingFlags.Instance | BindingFlags.NonPublic,
            null,
            [category, 1, "write failed", new BsonDocument()],
            null)!;
        var connection = new ConnectionId(new ServerId(new ClusterId(), new DnsEndPoint("localhost", 27017)));

        _delegations
            .Setup(x => x.AddAsync(It.IsAny<DelegationDocument>(), _token))
            .ThrowsAsync(new MongoWriteException(connection, error, null, null));
    }

    private DelegationDocument SetupExisting(string status, int expiresInDays)
    {
        var existing = new DelegationDocument
        {
            Id = "existing",
            BusinessId = BusinessId,
            DelegatorAccountId = AccountId,
            DelegateName = "Tom Brown",
            DelegateEmail = "tom.brown@example.com",
            Role = "delegate",
            Status = status,
            LiveKey = "live",
            InvitationExpiresDate = DateTime.UtcNow.AddDays(expiresInDays)
        };
        _delegations.Setup(x => x.FindLiveAsync(BusinessId, Email, _token)).ReturnsAsync(existing);
        return existing;
    }
}