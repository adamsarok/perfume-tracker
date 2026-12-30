using PerfumeTracker.Server.Features.Auth;
using PerfumeTracker.Server.Features.Common;
using PerfumeTracker.Server.Features.Outbox;
using PerfumeTracker.Server.Startup;
using static PerfumeTracker.Server.Models.PerfumeEvent;

namespace PerfumeTracker.Server.Features.PerfumeEvents;

public record PerfumeEventUploadDto(Guid PerfumeId, DateTime? WornOn, PerfumeEventType Type, decimal? Amount, Guid? RecommendationId);
public record AddPerfumeEventCommand(PerfumeEventUploadDto Dto) : ICommand<PerfumeEventDownloadDto>;
public record PerfumeEventAddedNotification(Guid PerfumeEventId, Guid PerfumeId, Guid UserId, PerfumeEvent.PerfumeEventType Type) : IUserNotification;
public record PerfumeRecommendationAcceptedNotification(Guid RecommendationId, Guid UserId) : IUserNotification;
public class AddPerfumeEventCommandValidator : AbstractValidator<AddPerfumeEventCommand> {
	public AddPerfumeEventCommandValidator() {
		RuleFor(x => x.Dto.PerfumeId).NotEmpty();
		RuleFor(x => x.Dto.Type).IsInEnum();
	}
}
public class AddPerfumeEventEndpoint : ICarterModule {
	public void AddRoutes(IEndpointRouteBuilder app) {
		app.MapPost("/api/perfume-events", async (PerfumeEventUploadDto dto, ICommandHandler<AddPerfumeEventCommand, PerfumeEventDownloadDto> handler, CancellationToken cancellationToken) => {
			var result = await handler.Handle(new AddPerfumeEventCommand(dto), cancellationToken);
			return Results.CreatedAtRoute("GetPerfumeEvent", new { id = result.Id }, result);
		}).WithTags("PerfumeWorns")
			.WithName("PostPerfumeWorn")
			.RequireAuthorization(Policies.WRITE);
	}
}
public class AddPerfumeEventHandler(PerfumeTrackerContext context, ISideEffectQueue queue, IUserProfileService userProfileService) : ICommandHandler<AddPerfumeEventCommand, PerfumeEventDownloadDto> {
	public async Task<PerfumeEventDownloadDto> Handle(AddPerfumeEventCommand request, CancellationToken cancellationToken) {
		var userId = context.TenantProvider?.GetCurrentUserId() ?? throw new TenantNotSetException();
		var evt = new PerfumeEvent() {
			AmountMl = request.Dto.Amount ?? 0,
			PerfumeId = request.Dto.PerfumeId,
			EventDate = request.Dto.WornOn ?? DateTime.UtcNow,
			Type = request.Dto.Type
		};
		context.PerfumeEvents.Add(evt);
		var perfume = await context
			.Perfumes
			.Include(x => x.PerfumeEvents)
			.FirstOrDefaultAsync(x => x.Id == evt.PerfumeId, cancellationToken) ?? throw new NotFoundException("Perfumes", evt.PerfumeId);
		List<OutboxMessage> messages = [];
		messages.Add(OutboxMessage.From(new PerfumeEventAddedNotification(evt.Id, evt.PerfumeId, userId, evt.Type)));
		if (evt.Type == PerfumeEventType.Worn)
			await HandleWorn(messages, context, evt, perfume!, request, userId, cancellationToken);

		await context.OutboxMessages.AddRangeAsync(messages, cancellationToken);
		perfume.MlLeft = Math.Max(0, perfume.PerfumeEvents.Sum(e => e.AmountMl));
		await context.SaveChangesAsync(cancellationToken);
		foreach (var message in messages) {
			queue.Enqueue(message);
		}
		return evt.Adapt<PerfumeEventDownloadDto>();
	}

	async Task HandleWorn(List<OutboxMessage> messages, PerfumeTrackerContext context, PerfumeEvent evt, Perfume perfume,
			AddPerfumeEventCommand request, Guid userId, CancellationToken cancellationToken) {
		perfume.WearCount += 1;
		if (perfume.LastWorn == null || evt.EventDate > perfume.LastWorn) // we can log backdated wear events, which are older than last wear
			perfume.LastWorn = evt.EventDate;

		if (evt.AmountMl == 0) {
			var settings = await userProfileService.GetCurrentUserProfile(cancellationToken);
			evt.AmountMl = -settings.SprayAmountForBottleSize(perfume.Ml);
		}
		if (request.Dto.RecommendationId == null) return;
		var recommendation = await context.PerfumeRecommendations.FindAsync(request.Dto.RecommendationId);
		if (recommendation != null && !recommendation.IsAccepted) {
			messages.Add(OutboxMessage.From(new PerfumeRecommendationAcceptedNotification(recommendation.Id, userId)));
			recommendation.IsAccepted = true;
			Diagnostics.RecommendationsAcceptedCounter.Add(1, new KeyValuePair<string, object?>("recommendation.strategy", recommendation.Strategy.ToString()));
		}
	}
}
