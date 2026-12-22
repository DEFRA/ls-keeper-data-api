using KeeperData.Application.Services.Delegations;
using FluentAssertions;
using KeeperData.Application.Queries.Delegations;
using KeeperData.Core.Documents;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;
using Moq;
using System.Linq.Expressions;

namespace KeeperData.Application.Tests.Unit.Queries.Delegations;

public class GetDelegationsQueryTests
{
    private const string AccountId = "account-id";
    private const string BusinessId = "C1000001";

    private readonly Mock<IDelegationsRepository> _delegations = new();
    private readonly Mock<IUserAccountsRepository> _userAccounts = new();
    private readonly GetDelegationsQueryHandler _sut;

    private readonly UserAccountDocument _account = new()
    {
        Id = AccountId,
        Email = "jane@example.com",
        CphAssociations =
        [
            Association("holder", BusinessId),
            Association("owner", "C2000002")
        ]
    };

    public GetDelegationsQueryTests()
    {
        _userAccounts.Setup(x => x.GetByIdAsync(AccountId, It.IsAny<CancellationToken>())).ReturnsAsync(_account);
        _delegations
            .Setup(x => x.FindActiveAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _sut = new GetDelegationsQueryHandler(
            _delegations.Object,
            _userAccounts.Object,
            new AppointmentService(_delegations.Object, Mock.Of<IGenericRepository<AppointmentRejectionDocument>>()));
    }

    [Fact]
    public async Task GivenACphHolder_WhenListing_ThenOnlyTheirBusinessIsReturnedInNameOrder()
    {
        Stored(Delegation("Tom", 1), Delegation("ann", 1), Delegation("Other", 1, "C2000002"));

        var result = await Handle();

        result.Select(x => x.DelegateName).Should().Equal("ann", "Tom");
        result.Should().AllSatisfy(x => x.Status.Should().Be("invited"));
        result.Should().AllSatisfy(x => x.InvitedBy.Should().Be("Jane Farmer"));
    }

    [Fact]
    public async Task GivenALapsedInvitation_WhenListing_ThenItShowsAsExpired()
    {
        Stored(Delegation("Tom", 8));

        (await Handle()).Should().ContainSingle().Which.Status.Should().Be("expired");
    }

    [Fact]
    public async Task GivenAPersonInvitedAgain_WhenListing_ThenOnlyTheLatestIsReturned()
    {
        Stored(Delegation("Tom", 8), Delegation("Tom", 1));

        (await Handle()).Should().ContainSingle().Which.Status.Should().Be("invited");
    }

    [Theory]
    [InlineData(AccountId, "C2000002")] // owner, not holder
    [InlineData(AccountId, "C3000003")] // not associated
    [InlineData("unknown", BusinessId)]
    public async Task GivenSomeoneNotTheCphHolder_WhenListing_ThenItIsForbidden(string accountId, string businessId)
    {
        await RefusedAsync(new GetDelegationsQuery(accountId, businessId));
    }

    [Fact]
    public async Task GivenADeletedAccount_WhenListing_ThenItIsForbidden()
    {
        _account.Deleted = true;

        await RefusedAsync(new GetDelegationsQuery(AccountId, BusinessId));
    }

    [Theory]
    [InlineData(AccountId, BusinessId, true)]
    [InlineData("", BusinessId, false)]
    [InlineData(AccountId, "", false)]
    public void Validator_RequiresBothIds(string accountId, string businessId, bool valid)
    {
        new GetDelegationsQueryValidator().Validate(new GetDelegationsQuery(accountId, businessId)).IsValid.Should().Be(valid);
    }

    private async Task RefusedAsync(GetDelegationsQuery query)
    {
        var act = () => _sut.Handle(query, CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenException>();
        _delegations.Verify(
            x => x.FindAsync(It.IsAny<Expression<Func<DelegationDocument, bool>>>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private Task<List<KeeperData.Core.DTOs.DelegationDto>> Handle() =>
        _sut.Handle(new GetDelegationsQuery(AccountId, BusinessId), CancellationToken.None);

    private void Stored(params DelegationDocument[] documents) =>
        _delegations
            .Setup(x => x.FindAsync(It.IsAny<Expression<Func<DelegationDocument, bool>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Expression<Func<DelegationDocument, bool>> predicate, CancellationToken _) =>
                documents.Where(predicate.Compile()).ToList());

    private static DelegationDocument Delegation(string name, int daysAgo, string businessId = BusinessId) => new()
    {
        Id = Guid.NewGuid().ToString(),
        BusinessId = businessId,
        DelegatorAccountId = AccountId,
        DelegateName = name,
        DelegateEmail = $"{name.ToLowerInvariant()}@example.com",
        Role = DelegationRoles.Delegate,
        Status = DelegationStatuses.Invited,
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

    private static CphAssociationDocument Association(string role, string partyId) => new() { IdentifierId = "1", CphNumber = "12/345/0001", Role = role, PartyId = partyId };
}