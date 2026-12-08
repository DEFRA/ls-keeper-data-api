using FluentAssertions;
using KeeperData.Core.Documents;

namespace KeeperData.Core.Tests.Unit.Documents;

public class DelegationDocumentTests
{
    [Fact]
    public void GetIndexModels_LiveKeyIndex_ShouldBeUniqueAndSparse()
    {
        var index = DelegationDocument.GetIndexModels().Should().ContainSingle().Subject;

        index.Options.Name.Should().Be("uidx_liveKey");
        index.Options.Unique.Should().BeTrue();
        index.Options.Sparse.Should().BeTrue();
    }
}