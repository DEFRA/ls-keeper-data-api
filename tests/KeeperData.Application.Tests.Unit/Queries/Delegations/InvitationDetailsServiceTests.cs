using FluentAssertions;
using KeeperData.Application.Queries.Delegations;
using KeeperData.Core.Documents;
using KeeperData.Core.DTOs;
using KeeperData.Core.Repositories;
using Moq;

namespace KeeperData.Application.Tests.Unit.Queries.Delegations;

public class InvitationDetailsServiceTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MetadataIsCachedWithinARequestIncludingMissingHoldings(bool exists)
    {
        var repository = new Mock<IHoldingDetailRepository>();
        HoldingDetail? holding = exists ? new("12/345/0001", null, "Hillside", null, null,
            new HoldingLocation(null, null, null, HoldingAddress.Empty, HoldingAddress.Empty),
            [new HoldingAssociation("C1", null, null, null, "Hillside Ltd", "organisation", null, null, null, [], [], [],
                new PartyAddress(null, null, null, null, null, null, null), [])], [], []) : null;
        repository.Setup(x => x.GetHoldingDetailByCphAsync("12/345/0001", It.IsAny<CancellationToken>())).ReturnsAsync(holding);
        var details = new InvitationDetailsService(repository.Object);
        var invitation = new DelegationDocument { Id = "id", BusinessId = "C1", DelegatorAccountId = "holder", DelegateName = "Ivy", DelegateEmail = "ivy@example.com", Role = "delegate", Status = "active", CphNumbers = ["12/345/0001"] };
        var first = await details.GetAsync(invitation, default);
        var second = await details.GetAsync(invitation, default);
        first.BusinessName.Should().Be(exists ? "Hillside Ltd" : null);
        second.Holdings.Should().ContainSingle().Which.Should().Be(new InvitationHoldingDto("12/345/0001", exists ? "Hillside" : null));
        invitation.BusinessId = "another-business";
        (await details.GetAsync(invitation, default)).BusinessName.Should().BeNull();
        repository.Verify(x => x.GetHoldingDetailByCphAsync("12/345/0001", It.IsAny<CancellationToken>()), Times.Once);
        await new InvitationDetailsService(repository.Object).GetAsync(invitation, default);
        repository.Verify(x => x.GetHoldingDetailByCphAsync("12/345/0001", It.IsAny<CancellationToken>()), Times.Exactly(2));
    }
}