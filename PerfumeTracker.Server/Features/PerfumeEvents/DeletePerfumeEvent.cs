using PerfumeTracker.Server.Features.Auth;

namespace PerfumeTracker.Server.Features.PerfumeEvents;

public record DeletePerfumeEventCommand(Guid Id) : ICommand<PerfumeEventDownloadDto>;
public class DeletePerfumeEventEndpoint : ICarterModule {
	public void AddRoutes(IEndpointRouteBuilder app) {
		app.MapDelete("/api/perfume-events/{id}", async (Guid id, ICommandHandler<DeletePerfumeEventCommand, PerfumeEventDownloadDto> handler, CancellationToken cancellationToken) => {
			await handler.Handle(new DeletePerfumeEventCommand(id), cancellationToken);
			return Results.NoContent();
		}).WithTags("PerfumeWorns")
		.WithName("DeletePerfumeWorn")
		.RequireAuthorization(Policies.WRITE);
	}
}

public class DeletePerfumeEventHandler(PerfumeTrackerContext context) : ICommandHandler<DeletePerfumeEventCommand, PerfumeEventDownloadDto> {
	public async Task<PerfumeEventDownloadDto> Handle(DeletePerfumeEventCommand request, CancellationToken cancellationToken) {
		var w = await context.PerfumeEvents.FindAsync([request.Id], cancellationToken) ?? throw new NotFoundException("PerfumeEvents", request.Id);
		w.IsDeleted = true;
		var perfume = await context.Perfumes.FindAsync([w.PerfumeId], cancellationToken) ?? throw new NotFoundException("Perfumes", w.PerfumeId);
		perfume.WearCount = Math.Max(0, perfume.WearCount - 1);
		perfume.LastWorn = await context.PerfumeEvents
			.Where(e => e.PerfumeId == w.PerfumeId && !e.IsDeleted && e.Type == PerfumeEvent.PerfumeEventType.Worn)
			.MaxAsync(e => (DateTime?)e.EventDate, cancellationToken);
		await context.SaveChangesAsync(cancellationToken);
		return w.Adapt<PerfumeEventDownloadDto>();
	}
}