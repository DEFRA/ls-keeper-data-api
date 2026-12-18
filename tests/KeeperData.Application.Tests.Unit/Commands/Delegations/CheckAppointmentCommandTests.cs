using FluentAssertions;
using KeeperData.Application.Commands.Delegations;
using KeeperData.Application.Services.Delegations;
using KeeperData.Core.Documents;
using KeeperData.Core.Exceptions;
using KeeperData.Core.Repositories;
using Moq;

namespace KeeperData.Application.Tests.Unit.Commands.Delegations;

public class CheckAppointmentCommandTests
{
    private const string AccountId = "account-id";
    private const string BusinessId = "C1000001";
    private const string Email = "Tom.Brown@example.com";

    private readonly CancellationToken _token = CancellationToken.None;
    private readonly Mock<IDelegationsRepository> _delegations = new();
    private readonly Mock<IUserAccountsRepository> _userAccounts = new();
    private readonly Mock<IGenericRepository<AppointmentRejectionDocument>> _rejections = new();
    private readonly List<DelegationDocument> _keeperAdministrators = [];
    private readonly CheckAppointmentCommandHandler _sut;
    private AppointmentRejectionDocument? _rejected;

    private readonly UserAccountDocument _appointer = new()
    {
        Id = AccountId,
        Email = "jane@example.com",
        DisplayName = "Jane Farmer",
        CphAssociations = [new() { IdentifierId = "a", CphNumber = "12/345/0001", Role = "holder", PartyId = BusinessId }]
    };

    public CheckAppointmentCommandTests()
    {
        _userAccounts.Setup(x => x.GetByIdAsync(AccountId, _token)).ReturnsAsync(_appointer);
        _delegations
            .Setup(x => x.FindActiveAsync(AccountId, BusinessId, "keeper-administrator", _token))
            .ReturnsAsync(() => [.. _keeperAdministrators]);
        _rejections
            .Setup(x => x.AddAsync(It.IsAny<AppointmentRejectionDocument>(), _token))
            .Callback<AppointmentRejectionDocument, CancellationToken>((d, _) => _rejected = d)
            .Returns(Task.CompletedTask);

        _sut = new CheckAppointmentCommandHandler(
            _userAccounts.Object,
            new AppointmentService(_delegations.Object, _rejections.Object));
    }

    [Fact]
    public async Task GivenSomeoneNew_WhenChecking_ThenTheyAreEligibleAndNothingIsRecorded()
    {
        var result = await _sut.Handle(Command(), _token);

        result.Eligible.Should().BeTrue();
        result.Reason.Should().BeNull();
        _rejected.Should().BeNull();
    }

    [Fact]
    public async Task GivenTheirOwnEmail_WhenChecking_ThenTheRejectionIsRecorded()
    {
        var result = await _sut.Handle(Command() with { Email = "JANE@example.com" }, _token);

        result.Eligible.Should().BeFalse();
        result.Reason.Should().Be("self");
        _rejected.Should().BeEquivalentTo(new
        {
            ActorAccountId = AccountId,
            ActorName = "Jane Farmer",
            RecipientName = "Tom Brown",
            RecipientEmail = "jane@example.com",
            BusinessId,
            Role = "keeper-administrator",
            Reason = "self",
            Outcome = "rejected"
        });
        _rejected!.Date.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
    }

    [Theory]
    [InlineData("active", -1)]
    [InlineData("invited", 1)]
    public async Task GivenSomeoneWithAccessOrAnInvitationWaiting_WhenChecking_ThenTheRejectionIsRecorded(string status, int expiresInDays)
    {
        Live(status, expiresInDays);

        var result = await _sut.Handle(Command(), _token);

        result.Should().BeEquivalentTo(new { Eligible = false, Reason = "existing" });
        _rejected!.RecipientEmail.Should().Be("tom.brown@example.com");
    }

    [Fact]
    public async Task GivenALapsedInvitation_WhenChecking_ThenTheyAreEligible()
    {
        Live("invited", -1);

        (await _sut.Handle(Command(), _token)).Eligible.Should().BeTrue();
        _rejected.Should().BeNull();
    }

    [Fact]
    public async Task GivenAnActiveKeeperAdministrator_WhenChecking_ThenTheyCanAppoint()
    {
        _appointer.CphAssociations = [];
        _keeperAdministrators.Add(new DelegationDocument
        {
            Id = "ka",
            BusinessId = BusinessId,
            DelegatorAccountId = "holder",
            DelegateName = "Jane Farmer",
            DelegateEmail = "jane@example.com",
            DelegateAccountId = AccountId,
            Role = "keeper-administrator",
            Status = "active",
            CphNumbers = ["12/345/0001"]
        });

        (await _sut.Handle(Command(), _token)).Eligible.Should().BeTrue();
    }

    [Fact]
    public async Task GivenSomeoneWhoDoesNotAdministerTheBusiness_WhenChecking_ThenItIsForbiddenAndNotRecorded()
    {
        _appointer.CphAssociations = [];

        var act = () => _sut.Handle(Command(), _token);

        await act.Should().ThrowAsync<ForbiddenException>();
        _rejected.Should().BeNull();
    }

    [Fact]
    public async Task GivenAnUnknownAppointer_WhenChecking_ThenItIsForbidden()
    {
        var act = () => _sut.Handle(Command() with { AppointerAccountId = "unknown" }, _token);

        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Theory]
    [InlineData("", "C1", "Tom", "tom@example.com", "delegate")]
    [InlineData("a", "", "Tom", "tom@example.com", "delegate")]
    [InlineData("a", "C1", "", "tom@example.com", "delegate")]
    [InlineData("a", "C1", "Tom", "not-an-email", "delegate")]
    [InlineData("a", "C1", "Tom", "tom@example.com", "cph-holder")]
    public void GivenAnInvalidCommand_ThenItFailsValidation(string account, string business, string name, string email, string role) =>
        new CheckAppointmentCommandValidator().Validate(new CheckAppointmentCommand(account, business, name, email, role))
            .IsValid.Should().BeFalse();

    [Fact]
    public void GivenAValidCommand_ThenItPassesValidation() =>
        new CheckAppointmentCommandValidator().Validate(Command()).IsValid.Should().BeTrue();

    private static CheckAppointmentCommand Command() =>
        new(AccountId, BusinessId, "Tom Brown", Email, "keeper-administrator");

    private void Live(string status, int expiresInDays) =>
        _delegations.Setup(x => x.FindLiveAsync(BusinessId, Email, _token)).ReturnsAsync(new DelegationDocument
        {
            Id = "existing",
            BusinessId = BusinessId,
            DelegatorAccountId = AccountId,
            DelegateName = "Tom Brown",
            DelegateEmail = "tom.brown@example.com",
            Role = "delegate",
            Status = status,
            InvitationExpiresDate = DateTime.UtcNow.AddDays(expiresInDays)
        });
}