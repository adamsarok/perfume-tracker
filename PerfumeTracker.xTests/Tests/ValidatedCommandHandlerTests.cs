using FluentValidation;
using Moq;
using PerfumeTracker.Server.Behaviors;
using PerfumeTracker.Server.Features.CQRS;

namespace PerfumeTracker.xTests.Tests;

public record TestCommand(string Name) : ICommand<string>;

public class ValidatedCommandHandlerTests {
	private readonly Mock<ICommandHandler<TestCommand, string>> handler = new();

	private ValidatedCommandHandler<TestCommand, string, ICommandHandler<TestCommand, string>> CreateHandler(
		params IValidator<TestCommand>[] validators) => new(handler.Object, validators);

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ValidCommand_ForwardsCommandAndCancellationToken(bool withValidator) {
		using var source = new CancellationTokenSource();
		var command = new TestCommand("test");
		handler.Setup(h => h.Handle(command, source.Token)).ReturnsAsync("success");
		var validator = new InlineValidator<TestCommand>();
		validator.RuleFor(c => c.Name).NotEmpty();
		var sut = withValidator ? CreateHandler(validator) : CreateHandler();

		Assert.Equal("success", await sut.Handle(command, source.Token));
		handler.Verify(h => h.Handle(command, source.Token), Times.Once);
	}

	[Fact]
	public async Task InvalidCommand_CollectsErrorsWithoutCallingHandler() {
		var first = new InlineValidator<TestCommand>();
		first.RuleFor(c => c.Name).NotEmpty();
		var second = new InlineValidator<TestCommand>();
		second.RuleFor(c => c.Name).MinimumLength(2);

		var error = await Assert.ThrowsAsync<ValidationException>(() =>
			CreateHandler(first, second).Handle(new TestCommand(""), CancellationToken.None));
		Assert.Equal(2, error.Errors.Count());
		handler.VerifyNoOtherCalls();
	}
}
