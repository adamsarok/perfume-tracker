namespace PerfumeTracker.Server.Features.CQRS;

// The outbox only knows the concrete event type after deserialization.
public interface IEventHandler {
	Task HandleEvent(IUserNotification notification, CancellationToken cancellationToken);
}

public interface IEventHandler<in T> : IEventHandler where T : IUserNotification {
	Task Handle(T notification, CancellationToken cancellationToken);

	Task IEventHandler.HandleEvent(IUserNotification notification, CancellationToken cancellationToken)
		=> Handle((T)notification, cancellationToken);
}

public sealed class EventDispatcher(IServiceProvider services) {
	public async Task Publish(IUserNotification notification, CancellationToken cancellationToken) {
		var contract = typeof(IEventHandler<>).MakeGenericType(notification.GetType());
		// Handlers share the message scope and its DbContext.
		foreach (var handler in services.GetServices(contract).Cast<IEventHandler>()) {
			await handler.HandleEvent(notification, cancellationToken);
		}
	}
}
