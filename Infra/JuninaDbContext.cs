using curitibano.microservico.junina.Domain.Entity;
using Microsoft.EntityFrameworkCore;

namespace curitibano.microservico.junina.Infra;

public class JuninaDbContext : DbContext
{
    public JuninaDbContext(DbContextOptions<JuninaDbContext> options)
        : base(options)
    {
    }

    public DbSet<Item> Itens => Set<Item>();
    public DbSet<Venda> Venda => Set<Venda>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Item>()
            .Property(item => item.Ativo)
            .IsRequired()
            .HasDefaultValue(true);

        modelBuilder.Entity<Venda>()
            .HasOne(v => v.Item)
            .WithMany()
            .HasForeignKey(v => v.ItemId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<IdempotencyRecord>(entity =>
        {
            entity.HasIndex(x => x.IdempotencyKey).IsUnique();
            entity.Property(x => x.RequestHash).HasMaxLength(64).IsRequired();
            entity.Property(x => x.ResponseBody).IsRequired();
        });
    }
}
