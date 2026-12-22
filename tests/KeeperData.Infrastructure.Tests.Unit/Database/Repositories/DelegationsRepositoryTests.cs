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

    [Theory]
    [InlineData(1, true, "active")]
    [InlineData(0, false, "active")]
    [InlineData(1, true, "declined")]
    public async Task ResponseUsesConditionalPendingUnexpiredWriteAndAtomicAudit(long modified, bool expected, string outcome)
    {
        FilterDefinition<DelegationDocument>? captured = null;
        UpdateDefinition<DelegationDocument>? change = null;
        _database.MockCollection<DelegationDocument>()
            .Setup(x => x.UpdateOneAsync(It.IsAny<FilterDefinition<DelegationDocument>>(), It.IsAny<UpdateDefinition<DelegationDocument>>(), It.IsAny<UpdateOptions>(), It.IsAny<CancellationToken>()))
            .Callback<FilterDefinition<DelegationDocument>, UpdateDefinition<DelegationDocument>, UpdateOptions, CancellationToken>((filter, update, _, _) => { captured = filter; change = update; })
            .ReturnsAsync(new UpdateResult.Acknowledged(1, modified, null));
        var invitation = Delegation("live");
        var now = DateTime.UtcNow;
        invitation.InvitationExpiresDate = now.AddDays(1);
        var audit = new DelegationAuditEntry { Date = now, Action = "invitation-accepted", ActorName = "Ivy", RecipientEmail = "ivy@example.com", BusinessId = "C1", Role = "delegate", Outcome = "active" };
        (await _sut.TryRespondAsync(invitation, "recipient", outcome, audit)).Should().Be(expected);
        var match = ((ExpressionFilterDefinition<DelegationDocument>)captured!).Expression.Compile();
        match(invitation).Should().BeTrue();
        invitation.Status = "active"; match(invitation).Should().BeFalse();
        invitation.Status = "declined"; match(invitation).Should().BeFalse();
        invitation.Status = "invited"; invitation.InvitationExpiresDate = now; match(invitation).Should().BeFalse();
        var registry = MongoDB.Bson.Serialization.BsonSerializer.SerializerRegistry;
        var updateDoc = change!.Render(new RenderArgs<DelegationDocument>(registry.GetSerializer<DelegationDocument>(), registry));
        updateDoc["$set"]["status"].AsString.Should().Be(outcome);
        updateDoc.AsBsonDocument.Contains("$unset").Should().Be(outcome == "declined");
        updateDoc["$set"]["delegateAccountId"].AsString.Should().Be("recipient");
        updateDoc["$push"]["auditTrail"]["action"].AsString.Should().Be("invitation-accepted");
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public async Task ExpiryCannotReplaceAnActiveOrAlreadyChangedInvitation(long modified, bool expected)
    {
        FilterDefinition<DelegationDocument>? captured = null;
        _database.MockCollection<DelegationDocument>()
            .Setup(x => x.ReplaceOneAsync(It.IsAny<FilterDefinition<DelegationDocument>>(), It.IsAny<DelegationDocument>(), It.IsAny<ReplaceOptions>(), It.IsAny<CancellationToken>()))
            .Callback<FilterDefinition<DelegationDocument>, DelegationDocument, ReplaceOptions, CancellationToken>((filter, _, _, _) => captured = filter)
            .ReturnsAsync(new ReplaceOneResult.Acknowledged(1, modified, null));
        var invitation = Delegation("live");
        var now = DateTime.UtcNow;
        invitation.InvitationExpiresDate = now;
        (await _sut.TryExpireAsync(invitation, now)).Should().Be(expected);
        var match = ((ExpressionFilterDefinition<DelegationDocument>)captured!).Expression.Compile();
        match(invitation).Should().BeTrue();
        invitation.Status = "active"; match(invitation).Should().BeFalse();
        invitation.Status = "declined"; match(invitation).Should().BeFalse();
        invitation.Status = "invited"; invitation.InvitationExpiresDate = now.AddSeconds(1); match(invitation).Should().BeFalse();
    }

    [Theory]
    [InlineData(1, true, false)]
    [InlineData(0, false, true)]
    public async Task RoleChangeNeedsAnActiveUnchangedDelegationAndWritesTheAuditWithIt(long modified, bool expected, bool everywhere)
    {
        FilterDefinition<DelegationDocument>? captured = null;
        UpdateDefinition<DelegationDocument>? change = null;
        _database.MockCollection<DelegationDocument>()
            .Setup(x => x.UpdateOneAsync(It.IsAny<FilterDefinition<DelegationDocument>>(), It.IsAny<UpdateDefinition<DelegationDocument>>(), It.IsAny<UpdateOptions>(), It.IsAny<CancellationToken>()))
            .Callback<FilterDefinition<DelegationDocument>, UpdateDefinition<DelegationDocument>, UpdateOptions, CancellationToken>((filter, update, _, _) => { captured = filter; change = update; })
            .ReturnsAsync(new UpdateResult.Acknowledged(1, modified, null));
        var read = DateTime.UtcNow.AddDays(-1);
        var delegation = Delegation("live");
        delegation.Status = "active";
        delegation.LastUpdatedDate = read;
        var audit = new DelegationAuditEntry { Date = DateTime.UtcNow, Action = "promoted-to-keeper-administrator", ActorName = "Jane", RecipientEmail = "tom@example.com", BusinessId = "C1", Role = "keeper-administrator", Outcome = "active" };

        (await _sut.TryChangeRolesAsync(delegation, "delegate", everywhere ? null : ["12/345/0001"], audit)).Should().Be(expected);

        var match = ((ExpressionFilterDefinition<DelegationDocument>)captured!).Expression.Compile();
        var stored = Delegation("live");
        stored.Status = "active";
        stored.LastUpdatedDate = read;
        match(stored).Should().BeTrue();
        stored.LastUpdatedDate = read.AddSeconds(1); match(stored).Should().BeFalse();
        stored.LastUpdatedDate = read; stored.Status = "revoked"; match(stored).Should().BeFalse();
        var registry = MongoDB.Bson.Serialization.BsonSerializer.SerializerRegistry;
        var update = change!.Render(new RenderArgs<DelegationDocument>(registry.GetSerializer<DelegationDocument>(), registry)).AsBsonDocument;
        update["$set"]["role"].AsString.Should().Be("delegate");
        update["$push"]["auditTrail"]["action"].AsString.Should().Be("promoted-to-keeper-administrator");
        update.Contains("$unset").Should().Be(everywhere);
        update["$set"].AsBsonDocument.Contains("keeperAdministratorCphNumbers").Should().Be(!everywhere);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public async Task WithdrawalCompetesWithResponsesAndStoresAuditAndReleasesLiveKeyInOneWrite(long modified, bool expected)
    {
        FilterDefinition<DelegationDocument>? filter = null;
        UpdateDefinition<DelegationDocument>? update = null;
        _database.MockCollection<DelegationDocument>()
            .Setup(x => x.UpdateOneAsync(It.IsAny<FilterDefinition<DelegationDocument>>(), It.IsAny<UpdateDefinition<DelegationDocument>>(), It.IsAny<UpdateOptions>(), It.IsAny<CancellationToken>()))
            .Callback<FilterDefinition<DelegationDocument>, UpdateDefinition<DelegationDocument>, UpdateOptions, CancellationToken>((f, u, _, _) => { filter = f; update = u; })
            .ReturnsAsync(new UpdateResult.Acknowledged(1, modified, null));
        var invitation = Delegation("live");
        var now = DateTime.UtcNow;
        invitation.InvitationExpiresDate = now.AddDays(1);
        var audit = invitation.AuditFor(new UserAccountDocument { Id = "holder", Email = "holder@example.com" }, "invitation-withdrawn", "withdrawn", now);
        (await _sut.TryWithdrawAsync(invitation, audit)).Should().Be(expected);
        var matches = ((ExpressionFilterDefinition<DelegationDocument>)filter!).Expression.Compile();
        matches(invitation).Should().BeTrue();
        foreach (var status in new[] { "active", "declined", "withdrawn", "expired" }) { invitation.Status = status; matches(invitation).Should().BeFalse(); }
        invitation.Status = "invited"; invitation.InvitationExpiresDate = now; matches(invitation).Should().BeFalse();
        var registry = MongoDB.Bson.Serialization.BsonSerializer.SerializerRegistry;
        var doc = update!.Render(new RenderArgs<DelegationDocument>(registry.GetSerializer<DelegationDocument>(), registry));
        doc["$set"]["status"].AsString.Should().Be("withdrawn");
        doc["$set"].AsBsonDocument.Contains("delegateAccountId").Should().BeFalse();
        doc["$unset"].AsBsonDocument.Contains("liveKey").Should().BeTrue();
        doc["$push"]["auditTrail"]["action"].AsString.Should().Be("invitation-withdrawn");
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