using KeeperData.Application.Services.Delegations;
using FluentAssertions;
using KeeperData.Application.Commands.Delegations;
using KeeperData.Core.Documents;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;
using Moq;

namespace KeeperData.Application.Tests.Unit.Commands.Delegations;

public class InvitationResponseServiceTests
{
    private const string Id = "39b1fb7b-e705-4670-ad8c-20ddf31dc0f3";
    private readonly Mock<IDelegationsRepository> _delegations = new();
    private readonly Mock<IUserAccountsRepository> _accounts = new();
    private readonly MutableClock _clock = new();
    private readonly UserAccountDocument _recipient = new() { Id = "recipient", Email = "ivy@example.com" };
    private readonly UserAccountDocument _holder = new()
    {
        Id = "holder",
        Email = "holder@example.com",
        CphAssociations = [new() { IdentifierId = "a", CphNumber = "12/345/0001", Role = "holder", PartyId = "C1" }]
    };
    private readonly DelegationDocument _invitation;
    public InvitationResponseServiceTests()
    {
        _invitation = new() { Id = Id, BusinessId = "C1", DelegatorAccountId = "holder", DelegateName = "Ivy", DelegateEmail = "ivy@example.com", Role = "delegate", Status = "invited", CphNumbers = ["12/345/0001"], InvitationExpiresDate = _clock.Now.UtcDateTime.AddMinutes(1) };
        _delegations.Setup(x => x.GetByIdAsync(Id, It.IsAny<CancellationToken>())).ReturnsAsync(_invitation);
        _accounts.Setup(x => x.FindBySubjectAsync("subject", It.IsAny<CancellationToken>())).ReturnsAsync(_recipient);
        _accounts.Setup(x => x.GetByIdAsync("holder", It.IsAny<CancellationToken>())).ReturnsAsync(_holder);
        _delegations.Setup(x => x.TryRespondAsync(_invitation, "recipient", It.IsAny<string>(), It.IsAny<DelegationAuditEntry>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _delegations
            .Setup(x => x.FindActiveAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
    }
    private Task<KeeperData.Core.DTOs.DelegationDto> Respond(InvitationDecision decision) =>
        new InvitationResponseService(_delegations.Object, _accounts.Object, new AppointmentService(_delegations.Object, Mock.Of<IGenericRepository<AppointmentRejectionDocument>>(), _clock), _clock).RespondAsync(new AcceptInvitationCommand(Id, "subject", "ivy@example.com"), decision, default);
    private void NoWrite() => _delegations.Verify(x => x.TryRespondAsync(It.IsAny<DelegationDocument>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DelegationAuditEntry>(), It.IsAny<CancellationToken>()), Times.Never);

    [Theory]
    [InlineData(InvitationDecision.Accept)]
    [InlineData(InvitationDecision.Decline)]
    public async Task MissingOrDeletedAccountCannotRespond(InvitationDecision decision)
    {
        _recipient.Deleted = true;
        await ((Func<Task>)(() => Respond(decision))).Should().ThrowAsync<NotFoundException>();
        _accounts.Setup(x => x.FindBySubjectAsync("subject", It.IsAny<CancellationToken>())).ReturnsAsync((UserAccountDocument?)null);
        await ((Func<Task>)(() => Respond(decision))).Should().ThrowAsync<NotFoundException>();
        NoWrite();
    }
    [Fact]
    public async Task InvitationExpiringDuringAuthorityLookupCannotActivate()
    {
        _accounts.Setup(x => x.GetByIdAsync("holder", It.IsAny<CancellationToken>())).Callback(() => _clock.Now = new DateTimeOffset(_invitation.InvitationExpiresDate)).ReturnsAsync(_holder);
        await ((Func<Task>)(() => Respond(InvitationDecision.Accept))).Should().ThrowAsync<ConflictException>();
        NoWrite();
    }
    [Theory]
    [InlineData("administrator", false)]
    [InlineData("delegate", true)]
    public async Task CannotGrantAnUnofferedRoleOrEmptyHoldings(string role, bool empty)
    {
        _invitation.Role = role;
        if (empty) _invitation.CphNumbers.Clear();
        await ((Func<Task>)(() => Respond(InvitationDecision.Accept))).Should().ThrowAsync<ConflictException>();
        NoWrite();
    }
    [Fact]
    public async Task KeeperAdministratorInvitationCanBeAccepted()
    {
        _invitation.Role = "keeper-administrator";
        (await Respond(InvitationDecision.Accept)).Role.Should().Be("keeper-administrator");
        _delegations.Verify(x => x.TryRespondAsync(_invitation, "recipient", "active", It.Is<DelegationAuditEntry>(a => a.Role == "keeper-administrator"), It.IsAny<CancellationToken>()), Times.Once);
    }
    [Fact]
    public async Task InviterWhoIsAnActiveKeeperAdministratorCanStillGrantAccess()
    {
        _holder.CphAssociations = [];
        _delegations
            .Setup(x => x.FindActiveAsync("holder", "C1", "keeper-administrator", It.IsAny<CancellationToken>()))
            .ReturnsAsync([new DelegationDocument { Id = "ka", BusinessId = "C1", DelegatorAccountId = "x", DelegateName = "H", DelegateEmail = "h@example.com", DelegateAccountId = "holder", Role = "keeper-administrator", Status = "active", CphNumbers = ["12/345/0001"] }]);
        (await Respond(InvitationDecision.Accept)).Status.Should().Be("active");
    }
    [Fact]
    public async Task InviterWhoNoLongerAdministersTheHoldingsCannotActivate()
    {
        _holder.CphAssociations = [];
        await ((Func<Task>)(() => Respond(InvitationDecision.Accept))).Should().ThrowAsync<ConflictException>();
        NoWrite();
    }
    [Fact]
    public async Task MissingInviterCannotActivate()
    {
        _accounts.Setup(x => x.GetByIdAsync("holder", It.IsAny<CancellationToken>())).ReturnsAsync((UserAccountDocument)null!);
        await ((Func<Task>)(() => Respond(InvitationDecision.Accept))).Should().ThrowAsync<ConflictException>();
        NoWrite();
    }
    [Theory]
    [InlineData(InvitationDecision.Accept)]
    [InlineData(InvitationDecision.Decline)]
    public async Task AuditFallsBackToAccountEmailAndUsesCurrentUtcTime(InvitationDecision decision)
    {
        await Respond(decision);
        _delegations.Verify(x => x.TryRespondAsync(_invitation, "recipient", It.IsAny<string>(), It.Is<DelegationAuditEntry>(a => a.ActorName == "ivy@example.com" && a.Date == _clock.Now.UtcDateTime), It.IsAny<CancellationToken>()), Times.Once);
    }
    [Fact]
    public async Task UnknownDecisionCannotReadOrChangeAnything()
    {
        await ((Func<Task>)(() => Respond((InvitationDecision)99))).Should().ThrowAsync<ArgumentOutOfRangeException>();
        _delegations.VerifyNoOtherCalls(); _accounts.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("39b1fb7b-e705-4670-ad8c-20ddf31dc0f3", "subject", "ivy@example.com", true)]
    [InlineData("", "subject", "ivy@example.com", false)]
    [InlineData("invalid", "subject", "ivy@example.com", false)]
    [InlineData("39b1fb7b-e705-4670-ad8c-20ddf31dc0f3", "", "ivy@example.com", false)]
    [InlineData("39b1fb7b-e705-4670-ad8c-20ddf31dc0f3", "subject", "", false)]
    [InlineData("39b1fb7b-e705-4670-ad8c-20ddf31dc0f3", "subject", "not-an-email", false)]
    public void BothCommandsValidateTheSameIdentityContract(string id, string subject, string email, bool valid)
    {
        new AcceptInvitationCommandValidator().Validate(new AcceptInvitationCommand(id, subject, email)).IsValid.Should().Be(valid);
        new DeclineInvitationCommandValidator().Validate(new DeclineInvitationCommand(id, subject, email)).IsValid.Should().Be(valid);
    }

    private sealed class MutableClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}