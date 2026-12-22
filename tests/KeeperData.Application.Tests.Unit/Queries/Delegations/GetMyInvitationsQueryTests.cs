using System.Linq.Expressions;
using FluentAssertions;
using KeeperData.Application.Queries.Delegations;
using KeeperData.Core.Documents;
using KeeperData.Core.DTOs;
using KeeperData.Core.Repositories;
using Moq;

namespace KeeperData.Application.Tests.Unit.Queries.Delegations;

public class GetMyInvitationsQueryTests
{
    private const string Cph = "12/345/0001";
    private readonly Mock<IDelegationsRepository> _delegations = new();
    private readonly Mock<IHoldingDetailRepository> _holdings = new();
    private readonly Mock<IUserAccountsRepository> _accounts = new();
    private readonly List<DelegationDocument> _stored = [];
    private readonly List<UserAccountDocument> _holders = [];

    public GetMyInvitationsQueryTests()
    {
        _holdings.Setup(x => x.GetHoldingDetailByCphAsync(Cph, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HoldingDetail(Cph, null, "Hillside Farm", null, null,
                new HoldingLocation(null, null, null, HoldingAddress.Empty, HoldingAddress.Empty),
                [new HoldingAssociation("C1", null, null, null, "Hillside Ltd", "organisation",
                    null, null, null, [], [], [], new PartyAddress(null, null, null, null, null, null, null), [])], [], []));
        _delegations.Setup(x => x.FindAsync(It.IsAny<Expression<Func<DelegationDocument, bool>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Expression<Func<DelegationDocument, bool>> filter, CancellationToken _) =>
                _stored.Where(filter.Compile()).ToList());
        _accounts.Setup(x => x.FindAsync(It.IsAny<Expression<Func<UserAccountDocument, bool>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Expression<Func<UserAccountDocument, bool>> filter, CancellationToken _) =>
                _holders.Where(filter.Compile()).ToList());
    }

    private void HolderOf(params string[] cphNumbers) => _holders.Add(new UserAccountDocument
    {
        Id = $"holder-{_holders.Count}",
        Email = $"holder{_holders.Count}@example.com",
        CphAssociations = cphNumbers.Select(cph => new CphAssociationDocument
        {
            IdentifierId = cph,
            CphNumber = cph,
            Role = "holder",
            PartyId = "C1"
        }).ToList()
    });

    private static DelegationDocument Delegation(string id, string email, string status, DateTime expires, DateTime? created = null) => new()
    {
        Id = id,
        BusinessId = "C1",
        DelegatorAccountId = "inviter",
        DelegateName = "Ivy",
        DelegateEmail = email,
        Role = "delegate",
        Status = status,
        CphNumbers = [Cph],
        InvitationExpiresDate = expires,
        CreatedDate = created ?? DateTime.UtcNow.AddDays(-1)
    };

    private Task<List<DelegationDto>> Handle(string email) =>
        new GetMyInvitationsQueryHandler(_delegations.Object, _accounts.Object, new InvitationDetailsService(_holdings.Object))
            .Handle(new GetMyInvitationsQuery(email), default);

    [Fact]
    public async Task ReturnsOnlyOpenInvitationsSentToTheVerifiedEmail()
    {
        var future = DateTime.UtcNow.AddDays(7);
        _stored.AddRange([
            Delegation("open", "ivy@example.com", DelegationStatuses.Invited, future),
            Delegation("expired", "ivy@example.com", DelegationStatuses.Invited, DateTime.UtcNow.AddMinutes(-1)),
            Delegation("active", "ivy@example.com", DelegationStatuses.Active, future),
            Delegation("declined", "ivy@example.com", DelegationStatuses.Declined, future),
            Delegation("someone-else", "other@example.com", DelegationStatuses.Invited, future)
        ]);

        var result = await Handle(" Ivy@Example.com ");

        var invitation = result.Should().ContainSingle().Subject;
        invitation.Id.Should().Be("open");
        invitation.Status.Should().Be(DelegationStatuses.Invited);
        invitation.BusinessName.Should().Be("Hillside Ltd");
        invitation.Holdings.Should().ContainSingle().Which.Should().Be(new InvitationHoldingDto(Cph, "Hillside Farm"));
    }

    [Fact]
    public async Task OldestInvitationComesFirst()
    {
        var future = DateTime.UtcNow.AddDays(7);
        _stored.AddRange([
            Delegation("newer", "ivy@example.com", DelegationStatuses.Invited, future, DateTime.UtcNow.AddHours(-1)),
            Delegation("older", "ivy@example.com", DelegationStatuses.Invited, future, DateTime.UtcNow.AddDays(-2))
        ]);

        (await Handle("ivy@example.com")).Select(x => x.Id).Should().Equal("older", "newer");
    }

    [Theory]
    [InlineData(new[] { Cph }, true)]
    [InlineData(new[] { Cph, "12/345/0002" }, false)]
    [InlineData(new string[0], false)]
    public async Task SaysWhetherTheInvitationCoversEveryHoldingOfTheBusiness(string[] held, bool all)
    {
        if (held.Length > 0) HolderOf(held);
        _stored.Add(Delegation("open", "ivy@example.com", DelegationStatuses.Invited, DateTime.UtcNow.AddDays(7)));

        (await Handle("ivy@example.com")).Should().ContainSingle().Which.CoversAllHoldings.Should().Be(all);
    }

    [Fact]
    public async Task NoInvitationsGivesAnEmptyList() =>
        (await Handle("ivy@example.com")).Should().BeEmpty();

    [Theory]
    [InlineData("ivy@example.com", true)]
    [InlineData("", false)]
    [InlineData("not-an-email", false)]
    public void RecipientEmailMustBeAnEmailAddress(string email, bool valid) =>
        new GetMyInvitationsQueryValidator().Validate(new GetMyInvitationsQuery(email)).IsValid.Should().Be(valid);
}