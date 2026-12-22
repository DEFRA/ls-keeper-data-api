using FluentAssertions;
using KeeperData.Application.Commands.Delegations;
using KeeperData.Application.Queries.Delegations;
using KeeperData.Application.Services.Delegations;
using KeeperData.Core.Documents;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;
using Moq;

namespace KeeperData.Application.Tests.Unit.Commands.Delegations;

public class WithdrawInvitationTests
{
    private const string Id = "39b1fb7b-e705-4670-ad8c-20ddf31dc0f3";
    private readonly Mock<IDelegationsRepository> _delegations = new();
    private readonly Mock<IUserAccountsRepository> _accounts = new();
    private readonly Mock<IHoldingDetailRepository> _holdings = new();
    private readonly UserAccountDocument _actor = new()
    {
        Id = "holder-account",
        Email = "holder@example.com",
        DisplayName = "Jane Holder",
        CphAssociations = [new() { IdentifierId = "association", CphNumber = "12/345/0001", Role = "holder", PartyId = "C1" }]
    };
    private readonly DelegationDocument _invitation = new()
    {
        Id = Id,
        BusinessId = "C1",
        DelegatorAccountId = "original-inviter",
        DelegateName = "Tom",
        DelegateEmail = "tom@example.com",
        Role = "delegate",
        Status = "invited",
        CphNumbers = ["12/345/0001"],
        LiveKey = "C1|tom@example.com",
        InvitationExpiresDate = DateTime.UtcNow.AddDays(1),
        AuditTrail = [new() { Action = "invitation-created", ActorName = "Original inviter", RecipientEmail = "tom@example.com", BusinessId = "C1", Role = "delegate", Outcome = "invited" }]
    };

