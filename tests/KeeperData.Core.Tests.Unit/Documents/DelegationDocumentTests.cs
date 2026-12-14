using FluentAssertions;
using KeeperData.Core.Documents;

namespace KeeperData.Core.Tests.Unit.Documents;

public class DelegationDocumentTests
{
    [Fact]
    public void GetIndexModels_LiveKeyIndex_ShouldBeUniqueAndSparse()
    {
        var index = DelegationDocument.GetIndexModels().Single(x => x.Options.Name == "uidx_liveKey");

        index.Options.Unique.Should().BeTrue();
        index.Options.Sparse.Should().BeTrue();
    }

    [Fact]
    public void GetIndexModels_DelegateAccountStatusIndex_ShouldBeSparse()
    {
        var index = DelegationDocument.GetIndexModels().Single(x => x.Options.Name == "idx_delegateAccountId_status");

        index.Options.Sparse.Should().BeTrue();
    }
}