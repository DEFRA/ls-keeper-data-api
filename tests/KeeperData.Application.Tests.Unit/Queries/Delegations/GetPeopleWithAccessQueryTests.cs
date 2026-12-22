using KeeperData.Application.Services.Delegations;
using FluentAssertions;
using KeeperData.Application.Queries.Delegations;
using KeeperData.Core.Documents;
using KeeperData.Core.DTOs;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;
using Moq;
using System.Linq.Expressions;

namespace KeeperData.Application.Tests.Unit.Queries.Delegations;

public class GetPeopleWithAccessQueryTests
{
    private const string AccountId = "account-id";
    private const string BusinessId = "C1000001";

    private static readonly DateTime JaneSignedIn = new(2026, 12, 9, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime TomSignedIn = new(2026, 12, 1, 9, 30, 0, DateTimeKind.Utc);

    private readonly Mock<IDelegationsRepository> _delegations = new();
    private readonly Mock<IUserAccountsRepository> _userAccounts = new();
    private readonly GetPeopleWithAccessQueryHandler _sut;

    private readonly UserAccountDocument _jane = new()
    {
        Id = AccountId,
        Email = "jane@example.com",
        DisplayName = "Jane Farmer",
        AssociationsRefreshedDate = JaneSignedIn,
        CphAssociations =
        [
            Association("holder", BusinessId, "12/345/0002"),
            Association("HOLDER", BusinessId, "12/345/0001"),
            Association("owner", "C2000002", "99/999/0001")
        ]
    };

    private readonly List<UserAccountDocument> _accounts;
    private readonly List<DelegationDocument> _stored = [];

    public GetPeopleWithAccessQueryTests()
    {
        _accounts = [_jane];

        _userAccounts
            .Setup(x => x.GetByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => _accounts.Find(x => x.Id == id)!);
        _userAccounts
            .Setup(x => x.FindAsync(It.IsAny<Expression<Func<UserAccountDocument, bool>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Expression<Func<UserAccountDocument, bool>> predicate, CancellationToken _) =>
                _accounts.Where(predicate.Compile()).ToList());
        _userAccounts
            .Setup(x => x.FindByEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string email, CancellationToken _) =>
                _accounts.Find(x => !x.Deleted && string.Equals(x.Email, email, StringComparison.OrdinalIgnoreCase)));
        _delegations
            .Setup(x => x.FindAsync(It.IsAny<Expression<Func<DelegationDocument, bool>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Expression<Func<DelegationDocument, bool>> predicate, CancellationToken _) =>
                _stored.Where(predicate.Compile()).ToList());

        _delegations
            .Setup(x => x.FindActiveAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string accountId, string businessId, CancellationToken _) =>
                _stored.Where(x => x.DelegateAccountId == accountId && x.BusinessId == businessId && x.Status == "active").ToList());

