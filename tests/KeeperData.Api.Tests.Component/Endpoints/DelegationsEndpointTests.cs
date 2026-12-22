using FluentAssertions;
using KeeperData.Application.Commands.Delegations;
using KeeperData.Application.Queries.Delegations;
using KeeperData.Core.DTOs;
using KeeperData.Core.Exceptions;
using KeeperData.Tests.Common.Utilities;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using System.Net;
using System.Net.Http.Json;

namespace KeeperData.Api.Tests.Component.Endpoints;

public class DelegationsEndpointTests : IClassFixture<AppTestFixture>
{
    private readonly Mock<KeeperData.Application.IRequestExecutor> _executor = new();
    private readonly HttpClient _client;

    public DelegationsEndpointTests(AppTestFixture fixture)
    {
        _client = fixture.AppWebApplicationFactory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton(_executor.Object))).CreateClient();
    }

    [Fact]
    public async Task CreateDelegation_WithNoCredentials_Returns401()
    {
        var response = await PostAsync();

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CreateDelegation_DispatchesTheTrimmedRequestAndReturns201()
    {
        _client.AddBasicApiKey("ApiKey", "integration-test-secret");
        _executor
            .Setup(x => x.ExecuteCommand(
                It.Is<CreateDelegationCommand>(c =>
                    c.DelegatorAccountId == "account-id" &&
                    c.BusinessId == "C1000001" &&
                    c.DelegateName == "Tom Brown" &&
                    c.DelegateEmail == "tom@example.com" &&
                    c.CphNumbers.Single() == "12/345/0001"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DelegationDto
            {
                Id = "delegation-id",
                BusinessId = "C1000001",
                DelegateName = "Tom Brown",
                DelegateEmail = "tom@example.com",
                Role = "delegate",
                Status = "invited"
            });

        var response = await PostAsync();

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        (await response.Content.ReadFromJsonAsync<DelegationDto>())!.Status.Should().Be("invited");
    }

    [Theory]
    [InlineData("forbidden", HttpStatusCode.Forbidden)]
    [InlineData("conflict", HttpStatusCode.Conflict)]
    [InlineData("domain", HttpStatusCode.BadRequest)]
    public async Task CreateDelegation_WhenRefused_ReturnsTheMatchingStatus(string kind, HttpStatusCode expected)
    {
        _client.AddBasicApiKey("ApiKey", "integration-test-secret");
        _executor
            .Setup(x => x.ExecuteCommand(It.IsAny<CreateDelegationCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(kind switch
            {
                "forbidden" => new ForbiddenException("no"),
                "conflict" => new ConflictException("no"),
                _ => new DomainException("no")
            });

        var response = await PostAsync();

        response.StatusCode.Should().Be(expected);
    }

    [Fact]
    public async Task GetDelegations_WithNoCredentials_Returns401()
    {
        var response = await _client.GetAsync("/api/v2/delegations?accountId=account-id&businessId=C1000001");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("?accountId=account-id&businessId=C1000001", "account-id", "C1000001")]
    [InlineData("", "", "")]
    public async Task GetDelegations_DispatchesTheQuery(string query, string accountId, string businessId)
    {
        _client.AddBasicApiKey("ApiKey", "integration-test-secret");
        _executor
            .Setup(x => x.ExecuteQuery(new GetDelegationsQuery(accountId, businessId), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new DelegationDto
            {
                Id = "delegation-id",
                BusinessId = "C1000001",
                DelegateName = "Tom Brown",
                DelegateEmail = "tom@example.com",
                Role = "delegate",
                Status = "invited"
            }]);

        var result = await _client.GetFromJsonAsync<List<DelegationDto>>("/api/v2/delegations" + query);

        result.Should().ContainSingle().Which.DelegateName.Should().Be("Tom Brown");
    }

    [Fact]
    public async Task GetDelegations_WhenForbidden_Returns403()
    {
        _client.AddBasicApiKey("ApiKey", "integration-test-secret");
        _executor
            .Setup(x => x.ExecuteQuery(It.IsAny<GetDelegationsQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ForbiddenException("no"));

        var response = await _client.GetAsync("/api/v2/delegations?accountId=account-id&businessId=C1000001");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetPeopleWithAccess_WithNoCredentials_Returns401()
    {
        var response = await _client.GetAsync("/api/v2/delegations/people?accountId=account-id&businessId=C1000001");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("?accountId=account-id&businessId=C1000001", "account-id", "C1000001")]
    [InlineData("", "", "")]
    public async Task GetPeopleWithAccess_DispatchesTheQuery(string query, string accountId, string businessId)
    {
        _client.AddBasicApiKey("ApiKey", "integration-test-secret");
        _executor
            .Setup(x => x.ExecuteQuery(new GetPeopleWithAccessQuery(accountId, businessId), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new PersonWithAccessDto
            {
                Name = "Jane Farmer",
                Email = "jane@example.com",
                Role = "cph-holder",
                Status = "active"
            }]);

        var result = await _client.GetFromJsonAsync<List<PersonWithAccessDto>>("/api/v2/delegations/people" + query);

        result.Should().ContainSingle().Which.Role.Should().Be("cph-holder");
    }

    [Fact]
    public async Task GetPeopleWithAccess_WhenForbidden_Returns403()
    {
        _client.AddBasicApiKey("ApiKey", "integration-test-secret");
        _executor
            .Setup(x => x.ExecuteQuery(It.IsAny<GetPeopleWithAccessQuery>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ForbiddenException("no"));

        var response = await _client.GetAsync("/api/v2/delegations/people?accountId=account-id&businessId=C1000001");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CreateDelegation_WithARole_DispatchesIt()
    {
        _client.AddBasicApiKey("ApiKey", "integration-test-secret");
        _executor
            .Setup(x => x.ExecuteCommand(It.Is<CreateDelegationCommand>(c => c.Role == "keeper-administrator"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DelegationDto
            {
                Id = "delegation-id",
                BusinessId = "C1000001",
                DelegateName = "Tom Brown",
                DelegateEmail = "tom@example.com",
                Role = "keeper-administrator",
                Status = "invited"
            });

        var response = await _client.PostAsJsonAsync("/api/v2/delegations", new
        {
            delegatorAccountId = "account-id",
            businessId = "C1000001",
            delegateName = "Tom Brown",
            delegateEmail = "tom@example.com",
            role = " keeper-administrator ",
            cphNumbers = new[] { "12/345/0001" }
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task CreateDelegation_WithNoRole_DispatchesDelegate()
    {
        _client.AddBasicApiKey("ApiKey", "integration-test-secret");
        _executor
            .Setup(x => x.ExecuteCommand(It.Is<CreateDelegationCommand>(c => c.Role == "delegate"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DelegationDto
            {
                Id = "delegation-id",
                BusinessId = "C1000001",
                DelegateName = "Tom Brown",
                DelegateEmail = "tom@example.com",
                Role = "delegate",
                Status = "invited"
            });

        (await PostAsync()).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task CheckAppointment_WithNoCredentials_Returns401()
    {
        var response = await _client.PostAsJsonAsync("/api/v2/delegations/eligibility", new { });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CheckAppointment_DispatchesTheTrimmedRequestAndReturnsTheAnswer()
    {
        _client.AddBasicApiKey("ApiKey", "integration-test-secret");
        _executor
            .Setup(x => x.ExecuteCommand(
                new CheckAppointmentCommand("account-id", "C1000001", "Tom Brown", "tom@example.com", "keeper-administrator"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AppointmentCheckDto { Eligible = false, Reason = "existing" });

        var response = await _client.PostAsJsonAsync("/api/v2/delegations/eligibility", new
        {
            appointerAccountId = "account-id",
            businessId = "C1000001",
            name = " Tom Brown ",
            email = " tom@example.com ",
            role = "keeper-administrator"
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<AppointmentCheckDto>();
        result.Should().BeEquivalentTo(new { Eligible = false, Reason = "existing" });
    }

    [Fact]
    public async Task CheckAppointment_WhenForbidden_Returns403()
    {
        _client.AddBasicApiKey("ApiKey", "integration-test-secret");
        _executor
            .Setup(x => x.ExecuteCommand(It.IsAny<CheckAppointmentCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ForbiddenException("no"));

        var response = await _client.PostAsJsonAsync("/api/v2/delegations/eligibility", new
        {
            appointerAccountId = "account-id",
            businessId = "C1000001",
            name = "Tom Brown",
            email = "tom@example.com",
            role = "delegate"
        });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ChangeRole_WithNoCredentials_Returns401()
    {
        var response = await _client.PutAsJsonAsync("/api/v2/delegations/delegation-id/role", new { });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ChangeRole_DispatchesTheRequestAndReturnsTheNewRoles()
    {
        _client.AddBasicApiKey("ApiKey", "integration-test-secret");
        _executor
            .Setup(x => x.ExecuteCommand(
                It.Is<ChangeDelegationRoleCommand>(c =>
                    c.DelegationId == "delegation-id" &&
                    c.ActorAccountId == "account-id" &&
                    c.CphNumbers.Single() == "12/345/0001" &&
                    c.Role == "keeper-administrator"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DelegationDto
            {
                Id = "delegation-id",
                BusinessId = "C1000001",
                DelegateName = "Tom Brown",
                DelegateEmail = "tom@example.com",
                Role = "delegate",
                Status = "active",
                KeeperAdministratorCphNumbers = ["12/345/0001"]
            });

        var response = await PutRoleAsync();

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<DelegationDto>())!.KeeperAdministratorCphNumbers.Should().Equal("12/345/0001");
    }

    [Theory]
    [InlineData("forbidden", HttpStatusCode.Forbidden)]
    [InlineData("notfound", HttpStatusCode.NotFound)]
    [InlineData("conflict", HttpStatusCode.Conflict)]
    [InlineData("domain", HttpStatusCode.BadRequest)]
    public async Task ChangeRole_WhenRefused_ReturnsTheMatchingStatus(string kind, HttpStatusCode expected)
    {
        _client.AddBasicApiKey("ApiKey", "integration-test-secret");
        _executor
            .Setup(x => x.ExecuteCommand(It.IsAny<ChangeDelegationRoleCommand>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(kind switch
            {
                "forbidden" => new ForbiddenException("no"),
                "notfound" => new NotFoundException("no"),
                "conflict" => new ConflictException("no"),
                _ => new DomainException("no")
            });

        (await PutRoleAsync()).StatusCode.Should().Be(expected);
    }

    private Task<HttpResponseMessage> PutRoleAsync() => _client.PutAsJsonAsync("/api/v2/delegations/delegation-id/role", new
    {
        actorAccountId = "account-id",
        cphNumbers = new[] { "12/345/0001" },
        role = " keeper-administrator "
    });

    private Task<HttpResponseMessage> PostAsync() => _client.PostAsJsonAsync("/api/v2/delegations", new
    {
        delegatorAccountId = "account-id",
        businessId = "C1000001",
        delegateName = " Tom Brown ",
        delegateEmail = " tom@example.com ",
        cphNumbers = new[] { "12/345/0001" }
    });
}