using Microsoft.Extensions.DependencyInjection;
using PerfumeTracker.Server.Features.CQRS;

namespace PerfumeTracker.xTests.Tests;

public class EventDispatcherTests {
	private record Notification(Guid UserId) : IUserNotification;

	private sealed class Handler(Func<Notification, CancellationToken, Task> action) : IEventHandler<Notification> {
		public Task Handle(Notification notification, CancellationToken cancellationToken) => action(notification, cancellationToken);
	}

	[Fact]
	public async Task Publish_AwaitsHandlersInOrderAndForwardsToken() {
		var notification = new Notification(Guid.NewGuid());
		using var source = new CancellationTokenSource();
		var calls = new List<int>();
		using var services = new ServiceCollection()
			.AddSingleton<IEventHandler<Notification>>(new Handler(async (evt, token) => {
				Assert.Same(notification, evt);
				Assert.Equal(source.Token, token);
				await Task.Yield();
				calls.Add(1);
			}))
			.AddSingleton<IEventHandler<Notification>>(new Handler((_, _) => {
				calls.Add(2);
				return Task.CompletedTask;
			})).BuildServiceProvider();

		await new EventDispatcher(services).Publish(notification, source.Token);
		Assert.Equal([1, 2], calls);
	}

	[Fact]
	public async Task Publish_PropagatesFailureToOutboxAndStopsDelivery() {
		var failure = new InvalidOperationException();
		using var services = new ServiceCollection()
			.AddSingleton<IEventHandler<Notification>>(new Handler((_, _) => Task.FromException(failure)))
			.AddSingleton<IEventHandler<Notification>>(new Handler((_, _) => throw new Exception("Unexpected delivery")))
			.BuildServiceProvider();

		var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
			new EventDispatcher(services).Publish(new Notification(Guid.NewGuid()), CancellationToken.None));
		Assert.Same(failure, error);
	}
}
