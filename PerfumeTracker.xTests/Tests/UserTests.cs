using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PerfumeTracker.Server.Features.Common.Services;
using PerfumeTracker.Server.Features.CQRS;
using PerfumeTracker.Server.Features.Users;
using PerfumeTracker.xTests.Fixture;
using System.Net.Http.Json;

namespace PerfumeTracker.xTests.Tests;

[CollectionDefinition("User Tests")]
public class UserCollection : ICollectionFixture<UserFixture>;

public class UserFixture : DbFixture {
	public UserFixture() : base() { }

	public async override Task SeedTestData(PerfumeTrackerContext context) {
		await Task.CompletedTask;
	}
}

[Collection("User Tests")]
public class UserTests {
	private readonly UserFixture _fixture;

	public UserTests(UserFixture fixture) {
		_fixture = fixture;
	}

	[Fact]
	public async Task RegisterUser_InvalidEmailReturnsFieldError() {
		using var client = _fixture.Factory.CreateClient();
		using var response = await client.PostAsJsonAsync("/api/identity/account/register",
			new RegisterUserCommand("test", "invalid", "password", "invite"), TestContext.Current.CancellationToken);
		Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
		var body = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(TestContext.Current.CancellationToken);
		Assert.True(body.GetProperty("errors").GetProperty("Email").GetArrayLength() > 0);
	}

	[Fact]
	public async Task RegisterUser_ResolvedHandlerValidatesBeforeExecution() {
		using var scope = _fixture.Factory.Services.CreateScope();
		var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<RegisterUserCommand, Unit>>();
		var command = new RegisterUserCommand("test", "invalid", "password", "invite");
		var error = await Assert.ThrowsAsync<FluentValidation.ValidationException>(() =>
			handler.Handle(command, CancellationToken.None));
		Assert.Contains(error.Errors, e => e.PropertyName == nameof(command.Email));
	}

	[Fact]
	public async Task GetCurrentUserXP_ReturnsXP() {
		using var scope = _fixture.Factory.Services.CreateScope();
		var context = scope.ServiceProvider.GetRequiredService<PerfumeTrackerContext>();

		var xpService = scope.ServiceProvider.GetRequiredService<IXPService>();
		var handler = new GetCurrentUserXPHandler(context, xpService);
		var result = await handler.Handle(new UserXPQuery(), CancellationToken.None);
		Assert.NotNull(result);
	}

	[Fact]
	public async Task RegisterUser() {
		using var scope = _fixture.Factory.Services.CreateScope();
		var context = scope.ServiceProvider.GetRequiredService<PerfumeTrackerContext>();

		var inviteHandler = new CreateInviteHandler(context);
		const string test2Mail = "test2@user.com";
		var inviteResult = await inviteHandler.Handle(new CreateInviteCommand(test2Mail), CancellationToken.None);
		var createUser = scope.ServiceProvider.GetRequiredService<ICreateUser>();
		var configuration = scope.ServiceProvider.GetRequiredService<IOptions<UserConfiguration>>();
		var registerHandler = new RegisterUserHandler(createUser, configuration, context);
		var registerCommand = new RegisterUserCommand("TestUser2", test2Mail, "abc123DEF_-y-98756123", inviteResult.InviteCode.ToString());
		await registerHandler.Handle(registerCommand, CancellationToken.None);
		var userManager = scope.ServiceProvider.GetRequiredService<UserManager<PerfumeIdentityUser>>();
		var result = await userManager.FindByEmailAsync(test2Mail);
		Assert.NotNull(result);
		await userManager.DeleteAsync(result);
	}
}

