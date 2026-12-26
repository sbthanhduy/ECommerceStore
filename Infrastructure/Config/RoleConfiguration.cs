using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Config;

public class RoleConfiguration : IEntityTypeConfiguration<IdentityRole>
{
    // Fixed ids: generated ones make every new migration delete and re-create the roles,
    // which also removes them from every user (including admins)
    private const string AdminRoleId = "52587943-37e4-477f-8a31-4c91a72ad03c";
    private const string CustomerRoleId = "2474e5e5-7cb4-44f5-95f8-e632abf39f78";

    public void Configure(EntityTypeBuilder<IdentityRole> builder)
    {
        builder.HasData(
            new IdentityRole{Id = AdminRoleId, Name = "Admin", NormalizedName = "ADMIN"},
            new IdentityRole{Id = CustomerRoleId, Name = "Customer", NormalizedName = "CUSTOMER"}
        );
    }
}
