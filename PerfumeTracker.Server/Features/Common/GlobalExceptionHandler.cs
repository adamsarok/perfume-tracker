using Microsoft.AspNetCore.Diagnostics;

namespace PerfumeTracker.Server.Features.Common;

public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler {
	public async ValueTask<bool> TryHandleAsync(
		HttpContext httpContext,
		Exception exception,
		CancellationToken cancellationToken) {
		if (exception is ValidationException validation) {
			var errors = validation.Errors.GroupBy(e => e.PropertyName)
				.ToDictionary(group => group.Key, group => group.Select(e => e.ErrorMessage).ToArray());
			await Results.ValidationProblem(errors, instance: httpContext.Request.Path,
				extensions: new Dictionary<string, object?> { ["traceId"] = httpContext.TraceIdentifier })
				.ExecuteAsync(httpContext);
			return true;
		}

		logger.LogError(
			exception, "Exception occurred: {Message} at {Time}", exception.Message, DateTime.UtcNow);

		(string Detail, string Title, int StatusCode) details = exception switch {
			UnauthorizedException => (
				exception.Message,
				exception.GetType().Name,
				StatusCodes.Status401Unauthorized
			),
			BadRequestException => (
				exception.Message,
				exception.GetType().Name,
				StatusCodes.Status400BadRequest
			),
			NotFoundException => (
				exception.Message,
				exception.GetType().Name,
				StatusCodes.Status404NotFound
			),
			_ => (
				exception.Message,
				exception.GetType().Name,
				StatusCodes.Status500InternalServerError
			)
		};
		httpContext.Response.StatusCode = details.StatusCode;
		var problemDetails = new ProblemDetails {
			Title = details.Title,
			Detail = details.Detail,
			Status = details.StatusCode,
			Instance = httpContext.Request.Path
		};
		problemDetails.Extensions.Add("traceId", httpContext.TraceIdentifier);
		await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);
		return true;
	}
}
