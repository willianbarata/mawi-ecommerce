using System.Reflection;
using NetArchTest.Rules;
using Orbe.Application.Messaging;

namespace Orbe.ArchitectureTests;

/// <summary>
/// Regras de dependência de docs/10-arquitetura.md §4.1, verificadas em todos os módulos
/// compostos pelo host (descobertos pelos assemblies Orbe.Modules.*).
/// </summary>
public sealed class ArchitectureTests
{
    private static readonly Assembly[] All = LoadOrbeAssemblies();

    private static Assembly[] LoadOrbeAssemblies()
    {
        var dir = AppContext.BaseDirectory;
        return Directory.GetFiles(dir, "Orbe.*.dll")
            .Where(f => !Path.GetFileName(f).Contains("Tests", StringComparison.Ordinal) && Path.GetFileName(f) != "Orbe.Testing.dll")
            .Select(f => Assembly.LoadFrom(f))
            .ToArray();
    }

    private static IEnumerable<Assembly> Layer(string layer) =>
        All.Where(a => a.GetName().Name!.StartsWith("Orbe.Modules.", StringComparison.Ordinal) && a.GetName().Name!.EndsWith("." + layer, StringComparison.Ordinal));

    private static string ModuleOf(Assembly assembly) => assembly.GetName().Name!.Split('.')[2];

    private static IEnumerable<string> ModuleNames => Layer("Domain").Select(ModuleOf).Distinct();

    public static TheoryData<string> Modules()
    {
        var data = new TheoryData<string>();
        foreach (var module in ModuleNames)
        {
            data.Add(module);
        }

        return data;
    }

    [Fact]
    public void Existe_ao_menos_um_modulo_para_verificar()
    {
        ModuleNames.ShouldNotBeEmpty();
    }

    [Fact]
    public void SharedKernel_nao_depende_de_nada_da_plataforma()
    {
        var result = Types.InAssembly(typeof(Orbe.SharedKernel.Results.Result).Assembly)
            .ShouldNot().HaveDependencyOnAny("Orbe.Application", "Orbe.Infrastructure", "Orbe.Web", "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore")
            .GetResult();
        result.IsSuccessful.ShouldBeTrue(Failures(result));
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Domain_nao_depende_de_infraestrutura_nem_de_aplicacao(string module)
    {
        var assembly = Layer("Domain").Single(a => ModuleOf(a) == module);
        var result = Types.InAssembly(assembly)
            .ShouldNot().HaveDependencyOnAny(
                "Microsoft.EntityFrameworkCore",
                "Microsoft.AspNetCore",
                "Npgsql",
                "Orbe.Application",
                "Orbe.Infrastructure",
                "Orbe.Web",
                $"Orbe.Modules.{module}.Application",
                $"Orbe.Modules.{module}.Infrastructure")
            .GetResult();
        result.IsSuccessful.ShouldBeTrue(Failures(result));
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Application_nao_depende_de_infraestrutura(string module)
    {
        var assembly = Layer("Application").Single(a => ModuleOf(a) == module);
        var result = Types.InAssembly(assembly)
            .ShouldNot().HaveDependencyOnAny(
                "Microsoft.EntityFrameworkCore",
                "Microsoft.AspNetCore",
                "Npgsql",
                "Orbe.Infrastructure",
                "Orbe.Web",
                $"Orbe.Modules.{module}.Infrastructure")
            .GetResult();
        result.IsSuccessful.ShouldBeTrue(Failures(result));
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Contracts_so_dependem_do_shared_kernel(string module)
    {
        var assembly = Layer("Contracts").Single(a => ModuleOf(a) == module);
        var result = Types.InAssembly(assembly)
            .ShouldNot().HaveDependencyOnAny("Orbe.Application", "Orbe.Infrastructure", "Orbe.Web", "Microsoft.EntityFrameworkCore", $"Orbe.Modules.{module}.Domain")
            .GetResult();
        result.IsSuccessful.ShouldBeTrue(Failures(result));
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Modulo_so_conhece_os_contracts_dos_outros_modulos(string module)
    {
        var others = ModuleNames.Where(m => m != module)
            .SelectMany(m => new[] { $"Orbe.Modules.{m}.Domain", $"Orbe.Modules.{m}.Application", $"Orbe.Modules.{m}.Infrastructure" })
            .ToArray();
        if (others.Length == 0)
        {
            return;
        }

        foreach (var assembly in All.Where(a => a.GetName().Name!.StartsWith($"Orbe.Modules.{module}.", StringComparison.Ordinal)))
        {
            var result = Types.InAssembly(assembly).ShouldNot().HaveDependencyOnAny(others).GetResult();
            result.IsSuccessful.ShouldBeTrue(Failures(result));
        }
    }

    [Fact]
    public void Handlers_sao_sealed()
    {
        var handlerInterface = typeof(IRequestHandler<,>);
        var notSealed = All
            .SelectMany(a => a.GetTypes())
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == handlerInterface))
            .Where(t => !t.IsSealed)
            .Select(t => t.FullName)
            .ToList();
        notSealed.ShouldBeEmpty();
    }

    [Fact]
    public void Nenhuma_entidade_usa_DateTime_Now()
    {
        // Regra de convenção (docs/11 §3): IClock no lugar de DateTime.Now. Verificação leve por referência ao tipo.
        var result = Types.InAssemblies(Layer("Domain"))
            .ShouldNot().HaveDependencyOn("System.DateTime.Now")
            .GetResult();
        result.IsSuccessful.ShouldBeTrue(Failures(result));
    }

    private static string Failures(TestResult result) =>
        result.IsSuccessful ? string.Empty : "Violações: " + string.Join(", ", result.FailingTypeNames ?? []);
}
