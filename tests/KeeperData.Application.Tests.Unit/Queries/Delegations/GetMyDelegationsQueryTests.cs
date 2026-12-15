using FluentAssertions;
using KeeperData.Application.Queries.Delegations;
using KeeperData.Core.Documents;
using KeeperData.Core.Repositories;
using Moq;

namespace KeeperData.Application.Tests.Unit.Queries.Delegations;

public class GetMyDelegationsQueryTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingOrDeletedAccountGetsNoActiveAccess(bool deleted)
    {
        var accounts = new Mock<IUserAccountsRepository>();
        var delegations = new Mock<IDelegationsRepository>();
        var holdings = new Mock<IHoldingDetailRepository>();
        accounts.Setup(x => x.FindBySubjectAsync("subject", It.IsAny<CancellationToken>())).ReturnsAsync(deleted ? new UserAccountDocument { Id = "id", Email = "email@example.com", Deleted = true } : null);
        var result = await new GetMyDelegationsQueryHandler(delegations.Object, accounts.Object, new InvitationDetailsService(holdings.Object)).Handle(new("subject"), default);
        result.Should().BeEmpty(); delegations.VerifyNoOtherCalls(); holdings.VerifyNoOtherCalls();
    }
    [Theory]
    [InlineData("subject", true)]
    [InlineData("", false)]
    public void SubjectIsRequired(string subject, bool valid) =>
        new GetMyDelegationsQueryValidator().Validate(new GetMyDelegationsQuery(subject)).IsValid.Should().Be(valid);
}