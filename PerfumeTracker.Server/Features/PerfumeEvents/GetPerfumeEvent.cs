using PerfumeTracker.Server.Features.Auth;

namespace PerfumeTracker.Server.Features.Perfumes;

public record GetPerfumeEventQuery(Guid Id) : IQuery<PerfumeEvent>;
public class GetPerfumeEventEndpoint : ICarterModule {
	public void AddRoutes(IEndpointRouteBuilder app) {
		app.MapGet("/api/perfume-events/{id}", async (Guid id, IQueryHandler<GetPerfumeEventQuery, PerfumeEvent> handler, CancellationToken cancellationToken) => {
			return await handler.Handle(new GetPerfumeEventQuery(id), cancellationToken);
		})
			.WithTags("PerfumeEvents")
			.WithName("GetPerfumeEvent")
			.RequireAuthorization(Policies.READ);
	}
}
public class GetPerfumeEventHandler(PerfumeTrackerContext context)
		: IQueryHandler<GetPerfumeEventQuery, PerfumeEvent> {
	public async Task<PerfumeEvent> Handle(GetPerfumeEventQuery request, CancellationToken cancellationToken) {
		return await context.PerfumeEvents.FindAsync([request.Id], cancellationToken) ?? throw new NotFoundException("PerfumeEvents", request.Id);
	}
}