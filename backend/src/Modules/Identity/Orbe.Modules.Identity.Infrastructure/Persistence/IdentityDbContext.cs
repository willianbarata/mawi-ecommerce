using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Orbe.Infrastructure;
using Orbe.Infrastructure.Persistence;
using Orbe.Modules.Identity.Application.Abstractions;
using Orbe.Modules.Identity.Contracts;
using Orbe.Modules.Identity.Domain.Access;
using Orbe.Modules.Identity.Domain.Users;

namespace Orbe.Modules.Identity.Infrastructure.Persistence;

public sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options, IServiceProvider services)
    : ModuleDbContext(options, services)
{
    public override string Schema => IdentityModuleInfo.Schema;

    public DbSet<User> Users => Set<User>();

    public DbSet<UserTenant> UserTenants => Set<UserTenant>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<Membership> Memberships => Set<Membership>();

    public DbSet<Role> Roles => Set<Role>();
}

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("users");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasConversion(v => v.Value, v => new UserId(v));
        b.Property(x => x.Name).HasMaxLength(120);
        b.Property(x => x.Email).HasMaxLength(254);
        b.Property(x => x.Phone).HasMaxLength(20);
        b.Property(x => x.PasswordHash).HasMaxLength(500);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.MfaSecret).HasMaxLength(128);
        b.Property(x => x.MfaPendingSecret).HasMaxLength(128);
        b.HasIndex(x => x.Email).IsUnique().HasFilter("email IS NOT NULL");
        b.HasIndex(x => x.Phone).IsUnique().HasFilter("phone IS NOT NULL");
    }
}

internal sealed class UserTenantConfiguration : IEntityTypeConfiguration<UserTenant>
{
    public void Configure(EntityTypeBuilder<UserTenant> b)
    {
        b.ToTable("user_tenants");
        b.HasKey(x => new { x.UserId, x.TenantId });
        b.Property(x => x.UserId).HasConversion(v => v.Value, v => new UserId(v));
        b.HasIndex(x => x.TenantId);
    }
}

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.ToTable("refresh_tokens");
        b.HasKey(x => x.Id);
        b.Property(x => x.UserId).HasConversion(v => v.Value, v => new UserId(v));
        b.Property(x => x.TokenHash).HasMaxLength(64);
        b.Property(x => x.Device).HasMaxLength(200);
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => x.FamilyId);
        b.HasIndex(x => x.UserId);
    }
}

internal sealed class MembershipConfiguration : IEntityTypeConfiguration<Membership>
{
    public void Configure(EntityTypeBuilder<Membership> b)
    {
        b.ToTable("memberships");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasConversion(v => v.Value, v => new MembershipId(v));
        b.Property(x => x.UserId).HasConversion(v => v.Value, v => new UserId(v));
        b.Property(x => x.DisplayName).HasMaxLength(120);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.PinHash).HasMaxLength(500);
        b.PrimitiveCollection<List<Guid>>("_roleIds").HasColumnName("role_ids");
        b.PrimitiveCollection<List<Guid>>("_establishmentIds").HasColumnName("establishment_ids");
        b.Ignore(x => x.RoleIds);
        b.Ignore(x => x.EstablishmentIds);
        b.HasIndex(x => new { x.TenantId, x.UserId }).IsUnique();
    }
}

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> b)
    {
        b.ToTable("roles");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasConversion(v => v.Value, v => new RoleId(v));
        b.Property(x => x.Name).HasMaxLength(60);
        b.Property(x => x.SystemCode).HasMaxLength(40);
        b.PrimitiveCollection<List<string>>("_permissions").HasColumnName("permissions");
        b.Ignore(x => x.Permissions);
        b.HasIndex(x => new { x.TenantId, x.SystemCode }).IsUnique().HasFilter("system_code IS NOT NULL");
    }
}

internal sealed class IdentityRepository(IdentityDbContext db) : IIdentityRepository
{
    public Task<User?> FindUserByLoginAsync(string? email, string? phone, CancellationToken cancellationToken) =>
        db.Users.FirstOrDefaultAsync(u => (email != null && u.Email == email) || (phone != null && u.Phone == phone), cancellationToken);

    public Task<User?> GetUserAsync(UserId id, CancellationToken cancellationToken) =>
        db.Users.SingleOrDefaultAsync(u => u.Id == id, cancellationToken);

    public async Task<IReadOnlyDictionary<UserId, User>> GetUsersAsync(IEnumerable<UserId> ids, CancellationToken cancellationToken)
    {
        var list = ids.Distinct().ToList();
        return await db.Users.Where(u => list.Contains(u.Id)).ToDictionaryAsync(u => u.Id, cancellationToken);
    }

    public void AddUser(User user) => db.Users.Add(user);

    public async Task<IReadOnlyList<UserTenant>> GetUserTenantsAsync(UserId userId, CancellationToken cancellationToken) =>
        await db.UserTenants.Where(l => l.UserId == userId).ToListAsync(cancellationToken);

    public void AddUserTenant(UserTenant link) => db.UserTenants.Add(link);

    public Task<Membership?> GetMembershipByUserAsync(UserId userId, CancellationToken cancellationToken) =>
        db.Memberships.SingleOrDefaultAsync(m => m.UserId == userId, cancellationToken);

    public Task<Membership?> GetMembershipAsync(MembershipId id, CancellationToken cancellationToken) =>
        db.Memberships.SingleOrDefaultAsync(m => m.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Membership>> GetMembershipsAsync(CancellationToken cancellationToken) =>
        await db.Memberships.ToListAsync(cancellationToken);

    public void AddMembership(Membership membership) => db.Memberships.Add(membership);

    public async Task<IReadOnlyList<Role>> GetRolesAsync(CancellationToken cancellationToken) =>
        await db.Roles.ToListAsync(cancellationToken);

    public Task<Role?> GetRoleAsync(RoleId id, CancellationToken cancellationToken) =>
        db.Roles.SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    public void AddRole(Role role) => db.Roles.Add(role);

    public void RemoveRole(Role role) => db.Roles.Remove(role);

    public Task<bool> RoleInUseAsync(RoleId id, CancellationToken cancellationToken) =>
        db.Memberships.AnyAsync(m => EF.Property<List<Guid>>(m, "_roleIds").Contains(id.Value), cancellationToken);

    public Task<RefreshToken?> GetRefreshTokenAsync(string tokenHash, CancellationToken cancellationToken) =>
        db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

    public Task RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.RefreshTokens.Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);

    public void AddRefreshToken(RefreshToken token) => db.RefreshTokens.Add(token);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class IdentityDbContextDesignFactory : IDesignTimeDbContextFactory<IdentityDbContext>
{
    public IdentityDbContext CreateDbContext(string[] args)
    {
        var services = new ServiceCollection().AddOrbeInfrastructure().BuildServiceProvider();
        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseNpgsql("Host=localhost;Database=orbe", o => o.MigrationsHistoryTable("__ef_migrations_history", IdentityModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new IdentityDbContext(options, services);
    }
}
