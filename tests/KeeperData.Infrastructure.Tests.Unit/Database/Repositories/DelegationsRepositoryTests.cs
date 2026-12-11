using FluentAssertions;
using KeeperData.Core.Documents;
using KeeperData.Infrastructure.Database.Repositories;
using MongoDB.Driver;
using Moq;

namespace KeeperData.Infrastructure.Tests.Unit.Database.Repositories;

public class DelegationsRepositoryTests
{
    private readonly MockMongoDatabase _database = new();
    private readonly DelegationsRepository _sut;
    private FilterDefinition<DelegationDocument>? _filter;

    public DelegationsRepositoryTests()
    {
        _database.SetupCollection<DelegationDocument>();
        _sut = new DelegationsRepository(_database.Config, _database.Client);
    }

    [Fact]
    public async Task GivenALiveDelegation_WhenFinding_ThenItIsMatchedByBusinessAndEmailInAnyCase()
    {
        var live = Delegation("C1000001|tom@example.com");
        SetupFind(live);

        var result = await _sut.FindLiveAsync("C1000001", "Tom@Example.com");

        result.Should().BeSameAs(live);
        var matches = ((ExpressionFilterDefinition<DelegationDocument>)_filter!).Expression.Compile();
        matches(live).Should().BeTrue();
        matches(Delegation("C2000002|tom@example.com")).Should().BeFalse();
        matches(Delegation(null)).Should().BeFalse();
    }

    [Fact]
    public async Task GivenNoLiveDelegation_WhenFinding_ThenReturnsNull()
    {
        SetupFind();

        (await _sut.FindLiveAsync("C1000001", "tom@example.com")).Should().BeNull();
    }

    private void SetupFind(params DelegationDocument[] found) =>
        _database.MockCollection<DelegationDocument>()
            .Setup(x => x.FindAsync(
                It.IsAny<FilterDefinition<DelegationDocument>>(),
                It.IsAny<FindOptions<DelegationDocument, DelegationDocument>>(),
                It.IsAny<CancellationToken>()))
            .Callback<FilterDefinition<DelegationDocument>, FindOptions<DelegationDocument, DelegationDocument>, CancellationToken>(
                (filter, _, _) => _filter = filter)
            .ReturnsAsync(new MockMongoDatabase.StubAsyncCursor<DelegationDocument>([.. found]));

    private static DelegationDocument Delegation(string? liveKey) => new()
    {
        Id = "delegation-id",
        BusinessId = "C1000001",
        DelegatorAccountId = "account-id",
        DelegateName = "Tom Brown",
        DelegateEmail = "tom@example.com",
        Role = DelegationRoles.Delegate,
        Status = DelegationStatuses.Invited,
        LiveKey = liveKey
    };
}