        _sut = new GetPeopleWithAccessQueryHandler(
            _delegations.Object,
            _userAccounts.Object,
            new AppointmentService(_delegations.Object, Mock.Of<IGenericRepository<AppointmentRejectionDocument>>()));
    }

    [Fact]
    public async Task GivenOnlyTheCaller_WhenListing_ThenTheyAreTheOnlyPersonListed()
    {
        var person = (await Handle()).Should().ContainSingle().Subject;

        person.Name.Should().Be("Jane Farmer");
        person.Email.Should().Be("jane@example.com");
        person.Role.Should().Be("cph-holder");
        person.Status.Should().Be("active");
        person.CphNumbers.Should().Equal("12/345/0001", "12/345/0002");
        person.LastSignInDate.Should().Be(JaneSignedIn);
        person.DelegationId.Should().BeNull();
        person.InvitationSentDate.Should().BeNull();
    }

    [Fact]
    public async Task GivenAnotherCphHolder_WhenListing_ThenTheyAreListedWithTheirHoldingsForThisBusinessOnly()
    {
        _accounts.Add(Account("bob", "Bob", "Holder", Association("holder", BusinessId, "12/345/0003"), Association("holder", "C2000002", "99/999/0002")));

        var bob = (await Handle()).Single(x => x.Email == "bob@example.com");

        bob.Name.Should().Be("Bob Holder");
        bob.Role.Should().Be("cph-holder");
        bob.CphNumbers.Should().Equal("12/345/0003");
    }

    [Fact]
    public async Task GivenAccountsWhichAreNotCphHolders_WhenListing_ThenTheyAreLeftOut()
    {
        _accounts.Add(Account("owner", null, null, Association("owner", BusinessId, "12/345/0001")));
        _accounts.Add(Account("deleted", null, null, Association("holder", BusinessId, "12/345/0001")));
        _accounts[^1].Deleted = true;

        (await Handle()).Select(x => x.Email).Should().Equal("jane@example.com");
    }

    [Fact]
    public async Task GivenAnAccountWithNoName_WhenListing_ThenTheirEmailIsTheirName()
    {
        _accounts.Add(Account("nameless", null, null, Association("holder", BusinessId, "12/345/0001")));

        (await Handle()).Single(x => x.Email == "nameless@example.com").Name.Should().Be("nameless@example.com");
    }

    [Fact]
    public async Task GivenDelegates_WhenListing_ThenCphHoldersComeFirstThenEveryoneByName()
    {
        _accounts.Add(Account("zed", "Zed", "Holder", Association("holder", BusinessId, "12/345/0001")));
        Stored(Delegation("tom", DelegationStatuses.Invited, 1), Delegation("Ann", DelegationStatuses.Invited, 1));

        (await Handle()).Select(x => x.Name).Should().Equal("Jane Farmer", "Zed Holder", "Ann", "tom");
    }

    [Fact]
    public async Task GivenAnInvitation_WhenListing_ThenItCarriesTheInvitationDetailsButNoSignIn()
    {
        // Tom has signed in for another business, which says nothing about this invitation.
        var tomAccount = Account("tom", "Tom", "Brown");
        tomAccount.AssociationsRefreshedDate = TomSignedIn;
        _accounts.Add(tomAccount);
        var delegation = Delegation("tom", DelegationStatuses.Invited, 2);
        Stored(delegation);

        var tom = (await Handle()).Single(x => x.Role == "delegate");

        tom.Status.Should().Be("invited");
        tom.DelegationId.Should().Be(delegation.Id);
        tom.InvitedBy.Should().Be("Jane Farmer");
        tom.InvitationSentDate.Should().Be(delegation.CreatedDate);
        tom.InvitationExpiresDate.Should().Be(delegation.InvitationExpiresDate);
        tom.LastSignInDate.Should().BeNull();
    }

    [Fact]
    public async Task GivenAnActiveDelegateWhoHasSignedIn_WhenListing_ThenTheirLastSignInIsGiven()
    {
        var tomAccount = Account("TOM", "Tom", "Brown");
        tomAccount.AssociationsRefreshedDate = TomSignedIn;
        _accounts.Add(tomAccount);
        Stored(Delegation("tom", DelegationStatuses.Active, 20));

        var tom = (await Handle()).Single(x => x.Role == "delegate");

        tom.Status.Should().Be("active");
        tom.LastSignInDate.Should().Be(TomSignedIn);
    }

    [Fact]
    public async Task GivenAnActiveDelegateWithNoAccount_WhenListing_ThenTheyHaveNoSignIn()
    {
        Stored(Delegation("tom", DelegationStatuses.Active, 20));

        (await Handle()).Single(x => x.Role == "delegate").LastSignInDate.Should().BeNull();
    }

    [Fact]
    public async Task GivenALapsedInvitationAndARepeatInvitation_WhenListing_ThenEachPersonIsListedOnceByTheirLatest()
    {
        Stored(Delegation("tom", DelegationStatuses.Invited, 9), Delegation("tom", DelegationStatuses.Invited, 1), Delegation("ann", DelegationStatuses.Invited, 8));

        var delegates = (await Handle()).Where(x => x.Role == "delegate").ToList();

        delegates.Select(x => (x.Name, x.Status)).Should().Equal(("ann", "expired"), ("tom", "invited"));
    }

    [Theory]
    [InlineData("withdrawn")]
    [InlineData("revoked")]
    public async Task GivenAnEndedDelegation_WhenListing_ThenItIsLeftOut(string status)
    {
        Stored(Delegation("tom", status, 3));

        (await Handle()).Should().NotContain(x => x.Role == "delegate");
    }

    [Fact]
    public async Task GivenAWithdrawnLatestInvitation_WhenListing_ThenAnOlderInvitationDoesNotReappear()
    {
        Stored(Delegation("tom", DelegationStatuses.Invited, 3), Delegation("tom", DelegationStatuses.Withdrawn, 1));
        (await Handle()).Should().NotContain(x => x.Role == "delegate");
    }

    [Fact]
    public async Task GivenAnotherBusinessesDelegation_WhenListing_ThenItIsLeftOut()
    {
        Stored(Delegation("tom", DelegationStatuses.Invited, 1, "C2000002"));

        (await Handle()).Should().ContainSingle();
    }

    [Theory]
    [InlineData(AccountId, "C2000002")] // owner, not holder
    [InlineData(AccountId, "C3000003")] // not associated
    [InlineData("unknown", BusinessId)]
    public async Task GivenSomeoneNotTheCphHolder_WhenListing_ThenItIsForbidden(string accountId, string businessId)
    {
        await RefusedAsync(new GetPeopleWithAccessQuery(accountId, businessId));
    }

    [Fact]
    public async Task GivenAnActiveKeeperAdministrator_WhenListing_ThenTheyCanSeeEveryoneInRoleOrder()
    {
        var sam = Account("Sam", "Sam", "Admin");
        _accounts.Add(sam);
        Stored(
            Delegation("Ann", DelegationStatuses.Active, 1),
            Appointed(Delegation("Sam", DelegationStatuses.Active, 2), DelegationRoles.KeeperAdministrator, sam.Id));

        var people = await _sut.Handle(new GetPeopleWithAccessQuery(sam.Id, BusinessId), CancellationToken.None);

        people.Select(x => (x.Name, x.Role)).Should().Equal(
            ("Jane Farmer", "cph-holder"),
            ("Sam", "keeper-administrator"),
            ("Ann", "delegate"));
    }

    [Theory]
    [InlineData(DelegationStatuses.Invited, DelegationRoles.KeeperAdministrator)]
    [InlineData(DelegationStatuses.Active, DelegationRoles.Delegate)]
    public async Task GivenSomeoneWhoIsNotAnActiveKeeperAdministrator_WhenListing_ThenItIsForbidden(string status, string role)
    {
        var sam = Account("Sam", "Sam", "Admin");
        _accounts.Add(sam);
        Stored(Appointed(Delegation("Sam", status, 2), role, sam.Id));

        await RefusedAsync(new GetPeopleWithAccessQuery(sam.Id, BusinessId));
    }

    [Fact]
    public async Task GivenADeletedAccount_WhenListing_ThenItIsForbidden()
    {
        _jane.Deleted = true;

        await RefusedAsync(new GetPeopleWithAccessQuery(AccountId, BusinessId));
    }

    [Theory]
    [InlineData(AccountId, BusinessId, true)]
    [InlineData("", BusinessId, false)]
    [InlineData(AccountId, "", false)]
    public void Validator_RequiresBothIds(string accountId, string businessId, bool valid)
    {
        new GetPeopleWithAccessQueryValidator().Validate(new GetPeopleWithAccessQuery(accountId, businessId)).IsValid.Should().Be(valid);
    }

    private async Task RefusedAsync(GetPeopleWithAccessQuery query)
    {
        var act = () => _sut.Handle(query, CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
        _delegations.Verify(
            x => x.FindAsync(It.IsAny<Expression<Func<DelegationDocument, bool>>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private Task<List<PersonWithAccessDto>> Handle() =>
        _sut.Handle(new GetPeopleWithAccessQuery(AccountId, BusinessId), CancellationToken.None);

    private void Stored(params DelegationDocument[] documents) => _stored.AddRange(documents);

    private static UserAccountDocument Account(string name, string? firstName, string? lastName, params CphAssociationDocument[] associations) => new()
    {
        Id = $"{name}-id",
        Email = $"{name.ToLowerInvariant()}@example.com",
        FirstName = firstName,
        LastName = lastName,
        CphAssociations = [.. associations]
    };

    private static DelegationDocument Delegation(string name, string status, int daysAgo, string businessId = BusinessId) => new()
    {
        Id = Guid.NewGuid().ToString(),
        BusinessId = businessId,
        DelegatorAccountId = AccountId,
        DelegateName = name,
        DelegateEmail = $"{name.ToLowerInvariant()}@example.com",
        Role = DelegationRoles.Delegate,
        CphNumbers = ["12/345/0001"],
        Status = status,
        CreatedDate = DateTime.UtcNow.AddDays(-daysAgo),
        InvitationExpiresDate = DateTime.UtcNow.AddDays(7 - daysAgo),
        AuditTrail =
        [
            new DelegationAuditEntry
            {
                Action = DelegationAuditActions.InvitationCreated,
                ActorName = "Jane Farmer",
                RecipientEmail = $"{name}@example.com",
                BusinessId = businessId,
                Role = DelegationRoles.Delegate,
                Outcome = DelegationStatuses.Invited
            }
        ]
    };

    private static DelegationDocument Appointed(DelegationDocument delegation, string role, string accountId)
    {
        delegation.Role = role;
        delegation.DelegateAccountId = accountId;
        return delegation;
    }

    private static CphAssociationDocument Association(string role, string partyId, string cphNumber) =>
        new() { IdentifierId = Guid.NewGuid().ToString(), CphNumber = cphNumber, Role = role, PartyId = partyId };
}