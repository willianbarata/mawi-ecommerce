using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Orbe.Application.Messaging;
using Orbe.Infrastructure.Persistence;
using Orbe.Modules.Foodservice.Application;
using Orbe.Modules.Foodservice.Contracts;
using Orbe.Modules.Foodservice.Domain;
using Orbe.Web.Auth;
using Orbe.Web.Http;

namespace Orbe.Modules.Foodservice.Infrastructure;

internal sealed class RecipeConfiguration : IEntityTypeConfiguration<Recipe>
{
    public void Configure(EntityTypeBuilder<Recipe> b)
    {
        b.ToTable("recipes");
        b.HasKey(x => x.Id);
        b.Property(x => x.Yield).HasPrecision(18, 4);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.Ignore(x => x.Ingredients);
        b.Property<List<RecipeIngredient>>("_ingredients").HasColumnName("ingredients").HasJsonConversion();
        b.HasIndex(x => new { x.TenantId, x.ItemId, x.VariantId }).IsUnique();
    }
}

internal sealed class RecipeConsumptionConfiguration : IEntityTypeConfiguration<RecipeConsumption>
{
    public void Configure(EntityTypeBuilder<RecipeConsumption> b)
    {
        b.ToTable("recipe_consumptions");
        b.HasKey(x => x.Id);
        b.Property(x => x.Revenue).HasPrecision(18, 2);
        b.Property(x => x.Cost).HasPrecision(18, 2);
        b.HasIndex(x => new { x.TenantId, x.OrderId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.At });
    }
}

internal sealed class RecipeRepository(FoodserviceDbContext db) : IRecipeRepository
{
    public async Task<IReadOnlyList<Recipe>> ListAsync(CancellationToken cancellationToken) => await db.Recipes.ToListAsync(cancellationToken);

    public Task<Recipe?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Recipes.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<bool> ConsumedAsync(Guid orderId, CancellationToken cancellationToken) => db.RecipeConsumptions.AnyAsync(x => x.OrderId == orderId, cancellationToken);

    public async Task<IReadOnlyList<RecipeConsumption>> ListConsumptionsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        await db.RecipeConsumptions.Where(x => x.At >= from && x.At < to).ToListAsync(cancellationToken);

    public void Add<T>(T entity)
        where T : class => db.Add(entity);

    public void Remove<T>(T entity)
        where T : class => db.Remove(entity);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

/// <summary>Rotas de ficha técnica e CMV (F8-BE-08).</summary>
internal static class RecipeEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var fs = api.MapGroup("/foodservice").WithTags("Foodservice - Recipes");
        fs.MapGet("/recipes", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListRecipesQuery(), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.MenuManage).Produces<IReadOnlyList<RecipeDto>>().WithName("ListRecipes");
        fs.MapPut("/recipes", async (SaveRecipeCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.MenuManage).Produces<RecipeDto>().ProducesValidationProblem().WithName("SaveRecipe");
        fs.MapDelete("/recipes/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new DeleteRecipeCommand(id), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.MenuManage).Produces(StatusCodes.Status204NoContent).WithName("DeleteRecipe");
        fs.MapGet("/cmv", async (DateOnly from, DateOnly to, IDispatcher d, CancellationToken ct) => (await d.Send(new CmvReportQuery(from, to), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.MenuManage).Produces<CmvReportDto>().WithName("GetCmvReport");
    }
}
