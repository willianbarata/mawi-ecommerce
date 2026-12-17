using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Mawi.Application.Messaging;
using Mawi.SharedKernel.Results;

namespace Mawi.Application.UnitTests;

public sealed record CreateThing(string Name) : ICommand<Guid>;

public sealed class CreateThingHandler : ICommandHandler<CreateThing, Guid>
{
    public static int Calls { get; set; }

    public Task<Result<Guid>> Handle(CreateThing request, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult<Result<Guid>>(Guid.CreateVersion7());
    }
}

public sealed class CreateThingValidator : AbstractValidator<CreateThing>
{
    public CreateThingValidator() => RuleFor(x => x.Name).NotEmpty().WithMessage("Informe o nome.");
}

public sealed record DeleteThing(Guid Id) : ICommand;

public sealed class DeleteThingHandler : ICommandHandler<DeleteThing>
{
    public Task<Result> Handle(DeleteThing request, CancellationToken cancellationToken) =>
        Task.FromResult(request.Id == Guid.Empty
            ? Result.Failure(Error.NotFound("thing.not_found", "Não encontrado."))
            : Result.Success());
}

public sealed class DispatcherTests
{
    private static IDispatcher BuildDispatcher()
    {
        var services = new ServiceCollection();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddMawiApplication();
        services.AddHandlersFromAssembly(typeof(DispatcherTests).Assembly);
        return services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<IDispatcher>();
    }

    [Fact]
    public async Task Despacha_comando_com_valor()
    {
        var result = await BuildDispatcher().Send(new CreateThing("ok"));

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldNotBe(Guid.Empty);
    }

    [Fact]
    public async Task Validacao_falha_antes_do_handler_com_erro_por_campo()
    {
        CreateThingHandler.Calls = 0;

        var result = await BuildDispatcher().Send(new CreateThing(string.Empty));

        result.IsFailure.ShouldBeTrue();
        result.Error.Type.ShouldBe(ErrorType.Validation);
        result.Error.FieldErrors!["name"].ShouldBe(["Informe o nome."]);
        CreateThingHandler.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task Despacha_comando_sem_valor()
    {
        var dispatcher = BuildDispatcher();

        (await dispatcher.Send(new DeleteThing(Guid.CreateVersion7()))).IsSuccess.ShouldBeTrue();
        (await dispatcher.Send(new DeleteThing(Guid.Empty))).Error.Code.ShouldBe("thing.not_found");
    }
}
