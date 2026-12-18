using KeeperData.Application.Services.Delegations;
using FluentAssertions;
using KeeperData.Application.Commands.Delegations;
using KeeperData.Application.Queries.Delegations;
using KeeperData.Core.Documents;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;
using Moq;
using System.Linq.Expressions;

namespace KeeperData.Application.Tests.Unit.Commands.Delegations;

public class AcceptInvitationTests
{
    private const string Id = "39b1fb7b-e705-4670-ad8c-20ddf31dc0f3";
    private readonly Mock<IDelegationsRepository> _delegations = new();
    private readonly Mock<IUserAccountsRepository> _accounts = new();
    private readonly UserAccountDocument _recipient = new() { Id = "recipient", Subject = "subject", Email = "ivy@example.com", DisplayName = "Ivy" };
    private readonly UserAccountDocument _inviter = new()
    {
        Id = "inviter",
        Email = "holder@example.com",
        CphAssociations = [new() { IdentifierId = "association", CphNumber = "12/345/0001", Role = "holder", PartyId = "C1" }]
    };
    private readonly DelegationDocument _invitation = new()
    {
        Id = Id,
        BusinessId = "C1",
        DelegatorAccountId = "inviter",
        DelegateName = "Ivy",
        DelegateEmail = "ivy@example.com",
        Role = "delegate",
        Status = "invited",
        CphNumbers = ["12/345/0001"],
        InvitationExpiresDate = DateTime.UtcNow.AddDays(7),
        LiveKey = "C1|ivy@example.com"
    };
    public AcceptInvitationTests()
    {
        _delegations.Setup(x => x.GetByIdAsync(Id, It.IsAny<CancellationToken>())).ReturnsAsync(_invitation);
        _accounts.Setup(x => x.FindBySubjectAsync("subject", It.IsAny<CancellationToken>())).ReturnsAsync(_recipient);
        _accounts.Setup(x => x.GetByIdAsync("inviter", It.IsAny<CancellationToken>())).ReturnsAsync(_inviter);
        _delegations.Setup(x => x.TryRespondAsync(_invitation, "recipient", "active", It.IsAny<DelegationAuditEntry>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _delegations
            .Setup(x => x.FindActiveAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
    }
    private Task<KeeperData.Core.DTOs.DelegationDto> Accept(string email = "ivy@example.com") =>
        new AcceptInvitationCommandHandler(new InvitationResponseService(_delegations.Object, _accounts.Object, new AppointmentService(_delegations.Object, Mock.Of<IGenericRepository<AppointmentRejectionDocument>>()))).Handle(new(Id, "subject", email), default);

    [Fact]
    public async Task AcceptBindsRecipientAndRecordsOfferedRoleHoldingsAndOutcomeAtomically()
    {
        var result = await Accept("IVY@example.com");
        result.Status.Should().Be("active");
        result.CphNumbers.Should().Equal("12/345/0001");
        _delegations.Verify(x => x.TryRespondAsync(_invitation, "recipient", "active", It.Is<DelegationAuditEntry>(a =>
            a.ActorAccountId == "recipient" && a.BusinessId == "C1" && a.Role == "delegate" &&
            a.RecipientEmail == "ivy@example.com" && a.Action == "invitation-accepted" && a.Outcome == "active" &&
            a.CphNumbers.SequenceEqual(new[] { "12/345/0001" }) && a.Date > DateTime.UtcNow.AddMinutes(-1)), It.IsAny<CancellationToken>()), Times.Once);
        _accounts.Verify(x => x.UpdateAsync(It.IsAny<UserAccountDocument>(), It.IsAny<CancellationToken>()), Times.Never);
    }
    [Fact]
    public async Task OtherEmailCannotAccept()
    {
        await ((Func<Task>)(() => Accept("other@example.com"))).Should().ThrowAsync<NotFoundException>();
        _accounts.VerifyNoOtherCalls();
    }
    [Fact]
    public async Task UnknownInvitationReturnsNotFound()
    {
        _delegations.Setup(x => x.GetByIdAsync(Id, It.IsAny<CancellationToken>())).ReturnsAsync((DelegationDocument)null!);
        await ((Func<Task>)(() => Accept())).Should().ThrowAsync<NotFoundException>();
    }
    [Theory]
    [InlineData("declined")]
    [InlineData("withdrawn")]
    [InlineData("expired")]
    [InlineData("active")]
    public async Task TerminalInvitationCannotBeAccepted(string status)
    {
        _invitation.Status = status;
        await ((Func<Task>)(() => Accept())).Should().ThrowAsync<ConflictException>();
    }
    [Fact]
    public async Task ExpiredPendingInvitationCannotBeAccepted()
    {
        _invitation.InvitationExpiresDate = DateTime.UtcNow.AddMinutes(-1);
        await ((Func<Task>)(() => Accept())).Should().ThrowAsync<ConflictException>();
    }
    [Fact]
    public async Task ChangedInvitationReturnsConflict()
    {
        _delegations.Setup(x => x.TryRespondAsync(_invitation, "recipient", "active", It.IsAny<DelegationAuditEntry>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        await ((Func<Task>)(() => Accept())).Should().ThrowAsync<ConflictException>();
        _invitation.Status.Should().Be("invited");
    }
    [Fact]
    public async Task RepeatedAcceptanceDoesNotWriteAgain()
    {
        _invitation.Status = "active"; _invitation.DelegateAccountId = "recipient";
        (await Accept()).Status.Should().Be("active");
        _delegations.Verify(x => x.TryRespondAsync(It.IsAny<DelegationDocument>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DelegationAuditEntry>(), It.IsAny<CancellationToken>()), Times.Never);
    }
    [Fact]
    public async Task ChangedAccountEmailCannotBindInvitation()
    {
        _recipient.Email = "different@example.com";
        await ((Func<Task>)(() => Accept())).Should().ThrowAsync<NotFoundException>();
    }
    [Fact]
    public async Task LostHolderRightsCannotGrantAccess()
    {
        _inviter.CphAssociations.Clear();
        await ((Func<Task>)(() => Accept())).Should().ThrowAsync<ConflictException>();
    }
    [Fact]
    public async Task MyDelegationsAreScopedToBoundAccountAndActiveStatus()
    {
        var holdings = new Mock<IHoldingDetailRepository>();
        holdings.Setup(x => x.GetHoldingDetailByCphAsync("12/345/0001", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new KeeperData.Core.DTOs.HoldingDetail("12/345/0001", null, "Hillside Farm", null, null,
                new KeeperData.Core.DTOs.HoldingLocation(null, null, null, KeeperData.Core.DTOs.HoldingAddress.Empty, KeeperData.Core.DTOs.HoldingAddress.Empty),
                [new KeeperData.Core.DTOs.HoldingAssociation("C1", null, null, null, "Hillside Ltd", "organisation",
                    null, null, null, [], [], [], new KeeperData.Core.DTOs.PartyAddress(null, null, null, null, null, null, null), [])], [], []));
        _delegations.Setup(x => x.FindAsync(It.IsAny<Expression<Func<DelegationDocument, bool>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Expression<Func<DelegationDocument, bool>> filter, CancellationToken _) =>
            {
                var valid = new DelegationDocument { Id = Id, BusinessId = "C1", DelegatorAccountId = "inviter", DelegateName = "Ivy", DelegateEmail = "ivy@example.com", Role = "delegate", Status = "active", DelegateAccountId = "recipient", CphNumbers = ["12/345/0001"] };
                var wrong = new DelegationDocument { Id = "other", BusinessId = "C2", DelegatorAccountId = "inviter", DelegateName = "Other", DelegateEmail = "other@example.com", Role = "delegate", Status = "active", DelegateAccountId = "other" };
                return new[] { valid, wrong, _invitation }.Where(filter.Compile()).ToList();
            });
        var result = await new GetMyDelegationsQueryHandler(_delegations.Object, _accounts.Object, new InvitationDetailsService(holdings.Object)).Handle(new("subject"), default);
        var active = result.Should().ContainSingle().Subject;
        active.CphNumbers.Should().Equal("12/345/0001");
        active.BusinessName.Should().Be("Hillside Ltd");
        active.Holdings.Should().ContainSingle().Which.Should().Be(new KeeperData.Core.DTOs.InvitationHoldingDto("12/345/0001", "Hillside Farm"));
    }
}