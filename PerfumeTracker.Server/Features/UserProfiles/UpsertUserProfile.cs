
using PerfumeTracker.Server.Features.Auth;
using PerfumeTracker.Server.Features.Common;
namespace PerfumeTracker.Server.Features.UserProfiles;

public record class UpsertUserProfileCommand(UserProfile UserProfile) : ICommand<UserProfile>;
public class UpsertUserProfileValidator : AbstractValidator<UpsertUserProfileCommand> {
	public UpsertUserProfileValidator() {
		RuleFor(x => x.UserProfile).NotNull();
		RuleFor(x => x.UserProfile.DayFilter).InclusiveBetween(0, 365);
		RuleFor(x => x.UserProfile.Id).NotNull();
		RuleFor(x => x.UserProfile.MinimumRating).InclusiveBetween(0, 10);
		RuleFor(x => x.UserProfile.SprayAmountFullSizeMl).InclusiveBetween(0, 10);
		RuleFor(x => x.UserProfile.SprayAmountSamplesMl).InclusiveBetween(0, 10);
		RuleFor(x => x.UserProfile.Timezone).Must(x => {
			if (string.IsNullOrWhiteSpace(x)) return true;
			try {
				TimeZoneInfo tzi2 = TimeZoneInfo.FindSystemTimeZoneById(x);
			} catch {
				return false;
			}
			return true;
		});
	}
}
public class UpsertUserProfilesModule : ICarterModule {
	public void AddRoutes(IEndpointRouteBuilder app) {
		app.MapPut("/api/user-profiles", async (UserProfile userProfile, ICommandHandler<UpsertUserProfileCommand, UserProfile> handler, CancellationToken cancellationToken) =>
			await handler.Handle(new UpsertUserProfileCommand(userProfile), cancellationToken))
			.WithTags("UserProfiles")
			.WithName("UpsertUserProfile")
			.RequireAuthorization(Policies.WRITE);
	}
}

public class UpsertUserProfileHandler(PerfumeTrackerContext context, IUserProfileService userProfileService) : ICommandHandler<UpsertUserProfileCommand, UserProfile> {
	public async Task<UserProfile> Handle(UpsertUserProfileCommand request, CancellationToken cancellationToken) {
		var profile = request.UserProfile;
		profile.PreferredRecommendationStrategies = profile.PreferredRecommendationStrategies.Distinct().ToList();
		var found = await context.UserProfiles.FirstOrDefaultAsync(cancellationToken);
		if (found != null) {
			context.Entry(found).CurrentValues.SetValues(profile);
		} else {
			await context.UserProfiles.AddAsync(profile, cancellationToken);
		}
		await context.SaveChangesAsync(cancellationToken);
		userProfileService.InvalidateCache();
		return found ?? profile;
	}
}