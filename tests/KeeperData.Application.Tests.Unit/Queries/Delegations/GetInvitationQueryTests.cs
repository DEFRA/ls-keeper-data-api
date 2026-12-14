using FluentAssertions;
using KeeperData.Application.Queries.Delegations;
using KeeperData.Core.Documents;
using KeeperData.Core.DTOs;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;
using Moq;

namespace KeeperData.Application.Tests.Unit.Queries.Delegations;

public class GetInvitationQueryTests
{
    private const string Id = "39b1fb7b-e705-4670-ad8c-20ddf31dc0f3";
    private readonly Mock<IDelegationsRepository> _delegations = new();
    private readonly Mock<IHoldingDetailRepository> _holdings = new();
    private readonly DelegationDocument _invitation = new()
    {
        Id = Id,
        BusinessId = "C1000001",
        DelegatorAccountId = "holder",
        DelegateName = "Priya",
        DelegateEmail = "priya@example.com",
        Role = "delegate",
        Status = "invited",
        InvitationExpiresDate = DateTime.UtcNow.AddDays(7),
        CphNumbers = ["12/345/0001"],
        AuditTrail = [new DelegationAuditEntry
        {
            Action = "invitation-created", ActorName = "Jane", RecipientEmail = "priya@example.com",
            BusinessId = "C1000001", Role = "delegate", Outcome = "invited"
        }]
    };

    public GetInvitationQueryTests()
    {
        _delegations.Setup(x => x.GetByIdAsync(Id, It.IsAny<CancellationToken>())).ReturnsAsync(_invitation);
        _holdings.Setup(x => x.GetHoldingDetailByCphAsync("12/345/0001", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HoldingDetail("12/345/0001", null, "Hillside", null, null,
                new HoldingLocation(null, null, null, HoldingAddress.Empty, HoldingAddress.Empty),
                [new HoldingAssociation("C1000001", null, null, null, "Hillside Ltd", "organisation",
                    null, null, null, [], [], [], new PartyAddress(null, null, null, null, null, null, null), [])], [], []));
    }

    [Fact]
    public async Task IntendedRecipientGetsBusinessHoldingsAndInviterWithoutChangingTheInvitation()
    {
        var result = await Handle(" PRIYA@example.com ");
        result.BusinessName.Should().Be("Hillside Ltd");
        result.Holdings.Should().ContainSingle().Which.Name.Should().Be("Hillside");
        result.Invitation.InvitedBy.Should().Be("Jane");
        result.Invitation.Status.Should().Be("invited");
        _invitation.Status.Should().Be("invited");
        _invitation.AuditTrail.Should().HaveCount(1);
        _delegations.Verify(x => x.UpdateAsync(It.IsAny<DelegationDocument>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("another@example.com")]
    [InlineData("")]
    public async Task OtherRecipientsGetNoDetails(string email)
    {
        var act = () => Handle(email);
        await act.Should().ThrowAsync<NotFoundException>().WithMessage("Invitation is not available.");
        _holdings.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task MissingInvitationHasTheSameResponseAsAWrongRecipient()
    {
        var sut = new GetInvitationQueryHandler(_delegations.Object, new InvitationDetailsService(_holdings.Object));
        var act = () => sut.Handle(new GetInvitationQuery(Guid.NewGuid().ToString(), "priya@example.com"), CancellationToken.None);
        await act.Should().ThrowAsync<NotFoundException>().WithMessage("Invitation is not available.");
        _holdings.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ExpiredInvitationIsReadOnlyAndShownAsExpired()
    {
        _invitation.InvitationExpiresDate = DateTime.UtcNow.AddSeconds(-1);
        (await Handle("priya@example.com")).Invitation.Status.Should().Be("expired");
        _invitation.Status.Should().Be("invited");
    }

    [Theory]
    [InlineData("withdrawn")]
    [InlineData("declined")]
    [InlineData("active")]
    public async Task TerminalStatusesAreNotPresentedAsPending(string status)
    {
        _invitation.Status = status;
        (await Handle("priya@example.com")).Invitation.Status.Should().Be(status);
    }

    [Fact]
    public async Task MissingMasterDataKeepsTheOfferedCph()
    {
        _holdings.Reset();
        var result = await Handle("priya@example.com");
        result.BusinessName.Should().BeNull();
        result.Holdings.Should().ContainSingle().Which.CphNumber.Should().Be("12/345/0001");
    }

    [Theory]
    [InlineData(Id, "priya@example.com", true)]
    [InlineData("r6", "priya@example.com", false)]
    [InlineData("", "priya@example.com", false)]
    [InlineData(Id, "", false)]
    public void QueryRequiresAnInvitationIdAndRecipientEmail(string id, string email, bool valid)
    {
        new GetInvitationQueryValidator().Validate(new GetInvitationQuery(id, email)).IsValid.Should().Be(valid);
    }

    private Task<InvitationDetailsDto> Handle(string email) =>
        new GetInvitationQueryHandler(_delegations.Object, new InvitationDetailsService(_holdings.Object))
            .Handle(new GetInvitationQuery(Id, email), CancellationToken.None);
}