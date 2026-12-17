using FluentAssertions;
using KeeperData.Api.Setup;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting.Internal;

namespace KeeperData.Api.Tests.Component.Endpoints;

public class InvitationConfigurationTests
{
    [Theory]
    [InlineData("Production", "http://identity.example/discovery", "client")]
    [InlineData("Production", "http://localhost:3200/discovery", "client")]
    [InlineData("Production", "http://cdp-defra-id-stub:3200/cdp-defra-id-stub/.well-known/openid-configuration", "client")]
    [InlineData("Development", "http://identity.example/discovery", "client")]
    [InlineData("Production", "https://identity.example/discovery", "")]
    [InlineData("Production", "", "client")]
    [InlineData("Production", "https://name:password@identity.example/discovery", "client")]
    public void InvalidConfigurationFailsClosed(string environment, string discovery, string clientId)
    {
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["InvitationIdentity:DiscoveryUrl"] = discovery,
            ["InvitationIdentity:ClientId"] = clientId
        }).Build();
        var act = () => new ServiceCollection().AddInvitationAuthentication(
            settings, new HostingEnvironment { EnvironmentName = environment });
        act.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData("Development", "http://localhost:3200/cdp-defra-id-stub/.well-known/openid-configuration")]
    [InlineData("Development", "http://cdp-defra-id-stub:3200/cdp-defra-id-stub/.well-known/openid-configuration")]
    [InlineData("Production", "https://identity.example/.well-known/openid-configuration")]
    public void ValidConfigurationSucceeds(string environment, string discovery)
    {
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["InvitationIdentity:DiscoveryUrl"] = discovery,
            ["InvitationIdentity:ClientId"] = "client"
        }).Build();
        var act = () => new ServiceCollection().AddInvitationAuthentication(
            settings, new HostingEnvironment { EnvironmentName = environment });
        act.Should().NotThrow();
    }
}