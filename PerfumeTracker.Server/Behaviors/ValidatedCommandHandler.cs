namespace PerfumeTracker.Server.Behaviors;

public sealed class ValidatedCommandHandler<TCommand, TResponse, THandler>(
	THandler handler, IEnumerable<IValidator<TCommand>> validators) : ICommandHandler<TCommand, TResponse>
	where TCommand : ICommand<TResponse>
	where THandler : ICommandHandler<TCommand, TResponse> {

	public async Task<TResponse> Handle(TCommand command, CancellationToken cancellationToken) {
		var results = await Task.WhenAll(validators.Select(v =>
			v.ValidateAsync(new ValidationContext<TCommand>(command), cancellationToken)));
		var errors = results.SelectMany(result => result.Errors).ToList();
		if (errors.Count > 0) throw new ValidationException(errors);
		return await handler.Handle(command, cancellationToken);
	}
}
