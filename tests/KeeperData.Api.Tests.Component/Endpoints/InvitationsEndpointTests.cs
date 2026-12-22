using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using FluentAssertions;
using KeeperData.Api.Setup;
using KeeperData.Application;
using KeeperData.Application.Commands.Delegations;
using KeeperData.Application.Queries.Delegations;
using KeeperData.Core.DTOs;
using KeeperData.Core.Exceptions;
using KeeperData.Tests.Common.Utilities;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Moq;

namespace KeeperData.Api.Tests.Component.Endpoints;

public class InvitationsEndpointTests : IDisposable
{
    private const string Id = "39b1fb7b-e705-4670-ad8c-20ddf31dc0f3";
    private const string Issuer = "https://identity.example/";
    private const string Audience = "approved-lis-client";
    private readonly RSA _rsa = RSA.Create(2048);
    private readonly AppWebApplicationFactory _factory;
    private readonly HttpClient _client;
    private readonly Mock<IRequestExecutor> _executor = new();

    public InvitationsEndpointTests()
    {
        _factory = new AppWebApplicationFactory(new Dictionary<string, string?>
        {
            ["InvitationIdentity:DiscoveryUrl"] = "https://identity.example/.well-known/openid-configuration",
            ["InvitationIdentity:ClientId"] = Audience
        });
        _executor.Setup(x => x.ExecuteQuery(
            new GetInvitationQuery(Id, "priya@example.com"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InvitationDetailsDto(new DelegationDto
            {
                Id = Id,
                BusinessId = "C1000001",
                DelegateName = "Priya",
                DelegateEmail = "priya@example.com",
                Role = "delegate",
                Status = "invited"
            }, "Hillside Ltd", []));
        _client = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddInvitationAuthentication(
                new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["InvitationIdentity:DiscoveryUrl"] = "https://identity.example/.well-known/openid-configuration",
                    ["InvitationIdentity:ClientId"] = Audience
                }).Build(),
                new HostingEnvironment { EnvironmentName = "Production" });
            services.AddSingleton(_executor.Object);
            services.PostConfigure<JwtBearerOptions>(InvitationAuthentication.Scheme, options =>
            {
                options.Configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
                options.Configuration.SigningKeys.Add(new RsaSecurityKey(_rsa) { KeyId = "test-key" });
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(options.Configuration);
                options.RefreshOnIssuerKeyNotFound = false;
            });
        })).CreateClient();
    }

    [Fact]
    public async Task ValidSignedIdentityAndServiceCredentialsReturnTheInvitation()
    {
        var response = await Send(Token());
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        (await response.Content.ReadAsStringAsync()).Should().Contain("Hillside Ltd");
        _executor.Verify(x => x.ExecuteQuery(new GetInvitationQuery(Id, "priya@example.com"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task BrowserQueryCannotOverrideTheTokenRecipient()
    {
        await Send(Token(), query: "?accountId=someone-else&email=attacker@example.com");
        _executor.Verify(x => x.ExecuteQuery(new GetInvitationQuery(Id, "priya@example.com"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ServiceCredentialsAloneCannotReadRecipientDetails()
    {
        (await Send(null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        _executor.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task IdentityTokenAloneCannotCallTheService()
    {
        (await Send(Token(), serviceCredentials: false)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        _executor.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("issuer")]
    [InlineData("audience")]
    [InlineData("expired")]
    [InlineData("signature")]
    [InlineData("subject")]
    [InlineData("email")]
    public async Task InvalidIdentityCannotReachTheQuery(string invalid)
    {
        (await Send(Token(invalid))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        _executor.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task MissingOrWrongRecipientInvitationReturns404()
    {
        _executor.Setup(x => x.ExecuteQuery(It.IsAny<GetInvitationQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new NotFoundException("Invitation is not available."));
        (await Send(Token())).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(null, true, 200)]
    [InlineData("missing", true, 401)]
    [InlineData("signature", true, 401)]
    [InlineData("audience", true, 401)]
    [InlineData("issuer", true, 401)]
    [InlineData("expired", true, 401)]
    [InlineData("subject", true, 401)]
    [InlineData("email", true, 401)]
    [InlineData(null, false, 401)]
    public async Task AcceptanceRequiresVerifiedIdentityAndServiceCredentials(string? invalid, bool service, int status)
    {
        _executor.Setup(x => x.ExecuteCommand(It.IsAny<AcceptInvitationCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DelegationDto { Id = Id, BusinessId = "C1", DelegateName = "Priya", DelegateEmail = "priya@example.com", Role = "delegate", Status = "active" });
        _client.DefaultRequestHeaders.Clear();
        if (service) _client.AddBasicApiKey("ApiKey", "integration-test-secret");
        if (invalid != "missing") _client.DefaultRequestHeaders.Add(InvitationAuthentication.TokenHeader, Token(invalid));
        using var response = await _client.PostAsync($"/api/v2/delegations/{Id}/accept?email=attacker@example.com&subject=attacker", null);
        ((int)response.StatusCode).Should().Be(status);
        _executor.Verify(x => x.ExecuteCommand(new AcceptInvitationCommand(Id, "recipient-subject", "priya@example.com"), It.IsAny<CancellationToken>()), status == 200 ? Times.Once() : Times.Never());
    }

    [Theory]
    [InlineData(null, true, 200)]
    [InlineData("missing", true, 401)]
    [InlineData("signature", true, 401)]
    [InlineData("audience", true, 401)]
    [InlineData("issuer", true, 401)]
    [InlineData("expired", true, 401)]
    [InlineData("subject", true, 401)]
    [InlineData("email", true, 401)]
    [InlineData(null, false, 401)]
    public async Task DeclineRequiresVerifiedIdentityAndServiceCredentials(string? invalid, bool service, int status)
    {
        _executor.Setup(x => x.ExecuteCommand(It.IsAny<DeclineInvitationCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DelegationDto { Id = Id, BusinessId = "C1", DelegateName = "Priya", DelegateEmail = "priya@example.com", Role = "delegate", Status = "declined" });
        _client.DefaultRequestHeaders.Clear();
        if (service) _client.AddBasicApiKey("ApiKey", "integration-test-secret");
        if (invalid != "missing") _client.DefaultRequestHeaders.Add(InvitationAuthentication.TokenHeader, Token(invalid));
        using var response = await _client.PostAsync($"/api/v2/delegations/{Id}/decline?email=attacker@example.com&subject=attacker", null);
        ((int)response.StatusCode).Should().Be(status);
        _executor.Verify(x => x.ExecuteCommand(new DeclineInvitationCommand(Id, "recipient-subject", "priya@example.com"), It.IsAny<CancellationToken>()), status == 200 ? Times.Once() : Times.Never());
    }

    [Theory]
    [InlineData(null, true, 200)]
    [InlineData("missing", true, 401)]
    [InlineData("signature", true, 401)]
    [InlineData("audience", true, 401)]
    [InlineData("issuer", true, 401)]
    [InlineData("expired", true, 401)]
    [InlineData("subject", true, 401)]
    [InlineData("email", true, 401)]
    [InlineData(null, false, 401)]
    public async Task ActiveDelegationsRequireVerifiedIdentityAndCannotUseBrowserAccountIds(string? invalid, bool service, int status)
    {
        _executor.Setup(x => x.ExecuteQuery(It.IsAny<GetMyDelegationsQuery>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _client.DefaultRequestHeaders.Clear();
        if (service) _client.AddBasicApiKey("ApiKey", "integration-test-secret");
        if (invalid != "missing") _client.DefaultRequestHeaders.Add(InvitationAuthentication.TokenHeader, Token(invalid));
        using var response = await _client.GetAsync("/api/v2/delegations/mine?subject=attacker&accountId=other");
        ((int)response.StatusCode).Should().Be(status);
        _executor.Verify(x => x.ExecuteQuery(new GetMyDelegationsQuery("recipient-subject"), It.IsAny<CancellationToken>()), status == 200 ? Times.Once() : Times.Never());
    }

    [Fact]
    public async Task UnconfiguredRecipientAuthenticationMakesEveryRecipientOperationUnavailable()
    {
        var schemes = new Mock<Microsoft.AspNetCore.Authentication.IAuthenticationSchemeProvider>();
        var controller = new KeeperData.Api.Controllers.InvitationsController(_executor.Object, schemes.Object);
        var results = new[]
        {
            await controller.GetInvitation(Id, default), await controller.AcceptInvitation(Id, default),
            await controller.DeclineInvitation(Id, default), await controller.MyDelegations(default),
            await controller.GetManagedDelegation(Id, "C1", default),
            await controller.WithdrawInvitation(Id, new KeeperData.Api.Controllers.RequestDtos.Delegations.WithdrawInvitationRequest { BusinessId = "C1" }, default)
        };
        foreach (var result in results)
            result.Should().BeOfType<Microsoft.AspNetCore.Mvc.StatusCodeResult>().Which.StatusCode.Should().Be(503);
        _executor.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(null, true, 200)]
    [InlineData("missing", true, 401)]
    [InlineData("signature", true, 401)]
    [InlineData("audience", true, 401)]
    [InlineData("issuer", true, 401)]
    [InlineData("expired", true, 401)]
    [InlineData("subject", true, 401)]
    [InlineData("email", true, 401)]
    [InlineData(null, false, 401)]
    public async Task ManagementAndWithdrawalBindTheActorToVerifiedIdentity(string? invalid, bool service, int status)
    {
        _executor.Setup(x => x.ExecuteQuery(It.IsAny<GetManagedDelegationQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InvitationDetailsDto(new DelegationDto { Id = Id, BusinessId = "C1", DelegateName = "Tom", DelegateEmail = "tom@example.com", Role = "delegate", Status = "invited" }, "Business", []));
        _executor.Setup(x => x.ExecuteCommand(It.IsAny<WithdrawInvitationCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DelegationDto { Id = Id, BusinessId = "C1", DelegateName = "Tom", DelegateEmail = "tom@example.com", Role = "delegate", Status = "withdrawn" });
        _client.DefaultRequestHeaders.Clear();
        if (service) _client.AddBasicApiKey("ApiKey", "integration-test-secret");
        if (invalid != "missing") _client.DefaultRequestHeaders.Add(InvitationAuthentication.TokenHeader, Token(invalid));
        using var managed = await _client.GetAsync($"/api/v2/delegations/{Id}/manage?businessId=C1&subject=attacker&accountId=holder");
        using var withdrawn = await _client.PostAsJsonAsync($"/api/v2/delegations/{Id}/withdraw", new { businessId = "C1", subject = "attacker", accountId = "holder" });
        ((int)managed.StatusCode).Should().Be(status);
        ((int)withdrawn.StatusCode).Should().Be(status);
        _executor.Verify(x => x.ExecuteQuery(new GetManagedDelegationQuery(Id, "recipient-subject", "C1"), It.IsAny<CancellationToken>()), status == 200 ? Times.Once() : Times.Never());
        _executor.Verify(x => x.ExecuteCommand(new WithdrawInvitationCommand(Id, "recipient-subject", "C1"), It.IsAny<CancellationToken>()), status == 200 ? Times.Once() : Times.Never());
        if (status == 200) { managed.Headers.CacheControl!.NoStore.Should().BeTrue(); withdrawn.Headers.CacheControl!.NoStore.Should().BeTrue(); }
    }

    private string Token(string? invalid = null)
    {
        var key = invalid == "signature" ? new RsaSecurityKey(RSA.Create(2048)) : new RsaSecurityKey(_rsa);
        key.KeyId = "test-key";
        var claims = new List<Claim>();
        if (invalid != "subject") claims.Add(new Claim("sub", "recipient-subject"));
        if (invalid != "email") claims.Add(new Claim("email", "priya@example.com"));
        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            invalid == "issuer" ? "https://another.example/" : Issuer,
            invalid == "audience" ? "another-client" : Audience,
            claims,
            DateTime.UtcNow.AddHours(-2),
            invalid == "expired" ? DateTime.UtcNow.AddMinutes(-5) : DateTime.UtcNow.AddMinutes(5),
            new SigningCredentials(key, SecurityAlgorithms.RsaSha256)));
    }

    private Task<HttpResponseMessage> Send(string? token, bool serviceCredentials = true, string query = "")
    {
        _client.DefaultRequestHeaders.Clear();
        if (serviceCredentials) _client.AddBasicApiKey("ApiKey", "integration-test-secret");
        if (token is not null) _client.DefaultRequestHeaders.Add(InvitationAuthentication.TokenHeader, token);
        return _client.GetAsync($"/api/v2/delegations/{Id}{query}");
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
        _rsa.Dispose();
        GC.SuppressFinalize(this);
    }
}