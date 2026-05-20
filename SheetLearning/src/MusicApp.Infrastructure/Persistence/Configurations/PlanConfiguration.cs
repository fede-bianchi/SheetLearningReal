using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MusicApp.Domain.Entities;

namespace MusicApp.Infrastructure.Persistence.Configurations;

public class PlanConfiguration : IEntityTypeConfiguration<Plan>
{
    public void Configure(EntityTypeBuilder<Plan> builder)
    {
        builder.ToTable("plans");

        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id)
            .HasColumnName("id")
            .ValueGeneratedOnAdd();

        builder.Property(e => e.Nome)
            .HasColumnName("nome")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(e => e.Descrizione)
            .HasColumnName("descrizione")
            .HasColumnType("TEXT");

        builder.Property(e => e.PrezzoMensile)
            .HasColumnName("prezzo_mensile")
            .HasColumnType("DECIMAL(10,2)")
            .IsRequired();

        builder.Property(e => e.NumeroLezioni)
            .HasColumnName("numero_lezioni")
            .HasDefaultValue(0)
            .IsRequired();
    }
}
