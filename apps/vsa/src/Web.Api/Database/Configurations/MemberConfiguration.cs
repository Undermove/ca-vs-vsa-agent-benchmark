using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Web.Api.Features.Members;

namespace Web.Api.Database.Configurations;

internal sealed class MemberConfiguration : IEntityTypeConfiguration<Member>
{
    public void Configure(EntityTypeBuilder<Member> builder)
    {
        builder.HasKey(m => m.Id);

        builder.Property(m => m.Email).HasMaxLength(200);

        builder.Property(m => m.Name).HasMaxLength(100);

        builder.HasIndex(m => m.Email).IsUnique();
    }
}