    public WithdrawInvitationTests()
    {
        _delegations.Setup(x => x.FindActiveAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _accounts.Setup(x => x.FindBySubjectAsync("verified-subject", It.IsAny<CancellationToken>())).ReturnsAsync(_actor);
        _delegations.Setup(x => x.GetByIdAsync(Id, It.IsAny<CancellationToken>())).ReturnsAsync(_invitation);
        _delegations.Setup(x => x.TryWithdrawAsync(_invitation, It.IsAny<DelegationAuditEntry>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
    }

    private DelegationManagementService Management() => new(_delegations.Object, _accounts.Object, new AppointmentService(_delegations.Object, new Mock<IGenericRepository<AppointmentRejectionDocument>>().Object));
    private Task<KeeperData.Core.DTOs.DelegationDto> Withdraw() => new WithdrawInvitationCommandHandler(Management(), _delegations.Object)
        .Handle(new(Id, "verified-subject", "C1"), default);
    private void NoWrite() => _delegations.Verify(x => x.TryWithdrawAsync(It.IsAny<DelegationDocument>(), It.IsAny<DelegationAuditEntry>(), It.IsAny<CancellationToken>()), Times.Never);

    [Fact]
    public async Task WithdrawsWithoutBindingARecipientOrDeletingCreationHistoryAndRetriesWithoutAnotherWrite()
    {
        var result = await Withdraw();
        result.Status.Should().Be("withdrawn");
        _invitation.LiveKey.Should().BeNull();
        _invitation.DelegateAccountId.Should().BeNull();
        _invitation.AuditTrail.Should().ContainSingle().Which.Action.Should().Be("invitation-created");
        _delegations.Verify(x => x.TryWithdrawAsync(_invitation, It.Is<DelegationAuditEntry>(a =>
            a.Action == "invitation-withdrawn" && a.Outcome == "withdrawn" && a.ActorAccountId == "holder-account" &&
            a.ActorName == "Jane Holder" && a.RecipientEmail == "tom@example.com" && a.BusinessId == "C1" &&
            a.Role == "delegate" && a.CphNumbers.SequenceEqual(_invitation.CphNumbers)), It.IsAny<CancellationToken>()), Times.Once);
        (await Withdraw()).Status.Should().Be("withdrawn");
        _delegations.Verify(x => x.TryWithdrawAsync(_invitation, It.IsAny<DelegationAuditEntry>(), It.IsAny<CancellationToken>()), Times.Once);
        _accounts.Verify(x => x.GetByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("keeper-administrator")]
    [InlineData("delegate")]
    public async Task ActiveKeeperAdministratorIncludingPromotedDelegateCanViewAndWithdraw(string role)
    {
        _actor.CphAssociations.Clear();
        var grant = AdministratorGrant(role);
        _delegations.Setup(x => x.FindActiveAsync(_actor.Id, "C1", It.IsAny<CancellationToken>())).ReturnsAsync([grant]);
        _invitation.Role = DelegationRoles.KeeperAdministrator;
        var view = await new GetManagedDelegationQueryHandler(Management(), new InvitationDetailsService(_holdings.Object))
            .Handle(new(Id, "verified-subject", "C1"), default);
        view.Invitation.Role.Should().Be("keeper-administrator");
        (await Withdraw()).Status.Should().Be("withdrawn");
    }

    [Fact]
    public async Task HolderAndAdministratorHoldingsAreCombinedForOneInvitation()
    {
        var grant = AdministratorGrant("keeper-administrator");
        grant.CphNumbers = ["12/345/0002"];
        _invitation.CphNumbers.Add("12/345/0002");
        _delegations.Setup(x => x.FindActiveAsync(_actor.Id, "C1", It.IsAny<CancellationToken>())).ReturnsAsync([grant]);
        (await Withdraw()).Status.Should().Be("withdrawn");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DemotionOrRevocationAfterViewingRemovesAuthority(bool demoted)
    {
        _actor.CphAssociations.Clear();
        var grant = AdministratorGrant("keeper-administrator");
        _delegations.Setup(x => x.FindActiveAsync(_actor.Id, "C1", It.IsAny<CancellationToken>())).ReturnsAsync([grant]);
        await new GetManagedDelegationQueryHandler(Management(), new InvitationDetailsService(_holdings.Object))
            .Handle(new(Id, "verified-subject", "C1"), default);
        if (demoted) { grant.Role = "delegate"; grant.KeeperAdministratorCphNumbers = null; }
        else _delegations.Setup(x => x.FindActiveAsync(_actor.Id, "C1", It.IsAny<CancellationToken>())).ReturnsAsync([]);
        await ((Func<Task>)(async () => await Withdraw())).Should().ThrowAsync<ForbiddenException>();
        NoWrite();
    }

    [Fact]
    public async Task AdministratorMustAdministerEveryOfferedHolding()
    {
        _actor.CphAssociations.Clear();
        _invitation.CphNumbers.Add("12/345/0002");
        _delegations.Setup(x => x.FindActiveAsync(_actor.Id, "C1", It.IsAny<CancellationToken>())).ReturnsAsync([AdministratorGrant("delegate")]);
        await ((Func<Task>)(async () => await Withdraw())).Should().ThrowAsync<ForbiddenException>();
        NoWrite();
    }

    private static DelegationDocument AdministratorGrant(string role) => new()
    {
        Id = "admin-grant",
        BusinessId = "C1",
        DelegatorAccountId = "holder",
        DelegateAccountId = "holder-account",
        DelegateName = "Jane Holder",
        DelegateEmail = "holder@example.com",
        Status = "active",
        Role = role,
        CphNumbers = ["12/345/0001"],
        KeeperAdministratorCphNumbers = role == "delegate" ? ["12/345/0001"] : null
    };

    [Theory]
    [InlineData("active")]
    [InlineData("declined")]
    [InlineData("expired")]
    public async Task NonPendingInvitationCannotBeWithdrawn(string status)
    {
        _invitation.Status = status;
        await ((Func<Task>)(async () => await Withdraw())).Should().ThrowAsync<ConflictException>();
        NoWrite();
    }

    [Fact]
    public async Task ExpiredPendingInvitationCannotBeWithdrawn()
    {
        _invitation.InvitationExpiresDate = DateTime.UtcNow.AddSeconds(-1);
        await ((Func<Task>)(async () => await Withdraw())).Should().ThrowAsync<ConflictException>();
        NoWrite();
    }

    [Fact]
    public async Task ConcurrentAcceptanceOrExpiryCannotBeReportedAsSuccessfulWithdrawal()
    {
        _delegations.Setup(x => x.TryWithdrawAsync(_invitation, It.IsAny<DelegationAuditEntry>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        await ((Func<Task>)(async () => await Withdraw())).Should().ThrowAsync<ConflictException>();
        _invitation.Status.Should().Be("invited");
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("delegate")]
    [InlineData("keeper")]
    public async Task OtherRolesCannotManageOrWithdraw(string role)
    {
        _actor.CphAssociations[0].Role = role;
        await ((Func<Task>)(async () => await Withdraw())).Should().ThrowAsync<ForbiddenException>();
        NoWrite();
        _delegations.Verify(x => x.GetByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeletedOrMissingAccountCannotWithdraw(bool deleted)
    {
        _actor.Deleted = deleted;
        if (!deleted) _accounts.Setup(x => x.FindBySubjectAsync("verified-subject", It.IsAny<CancellationToken>())).ReturnsAsync((UserAccountDocument?)null);
        await ((Func<Task>)(async () => await Withdraw())).Should().ThrowAsync<ForbiddenException>();
        NoWrite();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MissingOrAnotherBusinessInvitationIsNotDisclosed(bool missing)
    {
        if (missing) _delegations.Setup(x => x.GetByIdAsync(Id, It.IsAny<CancellationToken>())).ReturnsAsync((DelegationDocument)null!);
        else _invitation.BusinessId = "another-business";
        await ((Func<Task>)(async () => await Withdraw())).Should().ThrowAsync<NotFoundException>();
        NoWrite();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MustHoldEveryOfferedHoldingAndAnEmptyOfferCannotBeManaged(bool empty)
    {
        if (empty) _invitation.CphNumbers.Clear(); else _invitation.CphNumbers.Add("99/999/9999");
        await ((Func<Task>)(async () => await Withdraw())).Should().ThrowAsync<ForbiddenException>();
        NoWrite();
    }

    [Theory]
    [InlineData("invited")]
    [InlineData("active")]
    [InlineData("withdrawn")]
    public async Task ManageReturnsDetailsWithoutChangingState(string status)
    {
        _invitation.Status = status;
        var result = await new GetManagedDelegationQueryHandler(Management(), new InvitationDetailsService(_holdings.Object))
            .Handle(new(Id, "verified-subject", "C1"), default);
        result.Invitation.Status.Should().Be(status);
        result.Holdings.Should().ContainSingle().Which.CphNumber.Should().Be("12/345/0001");
        NoWrite();
    }

    [Theory]
    [InlineData("39b1fb7b-e705-4670-ad8c-20ddf31dc0f3", "subject", "C1", true)]
    [InlineData("", "subject", "C1", false)]
    [InlineData("invalid", "subject", "C1", false)]
    [InlineData("39b1fb7b-e705-4670-ad8c-20ddf31dc0f3", "", "C1", false)]
    [InlineData("39b1fb7b-e705-4670-ad8c-20ddf31dc0f3", "subject", "", false)]
    public void BothOperationsValidateIdsSubjectAndBusiness(string id, string subject, string business, bool valid)
    {
        new WithdrawInvitationCommandValidator().Validate(new WithdrawInvitationCommand(id, subject, business)).IsValid.Should().Be(valid);
        new GetManagedDelegationQueryValidator().Validate(new GetManagedDelegationQuery(id, subject, business)).IsValid.Should().Be(valid);
    }
}