using FaizaDistribution.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FaizaDistribution.Infrastructure.Persistence.Configurations;

internal sealed class DocumentTypeConfiguration : IEntityTypeConfiguration<DocumentType>
{
    public void Configure(EntityTypeBuilder<DocumentType> builder)
    {
        builder.Property<string>("NormalizedCode").IsRequired().HasComputedColumnSql("upper(btrim(\"Code\"))", stored:true);
        builder.HasIndex("NormalizedCode").IsUnique();
        builder.ToTable(t => t.HasCheckConstraint("CK_DocumentTypes_Code", "char_length(btrim(\"Code\")) BETWEEN 1 AND 24"));
    }
}
