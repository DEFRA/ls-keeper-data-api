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

public class DeclineInvitationTests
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
    public DeclineInvitationTests()
    {
        _delegations.Setup(x => x.GetByIdAsync(Id, It.IsAny<CancellationToken>())).ReturnsAsync(_invitation);
        _accounts.Setup(x => x.FindBySubjectAsync("subject", It.IsAny<CancellationToken>())).ReturnsAsync(_recipient);
        _accounts.Setup(x => x.GetByIdAsync("inviter", It.IsAny<CancellationToken>())).ReturnsAsync(_inviter);
        _delegations.Setup(x => x.TryRespondAsync(_invitation, "recipient", "declined", It.IsAny<DelegationAuditEntry>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _delegations
            .Setup(x => x.FindActiveAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
    }
    private Task<KeeperData.Core.DTOs.DelegationDto> Decline(string email = "ivy@example.com") =>
        new DeclineInvitationCommandHandler(new InvitationResponseService(_delegations.Object, _accounts.Object, new AppointmentService(_delegations.Object, Mock.Of<IGenericRepository<AppointmentRejectionDocument>>()))).Handle(new(Id, "subject", email), default);

    [Fact]
    public async Task DeclineBindsRecipientAndRecordsOfferedRoleHoldingsAndOutcomeAtomically()
    {
        var result = await Decline("IVY@example.com");
        result.Status.Should().Be("declined");
        result.CphNumbers.Should().Equal("12/345/0001");
        _delegations.Verify(x => x.TryRespondAsync(_invitation, "recipient", "declined", It.Is<DelegationAuditEntry>(a =>
            a.ActorAccountId == "recipient" && a.BusinessId == "C1" && a.Role == "delegate" &&
            a.RecipientEmail == "ivy@example.com" && a.Action == "invitation-declined" && a.Outcome == "declined" &&
            a.CphNumbers.SequenceEqual(new[] { "12/345/0001" }) && a.Date > DateTime.UtcNow.AddMinutes(-1)), It.IsAny<CancellationToken>()), Times.Once);
        _accounts.Verify(x => x.UpdateAsync(It.IsAny<UserAccountDocument>(), It.IsAny<CancellationToken>()), Times.Never);
    }
    [Fact]
    public async Task OtherEmailCannotDecline()
    {
        await ((Func<Task>)(() => Decline("other@example.com"))).Should().ThrowAsync<NotFoundException>();
        _accounts.VerifyNoOtherCalls();
    }
    [Fact]
    public async Task UnknownInvitationReturnsNotFound()
    {
        _delegations.Setup(x => x.GetByIdAsync(Id, It.IsAny<CancellationToken>())).ReturnsAsync((DelegationDocument)null!);
        await ((Func<Task>)(() => Decline())).Should().ThrowAsync<NotFoundException>();
    }
    [Theory]
    [InlineData("active")]
    [InlineData("withdrawn")]
    [InlineData("expired")]
    [InlineData("declined")]
    public async Task TerminalInvitationCannotBeDeclined(string status)
    {
        _invitation.Status = status;
        await ((Func<Task>)(() => Decline())).Should().ThrowAsync<ConflictException>();
    }
    [Fact]
    public async Task ExpiredPendingInvitationCannotBeDeclined()
    {
        _invitation.InvitationExpiresDate = DateTime.UtcNow.AddMinutes(-1);
        await ((Func<Task>)(() => Decline())).Should().ThrowAsync<ConflictException>();
    }
    [Fact]
    public async Task ChangedInvitationReturnsConflict()
    {
        _delegations.Setup(x => x.TryRespondAsync(_invitation, "recipient", "declined", It.IsAny<DelegationAuditEntry>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        await ((Func<Task>)(() => Decline())).Should().ThrowAsync<ConflictException>();
        _invitation.Status.Should().Be("invited");
    }
    [Fact]
    public async Task RepeatedDeclineDoesNotWriteAgain()
    {
        _invitation.Status = "declined"; _invitation.DelegateAccountId = "recipient";
        (await Decline()).Status.Should().Be("declined");
        _delegations.Verify(x => x.TryRespondAsync(It.IsAny<DelegationDocument>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DelegationAuditEntry>(), It.IsAny<CancellationToken>()), Times.Never);
    }
    [Fact]
    public async Task ChangedAccountEmailCannotBindInvitation()
    {
        _recipient.Email = "different@example.com";
        await ((Func<Task>)(() => Decline())).Should().ThrowAsync<NotFoundException>();
    }
    [Fact]
    public async Task LostHolderRightsDoNotStopDeclining()
    {
        _inviter.CphAssociations.Clear();
        (await Decline()).Status.Should().Be("declined");
    }
}