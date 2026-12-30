using Microsoft.Extensions.DependencyInjection;
using PerfumeTracker.Server.Features.CQRS;
using PerfumeTracker.Server.Features.Perfumes;

namespace PerfumeTracker.xTests.Tests;

public class EventDispatcherTests {
	private sealed class PerfumeAddedHandler : IEventHandler<PerfumeAddedNotification> {
		public List<PerfumeAddedNotification> Received { get; } = [];

		public Task Handle(PerfumeAddedNotification notification, CancellationToken cancellationToken) {
			Received.Add(notification);
			return Task.CompletedTask;
		}
	}

	[Fact]
	public async Task Publish_InterfaceTypedNotificationResolvesConcreteHandler() {
		IUserNotification notification = new PerfumeAddedNotification(Guid.NewGuid(), Guid.NewGuid());
		var handler = new PerfumeAddedHandler();
		using var services = new ServiceCollection()
			.AddSingleton<IEventHandler<PerfumeAddedNotification>>(handler)
			.BuildServiceProvider();

		await new EventDispatcher(services).Publish(notification, TestContext.Current.CancellationToken);

		Assert.Same(notification, Assert.Single(handler.Received));
	}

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
