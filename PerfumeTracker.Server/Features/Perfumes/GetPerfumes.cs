using PerfumeTracker.Server.Features.Auth;
using PerfumeTracker.Server.Features.Common;
using PerfumeTracker.Server.Features.Perfumes.Extensions;

namespace PerfumeTracker.Server.Features.Perfumes;

public record GetPerfumesWithWornQuery(string? FullText = null, bool MlGreaterZero = false) : IQuery<List<PerfumeWithWornStatsDto>>;
public class GetPerfumesWithWornEndpoint : ICarterModule {
	public void AddRoutes(IEndpointRouteBuilder app) {
		app.MapGet("/api/perfumes/fulltext/{fulltext}", async (string fulltext, IQueryHandler<GetPerfumesWithWornQuery, List<PerfumeWithWornStatsDto>> handler, CancellationToken cancellationToken) =>
			await handler.Handle(new GetPerfumesWithWornQuery(fulltext), cancellationToken))
			.WithTags("Perfumes")
			.WithName("GetPerfumesFulltext")
			.RequireAuthorization(Policies.READ);
		app.MapGet("/api/perfumes", async (IQueryHandler<GetPerfumesWithWornQuery, List<PerfumeWithWornStatsDto>> handler, CancellationToken cancellationToken, bool? mlGreaterZero = null) =>
			await handler.Handle(new GetPerfumesWithWornQuery(null, mlGreaterZero ?? false), cancellationToken))
			.WithTags("Perfumes")
			.WithName("GetPerfumes")
			.RequireAuthorization(Policies.READ);

	}
}

public class GetPerfumesWithWornHandler(PerfumeTrackerContext context, IPresignedUrlService presignedUrlService, IUserProfileService userProfileService)
	: IQueryHandler<GetPerfumesWithWornQuery, List<PerfumeWithWornStatsDto>> {
	public async Task<List<PerfumeWithWornStatsDto>> Handle(GetPerfumesWithWornQuery request, CancellationToken cancellationToken) {
		var settings = await userProfileService.GetCurrentUserProfile(cancellationToken);
		var normalized = request.FullText?.Trim();
		var hasQuery = !string.IsNullOrWhiteSpace(normalized);
		var tsQuery = hasQuery
			? string.Join(" & ", normalized!
				.Split(' ', StringSplitOptions.RemoveEmptyEntries)
				.Select(t => $"{t}:*"))
			: "";
		return await context
			.Perfumes
			.Include(x => x.PerfumeEvents)
			.Include(x => x.PerfumeTags)
			.ThenInclude(x => x.Tag)
			.Include(x => x.PerfumeRatings)
			.Where(p => (!hasQuery
				|| p.FullText.Matches(EF.Functions.ToTsQuery("simple", tsQuery))
				|| p.PerfumeTags.Any(pt
					 => EF.Functions.ILike(pt.Tag.TagName, $"%{normalized}%")))
				&& (!request.MlGreaterZero || p.Ml > 0)
			)
			.Select(p => p.ToPerfumeWithWornStatsDto(settings, presignedUrlService))
			.AsSplitQuery()
			.AsNoTracking()
			.ToListAsync(cancellationToken);
	}
}
