using PerfumeTracker.Server.Behaviors;

namespace PerfumeTracker.Server.Features.CQRS;

public static class HandlerRegistration {
	public static IServiceCollection AddFeatureHandlers(this IServiceCollection services) {
		services.AddScoped<EventDispatcher>();
		foreach (var type in typeof(HandlerRegistration).Assembly.GetTypes().Where(t => t.IsClass && !t.IsAbstract && !t.ContainsGenericParameters)) {
			foreach (var contract in type.GetInterfaces().Where(i => i.IsGenericType)) {
				var definition = contract.GetGenericTypeDefinition();
				if (definition == typeof(ICommandHandler<,>)) {
					services.AddScoped(type);
					var decorator = typeof(ValidatedCommandHandler<,,>).MakeGenericType(
						contract.GenericTypeArguments[0], contract.GenericTypeArguments[1], type);
					services.AddScoped(contract, decorator);
				} else if (definition == typeof(IQueryHandler<,>) ||
					definition == typeof(IEventHandler<>) || definition == typeof(IValidator<>)) {
					services.AddScoped(contract, type);
				}
			}
		}
		return services;
	}
}
